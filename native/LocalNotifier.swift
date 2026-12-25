import Foundation
import os
import UserNotifications

private let notificationLogger = Logger(subsystem: "local.agentpet.desktop", category: "notifications")

/// Sends every notification, and opens the conversation of the one that is clicked.
@MainActor
final class LocalNotifier: NSObject, UNUserNotificationCenterDelegate {
    private struct Message {
        let taskID: String
        let title: String
        let body: String
        let silent: Bool

        /// "Claude Code · 在等你批准" over the conversation's title. A long reason moves into the body.
        init(_ task: AgentTask, silent: Bool) {
            self.silent = silent
            let source = SourceStyle.label(task.source, id: task.id), reason = task.reason ?? "有新回答"
            let isShort = reason.count <= 16
            taskID = task.id
            title = String("\(source) · \(isShort ? reason : reason.components(separatedBy: "：")[0])".prefix(80))
            body = String((isShort ? task.displayTitle : task.displayTitle + "\n" + reason).prefix(500))
        }
    }

    private let center = UNUserNotificationCenter.current()
    private var pending: [Message] = []
    private var onOpen: ((String) -> Void)?

    /// Call before the app has finished launching: a click on a notification may be what started it.
    func prepare(onOpen: @escaping (String) -> Void) {
        self.onOpen = onOpen
        center.delegate = self
    }

    /// Asks for permission only when there is something to show. macOS puts the question to the user once and
    /// answers from System Settings afterwards, so a change made there counts without a restart.
    func notify(_ task: AgentTask, silent: Bool = false) {
        guard !task.id.isEmpty, task.id.utf8.count <= 512 else { return }
        pending.append(Message(task, silent: silent))
        guard pending.count == 1 else { return }
        center.requestAuthorization(options: [.alert, .sound]) { [weak self] granted, error in
            if let error {
                notificationLogger.error("Notification authorization failed: \(error.localizedDescription, privacy: .public)")
            }
            Task { @MainActor [weak self] in
                guard let self else { return }
                if granted { self.pending.forEach(self.schedule) }
                self.pending.removeAll()
            }
        }
    }

    private func schedule(_ message: Message) {
        let content = UNMutableNotificationContent()
        content.title = message.title
        content.body = message.body
        if !message.silent { content.sound = .default }
        content.userInfo = ["taskID": message.taskID]
        center.add(UNNotificationRequest(identifier: "agent-pet.\(UUID().uuidString)", content: content, trigger: nil)) { error in
            if let error {
                notificationLogger.error("Could not schedule local notification: \(error.localizedDescription, privacy: .public)")
            }
        }
    }

    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter, willPresent notification: UNNotification,
                                            withCompletionHandler completionHandler: @escaping (UNNotificationPresentationOptions) -> Void) {
        completionHandler(notification.request.content.sound == nil ? [.banner] : [.banner, .sound])
    }

    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter, didReceive response: UNNotificationResponse,
                                            withCompletionHandler completionHandler: @escaping () -> Void) {
        guard response.actionIdentifier == UNNotificationDefaultActionIdentifier,
              let taskID = response.notification.request.content.userInfo["taskID"] as? String,
              !taskID.isEmpty, taskID.utf8.count <= 512 else {
            completionHandler()
            return
        }
        Task { @MainActor [weak self] in
            self?.onOpen?(taskID)
            completionHandler()
        }
    }
}
