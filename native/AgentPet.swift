import AppKit
import ApplicationServices
import SwiftUI
import UserNotifications

private struct PetView: View {
    static let size = NSSize(width: 124, height: 142)
    /// Room above the count circles for a hop.
    private static let headroom: CGFloat = 16
    private static let circles: [(lane: Lane, center: CGPoint, diameter: CGFloat)] = [
        (.running, CGPoint(x: 20.5, y: 22), 21),
        (.answers, CGPoint(x: 51, y: 25.5), 29),
        (.attention, CGPoint(x: 79, y: 14), 23)
    ]

    @ObservedObject var store: TaskStore
    @ObservedObject var inbox: AnswerInbox
    @ObservedObject var resolutions: ManualResolutionStore
    @ObservedObject var look: PetLook
    let onHover: (Bool) -> Void
    let onLane: (Lane) -> Void
    @StateObject private var motion = PetMotion()
    @State private var answers = 0

    var body: some View {
        let overview = Overview(store: store, inbox: inbox, resolutions: resolutions)
        let pose = motion.pose
        let rise = CGFloat(pose.lift) * 3.5
        ZStack(alignment: .topLeading) {
            Color.clear
            Ellipse()
                .fill(look.theme.style == .pixel ? Color(hex: 0x2637CB) : PetSkin.ink.opacity(0.22))
                .frame(width: 95 - rise * 2, height: 10.5)
                .offset(x: 7 + rise, y: 113)
            PetFigure(pet: look.pet, pose: pose)
                .offset(x: -1, y: 32.5 - rise)
            ForEach(Self.circles, id: \.lane) { circle in
                LaneBadge(lane: circle.lane, count: overview.count(circle.lane), theme: look.theme, diameter: circle.diameter)
                    .onHover { if $0 { onLane(circle.lane) } }
                    .position(circle.center)
            }
            .offset(y: pose.lift > 0 ? -rise : (pose.bent ? 1 : 0))
            if pose.asleep {
                PetDream(frame: pose.dream).offset(x: 94, y: 0)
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
            answers = overview.count(.answers)
            motion.isWorking = overview.count(.running) > 0
            motion.isHandDrawn = look.theme.style == .line
        }
        .onChange(of: look.theme.id) { _ in motion.isHandDrawn = look.theme.style == .line }
        .onChange(of: overview.count(.running)) { motion.isWorking = $0 > 0 }
        .onChange(of: overview.count(.answers)) { count in
            if count > answers { motion.hop(times: 2) }
            answers = count
        }
        .onChange(of: look.pet.id) { _ in motion.hop() }
        .accessibilityLabel("Agent Pet，" + Lane.allCases.map { "\($0.title) \(overview.count($0))" }.joined(separator: "，"))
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
    var onMenu: (() -> Void)?

    override func rightMouseDown(with event: NSEvent) { onMenu?() }

    /// A control-click asks for a menu before it counts as a click.
    override func menu(for event: NSEvent) -> NSMenu? {
        if event.type == .leftMouseDown { onMenu?() }
        return nil
    }

    override func mouseDown(with event: NSEvent) {
        guard !event.modifierFlags.contains(.control) else { return }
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
    private let library = ConversationLibrary()
    private let notifier = LocalNotifier()
    private let route = DashboardRoute()
    private let look = PetLook()
    private var petWindow: FloatingPanel!
    private var dashboardWindow: FloatingPanel!
    private var lookMenu: LookMenu?
    private var hoverTimer: Timer?
    private var outsideSince: Date?
    private var collectorProcess: Process?
    private var isQuitting = false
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
        let petView = DraggablePetView(rootView: PetView(store: store, inbox: inbox, resolutions: resolutions, look: look,
                                                         onHover: { [weak self] hovering in
            if hovering { self?.showDashboard() } else { self?.checkHoverSoon() }
        }, onLane: { [weak self] lane in self?.route.show(lane) }))
        petView.onEnter = { [weak self] in self?.showDashboard() }
        petView.onExit = { [weak self] in self?.checkHoverSoon() }
        petView.onMove = { [weak self] in self?.positionDashboard() }
        petView.onMenu = { [weak self] in self?.toggleLookPicker() }
        petWindow.contentView = petView
        petWindow.orderFrontRegardless()

        dashboardWindow = makePanel(frame: NSRect(origin: .zero, size: DashboardView.size), shadow: false)
        let dashboardView = HoverHostingView(rootView: DashboardView(
            store: store,
            inbox: inbox,
            resolutions: resolutions,
            thoughtStore: thoughtStore,
            library: library,
            route: route,
            look: look,
            onClose: { [weak self] in self?.hideDashboard() },
            onChangeLook: { [weak self] in self?.toggleLookPicker() },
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
                            source: SourceStyle.label(answer.source, id: answer.id),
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
        route.show(.answers)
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
                      SourceStyle.normalized(SourceStyle.label(unread.source, id: unread.id)) == SourceStyle.normalized(source),
                      unread.title == title else { continue }
                notifier.notifyFromHelperFailure(taskID: taskID, source: source, title: title)
            default:
                continue
            }
        }
    }

    func applicationWillTerminate(_ notification: Notification) {
        isQuitting = true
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
        // A collector left over from a previous launch may still hold the port for a moment.
        process.terminationHandler = { [weak self] _ in
            DispatchQueue.main.asyncAfter(deadline: .now() + 3) {
                guard let self, !self.isQuitting else { return }
                self.startCollector()
            }
        }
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

    private func toggleLookPicker() {
        hideDashboard()
        lookMenu?.toggle(beside: petWindow.frame)
    }

    private func showDashboard() {
        guard dashboardWindow != nil, lookMenu?.isOpen != true else { return }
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
