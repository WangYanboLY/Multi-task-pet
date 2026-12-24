import SwiftUI

/// The three things the pet counts. A lane has the same color and the same number
/// above the pet and in the panel.
enum Lane: String, CaseIterable, Identifiable {
    case running
    case answers
    case attention

    var id: String { rawValue }

    var title: String {
        switch self {
        case .running: return "进行中"
        case .answers: return "新回答"
        case .attention: return "需要处理"
        }
    }

    var emptyMessage: String {
        switch self {
        case .running: return "没有正在跑的对话"
        case .answers: return "新回答都看过了"
        case .attention: return "没有等你处理的对话"
        }
    }
}

struct LaneItem: Identifiable {
    let id: String
    let source: String
    let title: String
    /// The conversation's own title when `title` is a generated summary.
    let original: String?
    let project: String?
    let status: String
    let time: String
    let progress: String?
    let destination: URL?
}

/// What each lane holds right now. The pet and the panel both read this.
struct Overview {
    private let lanes: [Lane: [LaneItem]]

    @MainActor
    init(store: TaskStore, inbox: AnswerInbox, resolutions: ManualResolutionStore) {
        func isKnown(_ source: String) -> Bool { SourceCategory.allCases.contains { $0.includes(source) } }
        let tasks = store.tasks.filter { isKnown($0.source) && !resolutions.isResolved(id: $0.id) }
        let byID = Dictionary(store.tasks.map { ($0.id, $0) }, uniquingKeysWith: { first, _ in first })
        lanes = [
            .running: tasks.filter { $0.normalizedStatus == "working" }.map(LaneItem.init),
            .answers: inbox.unread
                .filter { isKnown($0.source) && !resolutions.isResolved(id: $0.id) && !store.scheduledTaskIDs.contains($0.id) }
                .map { LaneItem($0, task: byID[$0.id]) },
            .attention: tasks
                .filter { ["waiting", "failed"].contains($0.normalizedStatus) && !store.scheduledTaskIDs.contains($0.id) }
                .map(LaneItem.init)
        ].mapValues { $0.sorted { $0.time > $1.time } }
    }

    func items(_ lane: Lane, in category: SourceCategory? = nil) -> [LaneItem] {
        lanes[lane, default: []].filter { category?.includes($0.source) ?? true }
    }

    func count(_ lane: Lane, in category: SourceCategory? = nil) -> Int { items(lane, in: category).count }
}

private extension LaneItem {
    init(_ task: AgentTask) {
        self.init(id: task.id, source: task.source, title: task.displayTitle,
                  original: task.hasDistinctTopicLabel ? task.title : nil, project: task.projectName,
                  status: task.normalizedStatus, time: task.updatedAt, progress: task.observedProgress,
                  destination: task.destination)
    }

    init(_ answer: UnreadAnswer, task: AgentTask?) {
        let title = task?.displayTitle ?? answer.title
        self.init(id: answer.id, source: answer.source, title: title.isEmpty ? "未命名对话" : title,
                  original: task?.hasDistinctTopicLabel == true ? task?.title : nil, project: task?.projectName,
                  status: "answered", time: answer.completedAt, progress: nil,
                  destination: DestinationURL.forTask(id: answer.id, source: answer.source, raw: answer.url))
    }
}

/// Any conversation this Mac knows about, however old.
struct Conversation: Decodable, Identifiable {
    let id: String
    let source: String
    let title: String
    let project: String?
    let updatedAt: String?
    let url: String?

    var destination: URL? { DestinationURL.forTask(id: id, source: source, raw: url) }
}

/// Reads the collector's list of every conversation.
@MainActor
final class ConversationLibrary: ObservableObject {
    @Published private(set) var conversations: [Conversation] = []

    private struct File: Decodable { let conversations: [Conversation] }
    private let fileURL = FileManager.default.homeDirectoryForCurrentUser
        .appendingPathComponent(".agent-pet/conversations.json")
    private var loadedAt: Date?

    func reload() {
        let modified = (try? FileManager.default.attributesOfItem(atPath: fileURL.path))?[.modificationDate] as? Date
        guard let modified, modified != loadedAt, let data = try? Data(contentsOf: fileURL) else { return }
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        guard let file = try? decoder.decode(File.self, from: data) else { return }
        conversations = file.conversations
        loadedAt = modified
    }

    func conversations(in category: SourceCategory, matching query: String) -> [Conversation] {
        let words = query.split(separator: " ")
        return conversations.filter { conversation in
            category.includes(conversation.source) && words.allSatisfy { word in
                conversation.title.localizedCaseInsensitiveContains(word)
                    || conversation.project?.localizedCaseInsensitiveContains(word) == true
            }
        }
    }
}
