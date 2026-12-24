import Foundation

/// The answers ticked off or opened from the pet. Codex and Claude only notice
/// the ones that are opened in their own windows.
@MainActor
final class AnswerInbox: ObservableObject {
    /// The last answer dealt with in each conversation.
    @Published private var read: [String: String]
    private static let key = "readAnswers"

    init() {
        read = UserDefaults.standard.dictionary(forKey: Self.key) as? [String: String] ?? [:]
    }

    func isRead(_ task: AgentTask) -> Bool {
        task.lane == .answers && read[task.id] == task.revision
    }

    func markRead(_ tasks: [AgentTask]) {
        for task in tasks where task.lane == .answers { read[task.id] = task.revision }
        UserDefaults.standard.set(read, forKey: Self.key)
    }
}
