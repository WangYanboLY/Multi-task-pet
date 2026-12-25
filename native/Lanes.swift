import SwiftUI

/// The three things the pet counts. A lane has the same color and the same number
/// above the pet and in the panel.
enum Lane: String, CaseIterable, Identifiable, Decodable {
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

extension AgentTask {
    @MainActor
    func isVisible(inbox: AnswerInbox, resolutions: ManualResolutionStore) -> Bool {
        SourceCategory.allCases.contains { $0.includes(source) }
            && !inbox.isRead(self) && !resolutions.isResolved(id: id)
    }
}

/// What each lane holds right now. The pet and the panel both read this.
struct Overview {
    private let lanes: [Lane: [AgentTask]]
    let showingNewAnswer: Bool

    @MainActor
    init(store: TaskStore, inbox: AnswerInbox, resolutions: ManualResolutionStore) {
        showingNewAnswer = inbox.showingNewAnswer
        let open = store.tasks.filter { $0.isVisible(inbox: inbox, resolutions: resolutions) }
        lanes = Dictionary(uniqueKeysWithValues: Lane.allCases.map { lane in
            (lane, open.filter { $0.lane == lane }.sorted { $0.updatedAt > $1.updatedAt })
        })
    }

    func items(_ lane: Lane, in category: SourceCategory? = nil) -> [AgentTask] {
        lanes[lane, default: []].filter { category?.includes($0.source) ?? true }
    }

    func count(_ lane: Lane, in category: SourceCategory? = nil) -> Int { items(lane, in: category).count }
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
