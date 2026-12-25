import AppKit
import os
import UserNotifications

private let notificationLogger = Logger(subsystem: "local.agentpet.desktop", category: "notifications")

/// Sends each notification through the small app that carries its source's icon,
/// or from the main app when that is not possible.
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
            title = "\(source) · \(isShort ? reason : reason.components(separatedBy: "：")[0])"
            body = isShort ? task.displayTitle : task.displayTitle + "\n" + reason
        }
    }

    private let center = UNUserNotificationCenter.current()
    private var isAuthorized: Bool?
    private var pending: [Message] = []
    private var onOpen: ((String) -> Void)?

    /// Call during app startup, before notifications can be delivered.
    func prepare(onOpen: @escaping (String) -> Void) {
        self.onOpen = onOpen
        center.delegate = self
    }

    func notify(_ task: AgentTask, silent: Bool = false) {
        let message = Message(task, silent: silent)
        if let url = Self.helperURL(for: message, source: task.source), NSWorkspace.shared.open(url) { return }
        notificationLogger.notice("Source notification helper unavailable; using main app")
        deliver(message)
    }

    /// Called when a helper accepted a message but could not show it.
    func notifyFromMainApp(_ task: AgentTask, silent: Bool = false) { deliver(Message(task, silent: silent)) }

    private static func helperURL(for message: Message, source: String) -> URL? {
        guard let category = SourceCategory.allCases.first(where: { $0.includes(source) }) else { return nil }
        var components = URLComponents()
        components.scheme = "agentpet-" + category.rawValue
        components.host = "notify"
        components.queryItems = [
            URLQueryItem(name: "taskID", value: message.taskID),
            URLQueryItem(name: "title", value: String(message.title.prefix(80))),
            URLQueryItem(name: "body", value: String(message.body.prefix(500)))
        ]
        if message.silent { components.queryItems?.append(URLQueryItem(name: "silent", value: "1")) }
        return components.url
    }

    /// Asks for permission only when there is something to show.
    private func deliver(_ message: Message) {
        if let isAuthorized {
            if isAuthorized { schedule(message) }
            return
        }
        pending.append(message)
        guard pending.count == 1 else { return }
        center.requestAuthorization(options: [.alert, .sound]) { [weak self] granted, error in
            if let error {
                notificationLogger.error("Notification authorization failed: \(error.localizedDescription, privacy: .public)")
            }
            Task { @MainActor [weak self] in
                guard let self else { return }
                self.isAuthorized = granted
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
        if let taskID = response.notification.request.content.userInfo["taskID"] as? String {
            Task { @MainActor [weak self] in self?.onOpen?(taskID) }
        }
        completionHandler()
    }
}
