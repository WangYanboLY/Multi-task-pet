import AppKit
import ApplicationServices
import Combine
import SwiftUI
import UserNotifications

private struct PetView: View {
    static let size = NSSize(width: 124, height: 158)
    /// Room for a hop above the count circles, which float higher over the taller drawn pets.
    private static let headroom: CGFloat = 32
    private static let lift: CGFloat = 16
    private static let circles: [(lane: Lane, center: CGPoint)] = [
        (.running, CGPoint(x: 25, y: 20)),
        (.answers, CGPoint(x: 54, y: 16)),
        (.attention, CGPoint(x: 83, y: 20))
    ]

    @ObservedObject var store: TaskStore
    @ObservedObject var inbox: AnswerInbox
    @ObservedObject var resolutions: ManualResolutionStore
    @ObservedObject var look: PetLook
    let onHover: (Bool) -> Void
    let onLane: (Lane) -> Void

    var body: some View {
        let overview = Overview(store: store, inbox: inbox, resolutions: resolutions)
        Group {
            if look.pet.usesOwnArtwork {
                ZStack(alignment: .topLeading) {
                    Color.clear
                    PetFigure(pet: look.pet, scale: 1.14, status: overview.taskIcon, animate: true)
                        .offset(x: -9.5, y: 20.6)
                    badges(overview).offset(y: -Self.lift)
                }
                .offset(y: Self.headroom)
                .frame(width: Self.size.width, height: Self.size.height, alignment: .topLeading)
                .contentShape(Rectangle())
                .onHover(perform: onHover)
                .transaction { $0.animation = nil }
            } else {
                MovingFigure(overview: overview, key: look.key, onHover: onHover) { pose in
                    figure(overview, pose: pose)
                }
            }
        }
        .accessibilityLabel("Agent Pet，" + Lane.allCases.map { "\($0.title) \(overview.count($0))" }.joined(separator: "，"))
    }

    private func badges(_ overview: Overview) -> some View {
        ForEach(Self.circles, id: \.lane) { circle in
            DesktopCounter(lane: circle.lane, count: overview.count(circle.lane), theme: look.theme)
                .onHover { if $0 { onLane(circle.lane) } }
                .position(circle.center)
        }
    }

    private func figure(_ overview: Overview, pose: PetPose) -> some View {
        let rise = CGFloat(pose.lift) * 3.5
        let isPixel = look.theme.style == .pixel
        return ZStack(alignment: .topLeading) {
            Color.clear
            Ellipse()
                .fill(isPixel ? Color(hex: 0x2637CB) : look.theme.colors.ink.opacity(0.2))
                .frame(width: 95 - rise * 2, height: 10.5)
                .offset(x: 7 + rise, y: 113)
            if isPixel {
                PetFigure(pet: look.pet, pose: pose).offset(x: -1, y: 32.5 - rise)
            } else {
                PetFigure(pet: look.pet, scale: 1.14, pose: pose).stickerEdge().offset(x: -9.5, y: 20.6 - rise)
            }
            badges(overview)
                .offset(y: (isPixel ? 0 : -Self.lift) + (pose.lift > 0 ? -rise : (pose.bent ? 1 : 0)))
            if pose.asleep {
                PetDream(frame: pose.dream, theme: look.theme).offset(x: isPixel ? 94 : 88, y: isPixel ? 0 : 26)
            }
        }
        .offset(y: Self.headroom)
        .frame(width: Self.size.width, height: Self.size.height, alignment: .topLeading)
        .contentShape(Rectangle())
    }
}

/// Only animated themes own a motion clock.
private struct MovingFigure<Content: View>: View {
    let overview: Overview
    let key: String
    let onHover: (Bool) -> Void
    let content: (PetPose) -> Content
    @StateObject private var motion = PetMotion()
    @State private var answers = 0

    var body: some View {
        content(motion.pose)
            .onHover { hovering in
                if hovering { motion.hop() }
                onHover(hovering)
            }
            .onAppear {
                answers = overview.count(.answers)
                motion.isWorking = overview.count(.running) > 0
            }
            .onChange(of: overview.count(.running)) { motion.isWorking = $0 > 0 }
            .onChange(of: overview.count(.answers)) { count in
                if count > answers { motion.hop(times: 2) }
                answers = count
            }
            .onChange(of: key) { _ in motion.hop() }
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
    private var shadows: AnyCancellable?
    private var themeChange: AnyCancellable?
    private var suona: NSSound?
    private var pendingNotificationTaskIDs: [String] = []
    private let launchedAt = Date()
    /// What the user has been told about, or nil until the first fresh snapshot.
    private var announced: Set<String>?

    func applicationWillFinishLaunching(_ notification: Notification) {
        notifier.prepare(onOpen: { [weak self] taskID in self?.openFromNotification(taskID) })
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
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
        store.onSnapshot = { [weak self] in self?.handleSnapshot($0) }
        if store.hasSnapshot { handleSnapshot(store.tasks) }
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
        let picker = makePanel(frame: NSRect(origin: .zero, size: LookPicker.size), shadow: false)
        lookMenu = LookMenu(look: look, panel: picker, onQuit: { NSApp.terminate(nil) })
        // Only a change of theme cancels a reaction. Reloading the current theme is harmless.
        themeChange = look.$theme.map(\.id).removeDuplicates().dropFirst().sink { [weak self] _ in
            self?.inbox.stopReaction()
            self?.suona?.stop()
        }
        // The pixel windows draw a hard shadow of their own.
        shadows = look.$theme.receive(on: DispatchQueue.main).sink { [weak self] theme in
            for window in [self?.dashboardWindow, picker] {
                window?.hasShadow = theme.style != .pixel
                window?.invalidateShadow()
            }
        }
        startCollector()
        hoverTimer = Timer.scheduledTimer(withTimeInterval: 0.15, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.checkHover() }
        }
        let pending = pendingNotificationTaskIDs
        pendingNotificationTaskIDs.removeAll()
        pending.forEach(openFromNotification)
    }

    private func playSuona() {
        if suona == nil, let url = Bundle.main.url(forResource: "suona", withExtension: "wav",
                                                  subdirectory: "skins/otto/family") {
            suona = NSSound(contentsOf: url, byReference: false)
        }
        guard let suona else { return }
        if suona.isPlaying { suona.stop() }
        suona.currentTime = 0
        suona.play()
    }

    private func handleSnapshot(_ tasks: [AgentTask]) {
        resolutions.reconcile(tasks.map(TaskResolutionObservation.init))
        // Share the notification startup baseline, independently of notification permission.
        // This runs last: handing over a notification can take a moment, and the three seconds start here.
        let isReady = announced != nil
        defer {
            let arrived = inbox.observeAnswers(tasks, resolutions: resolutions, since: launchedAt,
                                               allowReaction: isReady && look.pet.usesOwnArtwork)
            if arrived && look.theme.id == "otto" { playSuona() }
        }
        let waiting = tasks.filter { $0.lane == .answers || $0.lane == .attention }
        let events = Dictionary(waiting.map { ("\($0.id) \($0.revision) \($0.reason ?? "")", $0) }, uniquingKeysWith: { first, _ in first })
        guard let known = announced else {
            // Whatever is already there when the pet starts is not news.
            if let generated = TimeText.date(store.generatedAt), generated > launchedAt { announced = Set(events.keys) }
            return
        }
        announced = known.union(events.keys)
        for (event, task) in events where !known.contains(event) && !inbox.isRead(task) && !resolutions.isResolved(id: task.id) {
            notifier.notify(task, silent: look.theme.id == "otto" && task.lane == .answers)
        }
    }

    private func openFromNotification(_ taskID: String) {
        // The click or link that starts the app comes in before its windows are there.
        guard dashboardWindow != nil else { pendingNotificationTaskIDs.append(taskID); return }
        let task = store.tasks.first { $0.id == taskID }
        if let task, let destination = task.destination, NSWorkspace.shared.open(destination) {
            inbox.markRead([task])
            return
        }
        route.show(task?.lane ?? .answers)
        showDashboard()
    }

    /// Notifications from before 0.10.18 open their conversation through an agentpet://task link.
    func application(_ application: NSApplication, open urls: [URL]) {
        for url in urls {
            guard url.scheme == "agentpet",
                  let components = URLComponents(url: url, resolvingAgainstBaseURL: false),
                  components.host == "task", components.fragment == nil else { continue }
            let queryID = components.queryItems?.first(where: { $0.name == "taskID" })?.value
            let pathID = components.percentEncodedPath.hasPrefix("/")
                ? String(components.percentEncodedPath.dropFirst()).removingPercentEncoding : nil
            guard let taskID = queryID ?? pathID, !taskID.isEmpty else { continue }
            openFromNotification(taskID)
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
        if ProcessInfo.processInfo.arguments.contains("--authorization") {
            // Says whether macOS lets the app notify, without asking for it.
            UNUserNotificationCenter.current().getNotificationSettings { settings in
                let names: [UNAuthorizationStatus: String] = [.notDetermined: "not asked yet", .denied: "denied", .authorized: "allowed", .provisional: "provisional"]
                print(names[settings.authorizationStatus] ?? "unknown")
                exit(0)
            }
            RunLoop.main.run(until: Date().addingTimeInterval(5))
            return
        }
        let app = NSApplication.shared
        app.setActivationPolicy(.accessory)
        let delegate = PetAppDelegate()
        app.delegate = delegate
        app.run()
    }
}
