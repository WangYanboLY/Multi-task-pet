import AppKit
import ApplicationServices
import SwiftUI
import UserNotifications

private enum Palette {
    static let runningBadge = Color(red: 0.80, green: 0.93, blue: 0.45)
    static let unreadBadge = Color(red: 0.97, green: 0.81, blue: 0.37)
    static let familyBadge = Color(red: 0.97, green: 0.32, blue: 0.17)
    static let petShadow = Color(red: 0.149, green: 0.216, blue: 0.796)
}

private struct TaskSnapshot: Decodable {
    let generatedAt: String
    let tasks: [AgentTask]
    let ignoredTaskIds: [String]?
    let scheduledTaskIds: [String]?
}

private struct AgentTask: Decodable, Identifiable {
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
    var isDone: Bool { normalizedStatus == "done" }
    var isActive: Bool { ["working", "waiting"].contains(normalizedStatus) }
    func belongs(to filter: ConversationFilter, now: Date = Date(), calendar: Calendar = .current) -> Bool {
        guard !isDone else { return false }
        let updatedToday = TimeText.date(updatedAt).map { date in
            date <= now && calendar.isDate(date, inSameDayAs: now)
        } ?? false
        if filter == .active { return isActive || updatedToday }
        return normalizedStatus == "waiting" || normalizedStatus == "failed"
    }
    var familyKey: String { familyId.isEmpty ? "\(source):\(id)" : familyId }
    var familyName: String { family.isEmpty ? title : family }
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

private struct TaskFamily: Identifiable {
    let id: String
    let name: String
    let tasks: [AgentTask]
    let newestUpdate: String

    var workingCount: Int { tasks.filter { $0.normalizedStatus == "working" }.count }
    var waitingCount: Int { tasks.filter { $0.normalizedStatus == "waiting" }.count }
    var idleCount: Int { tasks.filter { $0.normalizedStatus == "idle" }.count }
    var failedCount: Int { tasks.filter { $0.normalizedStatus == "failed" }.count }
    var doneCount: Int { tasks.filter(\.isDone).count }
    var unknownCount: Int { tasks.filter { !["working", "waiting", "idle", "failed", "done"].contains($0.normalizedStatus) }.count }
    var statusSummary: String {
        var parts: [String] = []
        if workingCount > 0 { parts.append("\(workingCount) 进行中") }
        if waitingCount > 0 { parts.append("\(waitingCount) 等待中") }
        if idleCount > 0 { parts.append("\(idleCount) 待后续") }
        if failedCount > 0 { parts.append("\(failedCount) 需处理") }
        if doneCount > 0 { parts.append("\(doneCount) 已完成") }
        if unknownCount > 0 { parts.append("\(unknownCount) 未知") }
        return parts.joined(separator: " · ")
    }
}

private enum SourceCategory: String, CaseIterable, Identifiable {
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

private enum ConversationFilter: String, CaseIterable, Identifiable {
    case active
    case needsHandling

    var id: String { rawValue }
    var title: String { self == .active ? "活跃对话" : "需要处理" }
    var emptyMessage: String { self == .active ? "当前没有活跃对话" : "当前没有需要处理的对话" }
}

@MainActor
private final class TaskStore: ObservableObject {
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

    func families(for selected: [AgentTask]) -> [TaskFamily] {
        let grouped = Dictionary(grouping: selected, by: \.familyKey)
        return grouped.map { key, entries in
            let ordered = entries.sorted { $0.updatedAt > $1.updatedAt }
            return TaskFamily(id: key,
                              name: ordered.first?.familyName ?? "未命名任务族",
                              tasks: ordered,
                              newestUpdate: ordered.first?.updatedAt ?? "")
        }.sorted { $0.newestUpdate > $1.newestUpdate }
    }

    func tasks(in category: SourceCategory) -> [AgentTask] {
        tasks.filter { category.includes($0.source) }
    }

    func tasks(in category: SourceCategory, filter: ConversationFilter) -> [AgentTask] {
        let now = Date()
        let calendar = Calendar.current
        return tasks(in: category).filter { $0.belongs(to: filter, now: now, calendar: calendar) }
    }
    func count(in category: SourceCategory, filter: ConversationFilter) -> Int {
        tasks(in: category, filter: filter).count
    }
    func visibleCount(in category: SourceCategory) -> Int {
        tasks(in: category).filter { !$0.isDone }.count
    }
    func activeCount(in category: SourceCategory) -> Int { tasks(in: category).filter(\.isActive).count }
    func families(in category: SourceCategory, filter: ConversationFilter) -> [TaskFamily] {
        families(for: tasks(in: category, filter: filter))
    }
    var uncategorizedCount: Int {
        tasks.filter { task in
            !task.isDone && !SourceCategory.allCases.contains { $0.includes(task.source) }
        }.count
    }

    var activeCount: Int { tasks.filter(\.isActive).count }
    var activeFamilyCount: Int { families(for: tasks.filter(\.isActive)).count }
    var isStale: Bool {
        guard collectorHasSnapshot else { return false }
        guard let date = TimeText.date(generatedAt) else { return true }
        return abs(Date().timeIntervalSince(date)) > 15
    }
}

private enum TimeText {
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
        guard let parsed = date(raw) else { return "时间未知" }
        let formatter = DateFormatter()
        formatter.dateFormat = Calendar.current.isDateInToday(parsed) ? "HH:mm" : "MM-dd HH:mm"
        return formatter.string(from: parsed)
    }

    static func shortTime(_ raw: String?) -> String {
        guard let parsed = date(raw) else { return "时间未知" }
        let formatter = DateFormatter()
        formatter.locale = .current
        formatter.timeZone = .current
        formatter.dateFormat = DateFormatter.dateFormat(fromTemplate: "hma", options: 0, locale: formatter.locale)
        return formatter.string(from: parsed)
    }
}

private enum StatusStyle {
    static func label(_ status: String) -> String {
        switch status.lowercased() {
        case "working": return "进行中"
        case "waiting": return "等待中"
        case "done": return "已完成"
        case "failed": return "需处理"
        case "idle": return "待后续"
        default: return "未知"
        }
    }
}

private enum SourceStyle {
    static func normalized(_ source: String) -> String {
        source.lowercased().replacingOccurrences(of: "-", with: "_").replacingOccurrences(of: " ", with: "_")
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

private enum DestinationURL {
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

private struct PetView: View {
    static let size = NSSize(width: 118, height: 142)
    /// Room above the count circles for a hop.
    private static let headroom: CGFloat = 16

    @ObservedObject var store: TaskStore
    @ObservedObject var inbox: AnswerInbox
    @ObservedObject var look: PetLook
    let onHover: (Bool) -> Void
    @StateObject private var motion = PetMotion()
    @State private var unread = 0

    var body: some View {
        let pose = motion.pose
        let rise = CGFloat(pose.lift) * 3.5
        ZStack(alignment: .topLeading) {
            Color.clear
            Ellipse()
                .fill(Palette.petShadow)
                .frame(width: 95 - rise * 2, height: 10.5)
                .offset(x: 7 + rise, y: 113)
            MorphingPet(skin: look.skin, pose: pose)
                .offset(x: 2, y: 36 - rise)
            Group {
                CountBadge(count: store.activeCount, color: Palette.runningBadge,
                           label: "正在运行的对话", diameter: 21)
                    .position(x: 20.5, y: 22)
                CountBadge(count: inbox.unreadCount, color: Palette.unreadBadge,
                           label: "未查看的新回答", diameter: 29)
                    .position(x: 51, y: 25.5)
                CountBadge(count: store.activeFamilyCount, color: Palette.familyBadge,
                           label: "活跃对话族", diameter: 23)
                    .position(x: 79, y: 14)
            }
            .offset(y: pose.lift > 0 ? -rise : (pose.bent ? 1 : 0))
            if pose.asleep {
                PetDream(frame: pose.dream).offset(x: 92, y: 0)
            }
        }
        .offset(y: Self.headroom)
        .frame(width: Self.size.width, height: Self.size.height, alignment: .topLeading)
        .contentShape(Rectangle())
        .onHover { hovering in
            if hovering { motion.hop() }
            onHover(hovering)
        }
        .onAppear {
            unread = inbox.unreadCount
            motion.isWorking = store.activeCount > 0
        }
        .onChange(of: store.activeCount) { motion.isWorking = $0 > 0 }
        .onChange(of: inbox.unreadCount) { count in
            if count > unread { motion.hop(times: 2) }
            unread = count
        }
        .onChange(of: look.skin.id) { _ in motion.hop() }
        .accessibilityLabel("Agent Pet，\(store.activeCount) 个运行中的对话，\(inbox.unreadCount) 个未查看的新回答，\(store.activeFamilyCount) 个活跃对话族，悬停查看详情")
    }
}

private struct StatusTag: View {
    @Environment(\.pixelTheme) private var theme
    let status: String

    var body: some View {
        HStack(spacing: 6) {
            Rectangle().fill(theme.status(status)).frame(width: 8, height: 8)
                .padding(2).background(theme.ink)
            PixelText(StatusStyle.label(status)).foregroundStyle(theme.ink)
        }
    }
}

private struct SourceTag: View {
    @Environment(\.pixelTheme) private var theme
    let source: String

    var body: some View {
        PixelText(SourceStyle.label(source))
            .foregroundStyle(theme.card)
            .padding(.horizontal, 5).padding(.vertical, 1)
            .background(theme.ink)
    }
}

private struct NewTag: View {
    @Environment(\.pixelTheme) private var theme

    var body: some View {
        PixelText("新")
            .foregroundStyle(theme.activeInk)
            .padding(.horizontal, 3).padding(.vertical, 1)
            .pixelFrame(theme.attention, line: theme.ink)
            .accessibilityLabel("未查看的新回答")
    }
}

/// Wraps its label in a button only when there is a conversation to open.
private struct OpenLink<Label: View>: View {
    let action: (() -> Void)?
    @ViewBuilder let label: Label

    var body: some View {
        if let action {
            Button(action: action) { label.contentShape(Rectangle()) }
                .buttonStyle(.plain)
                .help("打开对话")
        } else {
            label
        }
    }
}

private struct TaskRow: View {
    @Environment(\.pixelTheme) private var theme
    let task: AgentTask
    let isUnread: Bool
    let onOpen: (AgentTask) -> Void
    let onResolve: (AgentTask) -> Void

    private var open: (() -> Void)? { task.destination == nil ? nil : { onOpen(task) } }

    var body: some View {
        HStack(alignment: .top, spacing: 8) {
            PixelCheckbox(title: "", isOn: false) { onResolve(task) }
                .help("标记为已处理")
            OpenLink(action: open) {
                VStack(alignment: .leading, spacing: 6) {
                    HStack(alignment: .top, spacing: 6) {
                        if isUnread { NewTag() }
                        PixelText(task.displayTitle, bold: true, limit: 2)
                            .foregroundStyle(theme.ink)
                            .padding(.top, 3)
                    }
                    if task.hasDistinctTopicLabel {
                        PixelText(task.title, limit: 2).foregroundStyle(theme.muted)
                    }
                    if let detail = task.detail, !detail.isEmpty {
                        PixelText(detail, limit: 2).foregroundStyle(theme.muted)
                    }
                    HStack(spacing: 8) {
                        StatusTag(status: task.normalizedStatus)
                        SourceTag(source: task.source)
                        if let progress = task.observedProgress {
                            PixelText(progress).foregroundStyle(theme.ink)
                        }
                        Spacer(minLength: 0)
                        PixelText(TimeText.compact(task.updatedAt)).foregroundStyle(theme.muted)
                            .help("更新：\(TimeText.display(task.updatedAt))")
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            }
            if let open {
                Button(action: open) { PixelIcon.open.frame(width: 24, height: 24) }
                    .buttonStyle(PixelButtonStyle())
                    .help("打开对话")
            }
        }
        .padding(.vertical, 10)
    }
}

private struct FamilyCard: View {
    @Environment(\.pixelTheme) private var theme
    let family: TaskFamily
    let unreadIDs: Set<String>
    let compactWhenCollapsed: Bool
    let onOpen: (AgentTask) -> Void
    let onResolve: (AgentTask) -> Void
    @State private var expanded = false

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            Button {
                expanded.toggle()
            } label: {
                VStack(alignment: .leading, spacing: 6) {
                    HStack(alignment: .center, spacing: 8) {
                        (expanded ? PixelIcon.down : PixelIcon.right).frame(width: 14, height: 14)
                        PixelText(family.name, bold: true, limit: 2)
                        Spacer(minLength: 8)
                        if !compactWhenCollapsed {
                            PixelText("\(family.tasks.count) 项").foregroundStyle(theme.muted)
                        }
                    }
                    .foregroundStyle(theme.ink)
                    if !compactWhenCollapsed {
                        PixelText(family.statusSummary).foregroundStyle(theme.muted)
                    }
                    if !expanded && !compactWhenCollapsed {
                        ForEach(Array(family.tasks.prefix(3))) { task in
                            HStack(spacing: 8) {
                                Rectangle().fill(theme.ink).frame(width: 4, height: 4)
                                PixelText(task.displayTitle, limit: 1).foregroundStyle(theme.ink)
                            }
                        }
                        if family.tasks.count > 3 {
                            PixelText("还有 \(family.tasks.count - 3) 项").foregroundStyle(theme.muted)
                        }
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(10)
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityLabel("\(family.name)，\(family.tasks.count) 项，\(family.tasks.prefix(3).map(\.displayTitle).joined(separator: "，"))")
            .accessibilityValue(expanded ? "已展开" : "已折叠")

            if expanded {
                VStack(alignment: .leading, spacing: 0) {
                    ForEach(family.tasks) { task in
                        Rectangle().fill(theme.ink).frame(height: 2)
                        TaskRow(task: task, isUnread: unreadIDs.contains(task.id),
                                onOpen: onOpen, onResolve: onResolve)
                            .padding(.horizontal, 10)
                    }
                }
            }
        }
        .padding(2)
        .pixelFrame(theme.card, line: theme.ink, shadow: theme.shadow)
    }
}

@MainActor
private final class DashboardRoute: ObservableObject {
    @Published private(set) var version = 0
    private(set) var source = ""

    func showNeedsHandling(source: String) {
        self.source = source
        version += 1
    }
}

private struct DashboardView: View {
    static let size = NSSize(width: 418, height: 566)

    @ObservedObject var store: TaskStore
    @ObservedObject var inbox: AnswerInbox
    @ObservedObject var resolutions: ManualResolutionStore
    @ObservedObject var thoughtStore: ThoughtStore
    @ObservedObject var route: DashboardRoute
    @ObservedObject var look: PetLook
    let onClose: () -> Void
    let onQuit: () -> Void
    @State private var selectedCategory: SourceCategory = .gpt
    @State private var selectedFilter: ConversationFilter = .active
    @State private var categoryInitialized = false
    @State private var thoughtDraft = ""
    @State private var thoughtFeedback = ""
    @State private var showThoughts = false
    @State private var showResolved = false
    @State private var resolutionFeedback = ""
    @State private var burst: PixelBurst?

    private var theme: PixelTheme { look.theme }

    var body: some View {
        PixelWindow(theme: theme) {
            VStack(spacing: 0) {
                titleBar
                categoryTabs
                VStack(spacing: 0) {
                    conversationTabs
                        .padding(12)
                    if store.isStale {
                        notice("采集器未更新，快照超过 15 秒，以下状态可能过期", color: theme.attention)
                            .padding(.horizontal, 12).padding(.bottom, 12)
                    }
                    ScrollView {
                        list.padding(.horizontal, 12).padding(.top, 2).padding(.bottom, 14)
                    }
                    .scrollIndicators(.never)
                    .id("\(selectedCategory.rawValue):\(selectedFilter.rawValue)")
                }
                .background(theme.paper)
                .overlay(alignment: .top) { Rectangle().fill(theme.ink).frame(height: 2) }
                .overlay(alignment: .bottom) { Rectangle().fill(theme.ink).frame(height: 2) }
                .zIndex(-1)
                thoughtComposer
            }
        }
        .frame(width: Self.size.width, height: Self.size.height)
        .overlay { if let burst { burst.id(burst.id) } }
        .environment(\.colorScheme, theme.scanlines ? .dark : .light)
        .onAppear {
            chooseInitialCategoryIfNeeded()
            if route.version > 0 { applyRoute() }
        }
        .onChange(of: store.generatedAt) { _ in chooseInitialCategoryIfNeeded() }
        .onChange(of: route.version) { _ in applyRoute() }
    }

    private var titleBar: some View {
        HStack(spacing: 8) {
            HStack(spacing: 10) {
                MorphingPet(skin: look.skin, pixel: 1, edge: 1)
                PixelText("Agent Pet", bold: true, scale: 2)
                    .foregroundStyle(theme.titleInk)
            }
            .padding(.horizontal, 10)
            .frame(maxHeight: .infinity)
            .background(theme.title)
            Spacer()
            Button { store.reload() } label: { PixelIcon.refresh.frame(width: 26, height: 26) }
                .help("立即刷新")
            Button(action: onClose) { PixelIcon.close.frame(width: 26, height: 26) }
                .help("关闭面板")
            Button(action: onQuit) { PixelIcon.power.frame(width: 26, height: 26) }
                .help("退出 Agent Pet")
        }
        .buttonStyle(PixelButtonStyle())
        .padding(.leading, 12).padding(.trailing, 14)
        .frame(height: 46)
        .background(PixelTitleBar())
        .overlay(alignment: .bottom) { Rectangle().fill(theme.ink).frame(height: 2) }
    }

    @ViewBuilder
    private var list: some View {
        VStack(alignment: .leading, spacing: 12) {
            if !store.message.isEmpty { notice(store.message) }

            if selectedCategory == .claude && store.claudeDesktopAccessRequired {
                Button { store.requestClaudeDesktopAccess() } label: {
                    HStack(spacing: 8) {
                        PixelText("允许读取 Claude 桌面聊天")
                        Spacer()
                        PixelIcon.open
                    }
                    .padding(10)
                }
                .buttonStyle(PixelButtonStyle())
            }

            if store.hasSnapshot && store.visibleCount(in: selectedCategory) == 0 && unreadAnswers(in: selectedCategory).isEmpty {
                emptyLabel("\(selectedCategory.title) 目前没有可观察到的任务")
            }
            if store.uncategorizedCount > 0 {
                emptyLabel("另有 \(store.uncategorizedCount) 条来源未识别的记录，暂未归入这两个来源。")
            }
            if !resolutionFeedback.isEmpty {
                PixelText(resolutionFeedback).foregroundStyle(theme.muted)
            }
            if resolutions.storageError != nil {
                notice("已处理记录暂时无法保存；请检查本机存储。", color: theme.attention)
            }

            conversationContent
            resolvedSection
            thoughtsHistory
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    private func disclosure(_ title: String, count: Int, isOpen: Binding<Bool>) -> some View {
        Button { isOpen.wrappedValue.toggle() } label: {
            HStack(spacing: 8) {
                (isOpen.wrappedValue ? PixelIcon.down : PixelIcon.right).frame(width: 14, height: 14)
                PixelText(title, bold: true)
                PixelText("\(count)")
                Spacer()
            }
            .foregroundStyle(theme.ink)
            .frame(maxWidth: .infinity, minHeight: 28, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityValue(isOpen.wrappedValue ? "已展开" : "已折叠")
    }

    @ViewBuilder
    private var thoughtsHistory: some View {
        disclosure("随手想法", count: thoughtStore.thoughts.count, isOpen: $showThoughts)
        if showThoughts {
            if thoughtStore.thoughts.isEmpty {
                emptyLabel("还没有保存想法")
            } else {
                ForEach(thoughtStore.thoughts.prefix(20)) { thought in
                    PixelText(thought.text)
                        .foregroundStyle(theme.ink)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(10)
                        .pixelFrame(theme.card, line: theme.ink)
                }
            }
        }
    }

    private var thoughtComposer: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack(alignment: .bottom, spacing: 10) {
                TextField("", text: $thoughtDraft,
                          prompt: Text("随手记下一个想法…").foregroundColor(theme.muted), axis: .vertical)
                    .font(PixelFont.input)
                    .foregroundColor(theme.ink)
                    .tint(theme.ink)
                    .lineLimit(1...3)
                    .textFieldStyle(.plain)
                    .padding(.horizontal, 9).padding(.vertical, 7)
                    .frame(minHeight: 34)
                    .pixelFrame(theme.card, line: theme.ink)
                    .accessibilityLabel("随手记下一个想法")
                Button(action: saveThought) { PixelIcon.up.frame(width: 34, height: 34) }
                    .buttonStyle(PixelButtonStyle(fill: theme.active, ink: theme.activeInk))
                    .disabled(thoughtDraft.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
                    .help("保存想法")
            }
            if !thoughtFeedback.isEmpty {
                PixelText(thoughtFeedback).foregroundStyle(theme.ink)
            }
        }
        .padding(.leading, 12).padding(.trailing, 14).padding(.vertical, 11)
    }

    private func saveThought() {
        do {
            try thoughtStore.save(thoughtDraft)
            thoughtDraft = ""
            thoughtFeedback = "已保存在本机"
        } catch {
            thoughtFeedback = error.localizedDescription
        }
    }

    @ViewBuilder
    private var conversationContent: some View {
        if selectedFilter == .active {
            let active = visibleTasks(in: selectedCategory, filter: .active)
            let families = store.families(for: active)
            sectionTitle("活跃项目")
            if families.isEmpty {
                emptyLabel(ConversationFilter.active.emptyMessage)
            } else {
                ForEach(families) { family in
                    FamilyCard(family: family, unreadIDs: unreadIDs,
                               compactWhenCollapsed: true,
                               onOpen: openTask, onResolve: resolveTask)
                }
            }
        } else {
            let pendingTasks = visibleTasks(in: selectedCategory, filter: .needsHandling)
            let pending = store.families(for: pendingTasks)
            let unread = unreadAnswers(in: selectedCategory)
            if pending.isEmpty && unread.isEmpty {
                emptyLabel(ConversationFilter.needsHandling.emptyMessage)
            } else {
                sectionTitle("待你操作", count: pendingTasks.count)
                ForEach(pending) { family in
                    FamilyCard(family: family, unreadIDs: unreadIDs,
                               compactWhenCollapsed: false,
                               onOpen: openTask, onResolve: resolveTask)
                }
                sectionTitle("未查看的新回答", count: unread.count)
                ForEach(unread) { answer in
                    unreadRow(answer)
                }
            }
        }
    }

    @ViewBuilder
    private var resolvedSection: some View {
        let entries = resolutions.resolved
            .filter { selectedCategory.includes($0.source) &&
                (selectedFilter != .needsHandling || !store.scheduledTaskIDs.contains($0.id)) }
            .sorted { $0.resolvedAt > $1.resolvedAt }
        if !entries.isEmpty {
            disclosure("已处理", count: entries.count, isOpen: $showResolved)
            if showResolved {
                ForEach(entries) { entry in
                    let currentTask = store.tasks.first { $0.id == entry.id }
                    HStack(alignment: .top, spacing: 8) {
                        PixelCheckbox(title: "", isOn: true) { restoreTask(id: entry.id) }
                            .help("取消勾选即可恢复")
                        VStack(alignment: .leading, spacing: 4) {
                            PixelText(currentTask?.displayTitle ?? (entry.title.isEmpty ? "未命名对话" : entry.title), limit: 2)
                                .foregroundStyle(theme.ink)
                            if let currentTask, currentTask.hasDistinctTopicLabel {
                                PixelText(currentTask.title, limit: 2).foregroundStyle(theme.muted)
                            }
                        }
                        .padding(.top, 4)
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(10)
                    .pixelFrame(theme.card, line: theme.ink)
                }
            }
        }
    }

    private var unreadIDs: Set<String> { Set(inbox.unread.map(\.id)) }

    private func visibleTasks(in category: SourceCategory, filter: ConversationFilter) -> [AgentTask] {
        store.tasks(in: category, filter: filter).filter {
            !resolutions.isResolved(id: $0.id) &&
                (filter != .needsHandling || !store.scheduledTaskIDs.contains($0.id))
        }
    }

    private func unreadAnswers(in category: SourceCategory) -> [UnreadAnswer] {
        inbox.unread.filter {
            category.includes($0.source) && !resolutions.isResolved(id: $0.id) &&
                !store.scheduledTaskIDs.contains($0.id)
        }
    }

    private func filterCount(in category: SourceCategory) -> Int {
        if selectedFilter == .active { return visibleTasks(in: category, filter: .active).count }
        return filterCountForNeeds(in: category)
    }

    private func filterCountForNeeds(in category: SourceCategory) -> Int {
        let pending = visibleTasks(in: category, filter: .needsHandling).map(\.id)
        let unread = unreadAnswers(in: category).map(\.id)
        return Set(pending + unread).count
    }

    private func unreadRow(_ answer: UnreadAnswer) -> some View {
        let currentTask = store.tasks.first { $0.id == answer.id }
        let open: (() -> Void)? = destination(for: answer) == nil ? nil : { openUnread(answer) }
        return HStack(alignment: .top, spacing: 8) {
            PixelCheckbox(title: "", isOn: false) { resolveUnread(answer) }
                .help("标记为已处理")
            VStack(alignment: .leading, spacing: 8) {
                OpenLink(action: open) {
                    VStack(alignment: .leading, spacing: 6) {
                        PixelText(currentTask?.displayTitle ?? (answer.title.isEmpty ? "未命名对话" : answer.title),
                                  bold: true, limit: 2)
                            .foregroundStyle(theme.ink)
                            .padding(.top, 3)
                        if let currentTask, currentTask.hasDistinctTopicLabel {
                            PixelText(currentTask.title, limit: 2).foregroundStyle(theme.muted)
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                }
                HStack(spacing: 8) {
                    SourceTag(source: answer.source)
                    PixelText(TimeText.shortTime(answer.completedAt)).foregroundStyle(theme.muted)
                }
                HStack(spacing: 10) {
                    if let open {
                        Button(action: open) { PixelText("打开对话").padding(.horizontal, 8).padding(.vertical, 5) }
                            .buttonStyle(PixelButtonStyle(fill: theme.active, ink: theme.activeInk))
                    }
                    Button { inbox.markRead(id: answer.id) } label: {
                        PixelText("标为已读").padding(.horizontal, 8).padding(.vertical, 5)
                    }
                    .buttonStyle(PixelButtonStyle())
                }
            }
        }
        .padding(12)
        .pixelFrame(theme.card, line: theme.ink, shadow: theme.shadow)
    }

    private func destination(for answer: UnreadAnswer) -> URL? {
        DestinationURL.forTask(id: answer.id, source: answer.source, raw: answer.url)
    }

    private func openUnread(_ answer: UnreadAnswer) {
        guard let destination = destination(for: answer) else { return }
        if NSWorkspace.shared.open(destination) { inbox.markRead(id: answer.id) }
    }

    private func openTask(_ task: AgentTask) {
        guard let destination = task.destination else { return }
        if NSWorkspace.shared.open(destination) { inbox.markRead(id: task.id) }
    }

    /// Pixels fly out from the checkbox that was just ticked.
    private func celebrate() {
        guard !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion,
              let event = NSApp.currentEvent, event.type == .leftMouseUp else { return }
        let next = PixelBurst(origin: CGPoint(x: event.locationInWindow.x, y: Self.size.height - event.locationInWindow.y),
                              colors: [theme.working, theme.waiting, theme.failed, theme.done, theme.ink], start: Date())
        burst = next
        DispatchQueue.main.asyncAfter(deadline: .now() + PixelBurst.duration) {
            if burst?.id == next.id { burst = nil }
        }
    }

    private func resolveTask(_ task: AgentTask) {
        let observation = TaskResolutionObservation(id: task.id, source: task.source,
                                                    title: task.title, status: task.status,
                                                    revision: task.answerRevision)
        do {
            try resolutions.markResolved(observation)
            inbox.markRead(id: task.id)
            showResolved = true
            celebrate()
            resolutionFeedback = "已移到下方“已处理”，可取消勾选恢复。"
        } catch {
            resolutionFeedback = "保存已处理状态失败：\(error.localizedDescription)"
        }
    }

    private func resolveUnread(_ answer: UnreadAnswer) {
        if let task = store.tasks.first(where: { $0.id == answer.id }) {
            resolveTask(task)
            return
        }
        let observation = TaskResolutionObservation(id: answer.id, source: answer.source,
                                                    title: answer.title, status: "idle",
                                                    revision: answer.revision)
        do {
            try resolutions.markResolved(observation)
            inbox.markRead(id: answer.id)
            showResolved = true
            celebrate()
            resolutionFeedback = "已移到下方“已处理”，可取消勾选恢复。"
        } catch {
            resolutionFeedback = "保存已处理状态失败：\(error.localizedDescription)"
        }
    }

    private func restoreTask(id: String) {
        do {
            try resolutions.restore(id: id)
            resolutionFeedback = ""
        } catch {
            resolutionFeedback = "恢复任务失败：\(error.localizedDescription)"
        }
    }

    private var categoryTabs: some View {
        HStack(alignment: .bottom, spacing: 6) {
            ForEach(SourceCategory.allCases) { category in
                let selected = selectedCategory == category
                Button {
                    selectedCategory = category
                    categoryInitialized = true
                } label: {
                    HStack(spacing: 8) {
                        PixelText(category.title, bold: true)
                        countChip(filterCount(in: category))
                    }
                    .foregroundStyle(theme.ink)
                    .frame(maxWidth: .infinity)
                    .frame(height: selected ? 36 : 30)
                    .background(alignment: .top) {
                        ZStack {
                            PixelBox().fill(theme.ink)
                            PixelBox().fill(selected ? theme.paper : theme.desk).padding(2)
                        }
                        .padding(.bottom, -6)
                        .clipped()
                    }
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .padding(.bottom, selected ? -2 : 0)
                .zIndex(selected ? 1 : 0)
                .help("查看 \(category.title) 的任务")
                .accessibilityAddTraits(selected ? .isSelected : [])
            }
        }
        .padding(.horizontal, 12)
        .frame(height: 46, alignment: .bottom)
        .accessibilityElement(children: .contain)
        .accessibilityLabel("任务来源分类")
    }

    private var conversationTabs: some View {
        HStack(spacing: 12) {
            ForEach(ConversationFilter.allCases) { filter in
                let selected = selectedFilter == filter
                let fill = filter == .active ? theme.active : theme.attention
                Button {
                    selectedFilter = filter
                } label: {
                    HStack(spacing: 8) {
                        PixelText(filter.title, bold: true)
                        countChip(filter == .active ? visibleTasks(in: selectedCategory, filter: .active).count
                            : filterCountForNeeds(in: selectedCategory), on: selected ? fill : nil)
                    }
                    .frame(maxWidth: .infinity)
                    .frame(height: 34)
                }
                .buttonStyle(PixelButtonStyle(fill: selected ? fill : nil,
                                              ink: selected ? theme.activeInk : nil, sunken: selected))
                .help("查看\(filter.title)")
                .accessibilityAddTraits(selected ? .isSelected : [])
            }
        }
        .accessibilityElement(children: .contain)
        .accessibilityLabel("对话状态筛选")
    }

    /// A count in inverted colors; `on` is the fill of the selected button around it.
    private func countChip(_ count: Int, on fill: Color? = nil) -> some View {
        PixelText("\(count)")
            .foregroundStyle(fill ?? theme.card)
            .padding(.horizontal, 5).padding(.vertical, 1)
            .background(fill == nil ? theme.ink : theme.activeInk)
    }

    private func chooseInitialCategoryIfNeeded() {
        guard !categoryInitialized, store.hasSnapshot else { return }
        var best = SourceCategory.gpt
        for candidate in [SourceCategory.claude] {
            if store.activeCount(in: candidate) > store.activeCount(in: best) {
                best = candidate
            }
        }
        selectedCategory = best
        categoryInitialized = true
    }

    private func applyRoute() {
        if let category = SourceCategory.allCases.first(where: { $0.includes(route.source) }) {
            selectedCategory = category
            categoryInitialized = true
        }
        selectedFilter = .needsHandling
    }

    private func sectionTitle(_ title: String, count: Int? = nil) -> some View {
        HStack(spacing: 8) {
            PixelText(title, bold: true)
            if let count { PixelText("\(count)") }
        }
        .foregroundStyle(theme.ink)
    }

    private func emptyLabel(_ text: String) -> some View {
        PixelText(text)
            .foregroundStyle(theme.muted)
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(.vertical, 4)
    }

    private func notice(_ text: String, color: Color? = nil) -> some View {
        HStack(alignment: .top, spacing: 10) {
            PixelIcon.alert.padding(.top, 2)
            PixelText(text)
        }
        .foregroundStyle(color == nil ? theme.ink : theme.activeInk)
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(10)
        .pixelFrame(color ?? theme.card, line: theme.ink)
    }
}

private class HoverHostingView<Content: View>: NSHostingView<Content> {
    var onEnter: (() -> Void)?
    var onExit: (() -> Void)?
    var onMove: (() -> Void)?
    private var tracking: NSTrackingArea?

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let tracking { removeTrackingArea(tracking) }
        let area = NSTrackingArea(rect: bounds,
                                  options: [.mouseEnteredAndExited, .activeAlways, .inVisibleRect, .mouseMoved],
                                  owner: self, userInfo: nil)
        addTrackingArea(area)
        tracking = area
    }

    override func mouseEntered(with event: NSEvent) { onEnter?() }
    override func mouseExited(with event: NSEvent) { onExit?() }
    override func mouseMoved(with event: NSEvent) { onMove?() }
}

private final class DraggablePetView<Content: View>: HoverHostingView<Content> {
    override func mouseDown(with event: NSEvent) {
        onEnter?()
        window?.performDrag(with: event)
        onMove?()
    }
}

private final class FloatingPanel: NSPanel {
    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { false }
}

@MainActor
private final class PetAppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate {
    private let store = TaskStore()
    private let inbox = AnswerInbox()
    private let resolutions = ManualResolutionStore()
    private let thoughtStore = ThoughtStore()
    private let notifier = LocalNotifier()
    private let route = DashboardRoute()
    private let look = PetLook()
    private var petWindow: FloatingPanel!
    private var dashboardWindow: FloatingPanel!
    private var lookMenu: LookMenu?
    private var hoverTimer: Timer?
    private var outsideSince: Date?
    private var collectorProcess: Process?
    private var pendingNotificationTaskIDs: [String] = []

    func applicationDidFinishLaunching(_ notification: Notification) {
        notifier.prepare(onOpen: { [weak self] taskID in self?.openFromNotification(taskID) })
        if ProcessInfo.processInfo.arguments.contains("--notification-icon-test") {
            UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound]) { granted, authorizationError in
                if let authorizationError {
                    NSLog("Agent Pet icon test authorization failed: %@", authorizationError.localizedDescription)
                }
                guard granted else { return }
                let content = UNMutableNotificationContent()
                content.title = "Agent Pet 图标测试"
                content.body = "请查看这条提醒左侧的应用图标。"
                let request = UNNotificationRequest(
                    identifier: "agent-pet.icon-test.\(UUID().uuidString)",
                    content: content,
                    trigger: nil
                )
                UNUserNotificationCenter.current().add(request) { error in
                    if let error { NSLog("Agent Pet icon test notification failed: %@", error.localizedDescription) }
                    DispatchQueue.main.asyncAfter(deadline: .now() + 4) { NSApp.terminate(nil) }
                }
            }
            Timer.scheduledTimer(withTimeInterval: 90, repeats: false) { _ in NSApp.terminate(nil) }
            return
        }
        store.onSnapshot = { [weak self] tasks, ignoredIDs in
            self?.handleSnapshot(tasks, ignoredIDs: ignoredIDs)
        }
        if store.hasSnapshot { handleSnapshot(store.tasks, ignoredIDs: store.ignoredTaskIDs) }
        let petSize = PetView.size
        let screen = NSScreen.main?.visibleFrame ?? NSRect(x: 0, y: 0, width: 1200, height: 800)
        let petFrame = NSRect(x: screen.maxX - petSize.width - 28,
                              y: screen.minY + 28,
                              width: petSize.width, height: petSize.height)
        petWindow = makePanel(frame: petFrame, shadow: false)
        petWindow.delegate = self
        let petView = DraggablePetView(rootView: PetView(store: store, inbox: inbox, look: look, onHover: { [weak self] hovering in
            if hovering { self?.showDashboard() } else { self?.checkHoverSoon() }
        }))
        petView.onEnter = { [weak self] in self?.showDashboard() }
        petView.onExit = { [weak self] in self?.checkHoverSoon() }
        petView.onMove = { [weak self] in self?.positionDashboard() }
        petWindow.contentView = petView
        petWindow.orderFrontRegardless()

        dashboardWindow = makePanel(frame: NSRect(origin: .zero, size: DashboardView.size), shadow: false)
        let dashboardView = HoverHostingView(rootView: DashboardView(
            store: store,
            inbox: inbox,
            resolutions: resolutions,
            thoughtStore: thoughtStore,
            route: route,
            look: look,
            onClose: { [weak self] in self?.hideDashboard() },
            onQuit: { NSApp.terminate(nil) }
        ))
        dashboardView.onEnter = { [weak self] in self?.outsideSince = nil }
        dashboardView.onExit = { [weak self] in self?.checkHoverSoon() }
        dashboardWindow.contentView = dashboardView
        lookMenu = LookMenu(look: look, panel: makePanel(frame: NSRect(origin: .zero, size: LookPicker.size), shadow: false),
                            onQuit: { NSApp.terminate(nil) })
        startCollector()
        hoverTimer = Timer.scheduledTimer(withTimeInterval: 0.15, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.checkHover() }
        }
        let pending = pendingNotificationTaskIDs
        pendingNotificationTaskIDs.removeAll()
        pending.forEach(openFromNotification)
    }

    private func handleSnapshot(_ tasks: [AgentTask], ignoredIDs: [String]) {
        var ignored = Set(ignoredIDs)
        ignored.formUnion(tasks.filter { $0.id.hasPrefix("claude-agent:") }.map(\.id))
        ignored.formUnion(inbox.unread.filter { $0.id.hasPrefix("claude-agent:") }.map(\.id))
        ignored.formUnion(resolutions.resolved.filter { $0.id.hasPrefix("claude-agent:") }.map(\.id))
        inbox.discard(ids: ignored)
        resolutions.discard(ids: ignored)
        let tasks = tasks.filter { !ignored.contains($0.id) }
        let resolutionObservations = tasks.map { task in
            TaskResolutionObservation(id: task.id, source: task.source, title: task.title,
                                      status: task.status, revision: task.answerRevision)
        }
        resolutions.reconcile(resolutionObservations)
        let observations = tasks.map { task in
            AnswerObservation(id: task.id, source: task.source, title: task.title,
                              status: task.status, updatedAt: task.updatedAt,
                              revision: task.answerRevision, url: task.url)
        }
        let arrivals = inbox.ingest(observations)
        for entry in resolutions.resolved {
            if inbox.unread.first(where: { $0.id == entry.id })?.revision == entry.revision {
                inbox.markRead(id: entry.id)
            }
        }
        for answer in arrivals {
            notifier.notify(taskID: answer.id,
                            source: SourceStyle.label(answer.source),
                            title: answer.title)
        }
    }

    private func openFromNotification(_ taskID: String) {
        let task = store.tasks.first { $0.id == taskID }
        let answer = inbox.unread.first { $0.id == taskID }
        let destination = task?.destination ?? answer.flatMap {
            DestinationURL.forTask(id: $0.id, source: $0.source, raw: $0.url)
        }
        if let destination,
           NSWorkspace.shared.open(destination) {
            inbox.markRead(id: taskID)
            return
        }
        route.showNeedsHandling(source: task?.source ?? answer?.source ?? "")
        showDashboard()
    }

    func application(_ application: NSApplication, open urls: [URL]) {
        for url in urls {
            guard url.scheme == "agentpet",
                  let components = URLComponents(url: url, resolvingAgainstBaseURL: false),
                  components.fragment == nil else { continue }
            switch components.host {
            case "task":
                let queryID = components.queryItems?.first(where: { $0.name == "taskID" })?.value
                let pathID = components.percentEncodedPath.hasPrefix("/")
                    ? String(components.percentEncodedPath.dropFirst()).removingPercentEncoding : nil
                guard let taskID = queryID ?? pathID, !taskID.isEmpty else { continue }
                if dashboardWindow == nil {
                    pendingNotificationTaskIDs.append(taskID)
                } else {
                    openFromNotification(taskID)
                }
            case "notification-failed":
                guard components.path.isEmpty,
                      let items = components.queryItems, items.count == 3,
                      Set(items.map(\.name)) == Set(["taskID", "source", "title"]),
                      let taskID = items.first(where: { $0.name == "taskID" })?.value,
                      let source = items.first(where: { $0.name == "source" })?.value,
                      let title = items.first(where: { $0.name == "title" })?.value,
                      let unread = inbox.unread.first(where: { $0.id == taskID }),
                      SourceStyle.normalized(unread.source) == SourceStyle.normalized(source),
                      unread.title == title else { continue }
                notifier.notifyFromHelperFailure(taskID: taskID, source: source, title: title)
            default:
                continue
            }
        }
    }

    func applicationWillTerminate(_ notification: Notification) {
        hoverTimer?.invalidate()
        if let collectorProcess, collectorProcess.isRunning {
            collectorProcess.terminate()
        }
    }

    private func startCollector() {
        guard let collectorURL = Bundle.main.resourceURL?.appendingPathComponent("collector.py"),
              FileManager.default.fileExists(atPath: collectorURL.path) else { return }
        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/python3")
        process.arguments = [collectorURL.path, "--parent-pid", String(ProcessInfo.processInfo.processIdentifier)]
        do {
            try process.run()
            collectorProcess = process
        } catch {
            NSLog("Agent Pet collector could not start: %@", error.localizedDescription)
        }
    }

    func windowDidMove(_ notification: Notification) {
        guard let moved = notification.object as? NSWindow, moved === petWindow else { return }
        positionDashboard()
    }

    private func makePanel(frame: NSRect, shadow: Bool) -> FloatingPanel {
        let panel = FloatingPanel(contentRect: frame,
                                  styleMask: [.borderless, .nonactivatingPanel],
                                  backing: .buffered, defer: false)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = shadow
        panel.level = .floating
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        return panel
    }

    private func showDashboard() {
        guard dashboardWindow != nil else { return }
        outsideSince = nil
        positionDashboard()
        if !dashboardWindow.isVisible {
            dashboardWindow.orderFrontRegardless()
        }
    }

    private func hideDashboard() {
        dashboardWindow?.orderOut(nil)
        outsideSince = nil
    }

    private func checkHoverSoon() {
        outsideSince = Date()
    }

    private func checkHover() {
        guard petWindow != nil, dashboardWindow != nil else { return }
        let pointer = NSEvent.mouseLocation
        let overPet = petWindow.frame.insetBy(dx: -5, dy: -5).contains(pointer)
        if overPet {
            if !dashboardWindow.isVisible { showDashboard() }
            outsideSince = nil
            return
        }
        guard dashboardWindow.isVisible else { return }
        let overDashboard = dashboardWindow.frame.insetBy(dx: -5, dy: -5).contains(pointer)
        if overDashboard {
            outsideSince = nil
            return
        }
        if let outsideSince {
            if Date().timeIntervalSince(outsideSince) > 0.4 { hideDashboard() }
        } else {
            outsideSince = Date()
        }
    }

    private func positionDashboard() {
        guard petWindow != nil, dashboardWindow != nil else { return }
        let pet = petWindow.frame
        let visible = NSScreen.screens.first(where: { $0.frame.contains(NSPoint(x: pet.midX, y: pet.midY)) })?.visibleFrame
            ?? NSScreen.main?.visibleFrame
            ?? NSRect(x: 0, y: 0, width: 1200, height: 800)
        let size = dashboardWindow.frame.size
        let rightX = pet.maxX + 8
        let leftX = pet.minX - size.width - 8
        let x: CGFloat
        if rightX + size.width <= visible.maxX - 8 {
            x = rightX
        } else if leftX >= visible.minX + 8 {
            x = leftX
        } else {
            x = max(visible.minX + 8, min(rightX, visible.maxX - size.width - 8))
        }
        let y = max(visible.minY + 8, min(pet.midY - size.height / 2, visible.maxY - size.height - 8))
        let current = dashboardWindow.frame.origin
        if abs(current.x - x) > 0.5 || abs(current.y - y) > 0.5 {
            dashboardWindow.setFrameOrigin(NSPoint(x: x, y: y))
        }
    }
}

@main
private struct AgentPetApp {
    static func main() {
        if ProcessInfo.processInfo.arguments.contains("--claude-desktop-diagnostic") {
            switch ClaudeDesktopAX.scan() {
            case .unavailable(let reason):
                print("Claude desktop scan: \(reason)")
            case .observed(let conversations):
                let running = conversations.filter { $0.status == "working" }.count
                let linked = conversations.filter { $0.url != nil }.count
                print("Claude desktop scan: \(conversations.count) chats, \(running) running, \(linked) linked")
            }
            return
        }
        let app = NSApplication.shared
        app.setActivationPolicy(.accessory)
        let delegate = PetAppDelegate()
        app.delegate = delegate
        app.run()
    }
}
