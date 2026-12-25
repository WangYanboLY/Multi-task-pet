import Foundation

/// The answers ticked off or opened from the pet. Codex and Claude only notice
/// the ones that are opened in their own windows.
@MainActor
final class AnswerInbox: ObservableObject {
    /// The last answer dealt with in each conversation.
    @Published private var read: [String: String]
    private static let key = "readAnswers"

    /// A change to the notification reason alone isn't a new answer.
    private struct AnswerKey: Hashable {
        let id: String
        let revision: String

        init(_ task: AgentTask) {
            id = task.id
            revision = task.revision
        }
    }

    @Published private(set) var showingNewAnswer = false
    private var seen: Set<AnswerKey> = []
    private var unread: Set<AnswerKey> = []
    private var expiry: Task<Void, Never>?

    init() {
        read = UserDefaults.standard.dictionary(forKey: Self.key) as? [String: String] ?? [:]
    }

    deinit { expiry?.cancel() }

    func isRead(_ task: AgentTask) -> Bool {
        task.lane == .answers && read[task.id] == task.revision
    }

    func markRead(_ tasks: [AgentTask]) {
        for task in tasks where task.lane == .answers {
            read[task.id] = task.revision
            unread.remove(AnswerKey(task))
        }
        if unread.isEmpty { stopReaction() }
        UserDefaults.standard.set(read, forKey: Self.key)
    }

    /// Record every snapshot, including startup and other themes, so restoring a
    /// conversation or switching pets cannot replay an old answer. Browser tabs only
    /// report some seconds after a launch, so an answer from before it is never new.
    /// Returns true once per batch that starts or renews the reaction.
    @discardableResult
    func observeAnswers(_ tasks: [AgentTask], resolutions: ManualResolutionStore, since launch: Date, allowReaction: Bool) -> Bool {
        var arrived = false
        unread.removeAll(keepingCapacity: true)
        for task in tasks where task.lane == .answers {
            let key = AnswerKey(task)
            let fresh = seen.insert(key).inserted
            guard task.isVisible(inbox: self, resolutions: resolutions) else { continue }
            unread.insert(key)
            // In this lane the collector dates a task by when its answer was finished.
            if fresh, TimeText.date(task.updatedAt).map({ $0 >= launch }) ?? true { arrived = true }
        }
        guard allowReaction, !unread.isEmpty else { stopReaction(); return false }
        guard arrived else { return false }

        expiry?.cancel()
        showingNewAnswer = true
        let deadline = ContinuousClock.now + .seconds(3)
        expiry = Task { [weak self] in
            try? await Task.sleep(until: deadline, clock: .continuous)
            guard !Task.isCancelled else { return }
            self?.stopReaction()
        }
        return true
    }

    func stopReaction() {
        expiry?.cancel()
        expiry = nil
        if showingNewAnswer { showingNewAnswer = false }
    }
}
