import AppKit
import ApplicationServices

struct TaskSnapshot: Decodable {
    let generatedAt: String
    let tasks: [AgentTask]
    let ignoredTaskIds: [String]?
    let scheduledTaskIds: [String]?
}

struct AgentTask: Decodable, Identifiable {
    let id: String
    let source: String
    let familyId: String
    let family: String
    let title: String
    let topicLabel: String?
    let status: String
    let updatedAt: String
    let detail: String?
    let completed: Int?
    let total: Int?
    let url: String?
    let answerRevision: String?

    var normalizedStatus: String { status.trimmingCharacters(in: .whitespacesAndNewlines).lowercased() }
    /// Nil for chats that were started without a folder.
    var projectName: String? { familyId == id || familyId.hasPrefix("web:") || family.isEmpty ? nil : family }
    var displayTitle: String {
        let label = topicLabel?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        if !label.isEmpty { return label }
        return title.isEmpty ? "未命名对话" : title
    }
    var hasDistinctTopicLabel: Bool {
        guard let label = topicLabel?.trimmingCharacters(in: .whitespacesAndNewlines),
              !label.isEmpty, !title.isEmpty else { return false }
        return label != title.trimmingCharacters(in: .whitespacesAndNewlines)
    }

    var observedProgress: String? {
        guard let completed, let total, total > 0, completed >= 0, completed <= total else { return nil }
        return "\(completed)/\(total)"
    }

    var destination: URL? {
        DestinationURL.forTask(id: id, source: source, raw: url)
    }
}

enum SourceCategory: String, CaseIterable, Identifiable {
    case gpt
    case claude

    var id: String { rawValue }

    var title: String {
        switch self {
        case .gpt: return "GPT"
        case .claude: return "Claude"
        }
    }

    func includes(_ source: String) -> Bool {
        switch self {
        case .gpt: return ["codex", "chatgpt", "gpt"].contains(SourceStyle.normalized(source))
        case .claude: return ["claude", "claude_code", "claudecode"].contains(SourceStyle.normalized(source))
        }
    }
}

@MainActor
final class TaskStore: ObservableObject {
    @Published private(set) var tasks: [AgentTask] = []
    @Published private(set) var ignoredTaskIDs: [String] = []
    @Published private(set) var scheduledTaskIDs: Set<String> = []
    @Published private(set) var generatedAt: String?
    @Published private(set) var message: String = "正在读取任务…"
    @Published private(set) var hasSnapshot = false
    @Published private(set) var claudeDesktopAccessRequired = false

    let fileURL = FileManager.default.homeDirectoryForCurrentUser
        .appendingPathComponent(".agent-pet/tasks.json")

    private var timer: Timer?
    private var collectorTasks: [AgentTask] = []
    private var desktopTasks: [AgentTask] = []
    private var collectorHasSnapshot = false
    private var desktopScanInFlight = false
    private let desktopState = ClaudeDesktopTaskState()
    var onSnapshot: (([AgentTask], [String]) -> Void)?

    init() {
        reload()
        pollClaudeDesktop()
        timer = Timer.scheduledTimer(withTimeInterval: 3, repeats: true) { [weak self] _ in
            Task { @MainActor in
                self?.reload()
                self?.pollClaudeDesktop()
            }
        }
    }

    func reload() {
        guard FileManager.default.fileExists(atPath: fileURL.path) else {
            collectorTasks = []
            ignoredTaskIDs = []
            scheduledTaskIDs = []
            generatedAt = nil
            collectorHasSnapshot = false
            publishTasks()
            return
        }
        do {
            let data = try Data(contentsOf: fileURL)
            let decoder = JSONDecoder()
            decoder.keyDecodingStrategy = .convertFromSnakeCase
            let snapshot = try decoder.decode(TaskSnapshot.self, from: data)
            var ignored = Set(snapshot.ignoredTaskIds ?? [])
            ignored.formUnion(snapshot.tasks.filter { $0.id.hasPrefix("claude-agent:") }.map(\.id))
            ignoredTaskIDs = Array(ignored)
            scheduledTaskIDs = Set(snapshot.scheduledTaskIds ?? [])
            collectorTasks = snapshot.tasks.filter { !ignored.contains($0.id) }
            generatedAt = snapshot.generatedAt
            collectorHasSnapshot = true
            publishTasks()
        } catch {
            // Keep the last good snapshot if a writer is replacing the file.
            message = "本次读取失败：\(error.localizedDescription)"
        }
    }

    func requestClaudeDesktopAccess() {
        let promptKey = kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String
        let options = [promptKey: true] as CFDictionary
        _ = AXIsProcessTrustedWithOptions(options)
        pollClaudeDesktop()
    }

    private func pollClaudeDesktop() {
        guard !desktopScanInFlight else { return }
        desktopScanInFlight = true
        DispatchQueue.global(qos: .utility).async { [weak self] in
            let scan = ClaudeDesktopAX.scan()
            DispatchQueue.main.async { [weak self] in
                guard let self else { return }
                self.desktopScanInFlight = false
                self.applyClaudeDesktop(scan)
            }
        }
    }

    private func applyClaudeDesktop(_ scan: ClaudeDesktopScan) {
        if case .unavailable(let reason) = scan {
            claudeDesktopAccessRequired = reason == "accessibility_permission_denied"
        } else {
            claudeDesktopAccessRequired = false
        }
        desktopTasks = desktopState.update(scan).map { chat in
            AgentTask(id: "claude-desktop:\(chat.key)", source: "Claude",
                      familyId: "claude-desktop:\(chat.family)", family: chat.family,
                      title: chat.title, topicLabel: nil, status: chat.status,
                      updatedAt: chat.updatedAt, detail: "Claude 桌面聊天",
                      completed: nil, total: nil, url: chat.url, answerRevision: nil)
        }
        publishTasks()
    }

    private func publishTasks() {
        let webIDs = Set(collectorTasks.compactMap { task -> String? in
            guard task.id.hasPrefix("web:claude:") else { return nil }
            return UUID(uuidString: String(task.id.dropFirst("web:claude:".count)))?.uuidString.lowercased()
        })
        let desktop = desktopTasks.filter { task in
            guard let uuid = UUID(uuidString: String(task.id.dropFirst("claude-desktop:".count))) else { return true }
            return !webIDs.contains(uuid.uuidString.lowercased())
        }
        tasks = collectorTasks + desktop
        hasSnapshot = collectorHasSnapshot || !desktop.isEmpty
        message = tasks.isEmpty
            ? (collectorHasSnapshot ? "目前没有观察到任务。" : "等待任务数据。采集器尚未写入 tasks.json。")
            : ""
        onSnapshot?(tasks, ignoredTaskIDs)
    }

    var isStale: Bool {
        guard collectorHasSnapshot else { return false }
        guard let date = TimeText.date(generatedAt) else { return true }
        return abs(Date().timeIntervalSince(date)) > 15
    }
}

enum TimeText {
    static func date(_ raw: String?) -> Date? {
        guard let raw, !raw.isEmpty else { return nil }
        let precise = ISO8601DateFormatter()
        precise.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        let regular = ISO8601DateFormatter()
        regular.formatOptions = [.withInternetDateTime]
        return precise.date(from: raw) ?? regular.date(from: raw)
    }

    static func display(_ raw: String?) -> String {
        guard let raw, !raw.isEmpty else { return "未提供" }
        guard let parsed = date(raw) else { return raw }
        return display(parsed)
    }

    static func display(_ date: Date) -> String {
        let formatter = DateFormatter()
        formatter.dateFormat = "yyyy-MM-dd HH:mm:ss zzz"
        return formatter.string(from: date)
    }

    /// Clock time for today, with the date in front for anything older.
    static func compact(_ raw: String?) -> String {
        let isToday = date(raw).map(Calendar.current.isDateInToday) ?? false
        return format(raw, isToday ? "HH:mm" : "M-d HH:mm")
    }

    static func format(_ raw: String?, _ format: String) -> String {
        guard let parsed = date(raw) else { return "时间未知" }
        let formatter = DateFormatter()
        formatter.dateFormat = format
        return formatter.string(from: parsed)
    }
}

enum SourceStyle {
    static func normalized(_ source: String) -> String {
        source.lowercased().replacingOccurrences(of: "-", with: "_").replacingOccurrences(of: " ", with: "_")
    }

    /// Claude Code sessions opened in the desktop app also call themselves "Claude".
    static func label(_ source: String, id: String) -> String {
        id.hasPrefix("claude-code:") ? "Claude Code" : label(source)
    }

    static func label(_ source: String) -> String {
        switch normalized(source) {
        case "codex": return "Codex"
        case "claude_code", "claudecode": return "Claude Code"
        case "claude": return "Claude"
        case "chatgpt", "gpt": return "ChatGPT"
        default: return source.isEmpty ? "其他" : source
        }
    }
}

enum DestinationURL {
    static func forTask(id: String, source: String, raw: String?) -> URL? {
        if let raw, let parsed = URL(string: raw),
           let scheme = parsed.scheme?.lowercased() {
            if ["https", "http", "codex"].contains(scheme) { return parsed }
            if scheme == "claude", SourceStyle.normalized(source) == "claude",
               id.hasPrefix("claude-code:"), parsed.host == "code", parsed.path == "/continue",
               parsed.fragment == nil,
               let components = URLComponents(url: parsed, resolvingAgainstBaseURL: false),
               let items = components.queryItems, items.count == 1,
               items[0].name == "session", let sessionID = items[0].value,
               sessionID.hasPrefix("local_"),
               UUID(uuidString: String(sessionID.dropFirst("local_".count))) != nil {
                return parsed
            }
            if scheme == "claude", SourceStyle.normalized(source) == "claude",
               id.hasPrefix("claude-desktop:"), parsed.host == "claude.ai",
               parsed.fragment == nil, parsed.query == nil,
               parsed.path.hasPrefix("/chat/"),
               let taskUUID = UUID(uuidString: String(id.dropFirst("claude-desktop:".count))),
               let linkUUID = UUID(uuidString: String(parsed.path.dropFirst("/chat/".count))),
               taskUUID == linkUUID {
                return parsed
            }
        }
        guard SourceStyle.normalized(source) == "codex", id.hasPrefix("codex:") else { return nil }
        let threadID = String(id.dropFirst("codex:".count))
        guard UUID(uuidString: threadID) != nil else { return nil }
        return URL(string: "codex://threads/\(threadID)")
    }
}
