import AppKit
import SwiftUI

/// Lets the pet and notifications bring a particular lane forward.
@MainActor
final class DashboardRoute: ObservableObject {
    @Published private(set) var version = 0
    private(set) var lane: Lane = .running

    func show(_ lane: Lane) {
        self.lane = lane
        version += 1
    }
}

struct DashboardView: View {
    static let size = NSSize(width: 418, height: 566)

    @ObservedObject var store: TaskStore
    @ObservedObject var inbox: AnswerInbox
    @ObservedObject var resolutions: ManualResolutionStore
    @ObservedObject var thoughtStore: ThoughtStore
    @ObservedObject var library: ConversationLibrary
    @ObservedObject var route: DashboardRoute
    @ObservedObject var look: PetLook
    let onClose: () -> Void
    let onChangeLook: () -> Void
    let onQuit: () -> Void

    /// Nil shows every conversation instead of one lane.
    @State private var lane: Lane? = .running
    @State private var category: SourceCategory = .claude
    @State private var query = ""
    @State private var thoughtDraft = ""
    @State private var feedback = ""
    @State private var showThoughts = false
    @State private var showResolved = false
    @State private var burst: PanelBurst?

    private var theme: PanelTheme { look.theme }
    private var colors: PanelTheme.Colors { look.theme.colors }

    var body: some View {
        let overview = Overview(store: store, inbox: inbox, resolutions: resolutions)
        PanelWindow(theme: theme) {
            VStack(spacing: 0) {
                titleBar(overview)
                laneBar(overview)
                sourceTabs(overview)
                Group {
                    if let lane { laneList(lane, overview) } else { everyConversation }
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
                .background(colors.paper)
                .overlay(alignment: .top) { PanelRule() }
                .overlay(alignment: .bottom) { PanelRule() }
                .zIndex(-1)
                composer
            }
        }
        .frame(width: Self.size.width, height: Self.size.height)
        .overlay { if let burst { burst.id(burst.id) } }
        .onAppear {
            library.reload()
            follow(route.lane)
        }
        .onChange(of: route.version) { _ in follow(route.lane) }
        .onChange(of: store.generatedAt) { _ in library.reload() }
    }

    // MARK: Header

    private func titleBar(_ overview: Overview) -> some View {
        HStack(spacing: 8) {
            HStack(spacing: 8) {
                Button(action: onChangeLook) {
                    PetFigure(pet: look.pet, scale: theme.style == .pixel ? 0.36 : 0.42,
                              status: overview.taskIcon, animateAnswers: true)
                        .frame(width: theme.style == .pixel ? 43 : 32)
                        .contentShape(Rectangle())
                }
                    .buttonStyle(.plain)
                    .help("换皮肤和主题")
                    .accessibilityLabel("换皮肤和主题")
                PanelText("Agent Pet", bold: true, scale: 2)
                    .foregroundStyle(colors.ink)
            }
            .padding(.horizontal, 8)
            .frame(maxHeight: .infinity)
            .background(colors.desk)
            Spacer()
            Button { store.reload() } label: { PanelIcon(.refresh).frame(width: 26, height: 26) }
                .help("立即刷新")
            Button(action: onClose) { PanelIcon(.close).frame(width: 26, height: 26) }
                .help("关闭面板")
            Button(action: onQuit) { PanelIcon(.power).frame(width: 26, height: 26) }
                .help("退出 Agent Pet")
        }
        .buttonStyle(PanelButtonStyle())
        .padding(.leading, 12).padding(.trailing, 14)
        .padding(.top, theme.titleInset)
        .frame(height: 46)
        .background(PanelTitleBar())
        .overlay(alignment: .bottom) { PanelRule() }
    }

    /// The same circles as above the pet, in the same order.
    private func laneBar(_ overview: Overview) -> some View {
        HStack(spacing: 0) {
            ForEach(Lane.allCases) { option in
                let selected = lane == option
                Button { show(option, overview) } label: {
                    HStack(spacing: 6) {
                        LaneBadge(lane: option, count: overview.count(option), theme: theme, diameter: 24)
                        PanelText(option.title, bold: true)
                    }
                    .fixedSize()
                    .padding(.horizontal, 7)
                    .frame(height: 36)
                }
                .buttonStyle(PanelButtonStyle(fill: selected ? theme.color(option) : nil,
                                              ink: selected ? colors.laneInk : nil, sunken: selected))
                .accessibilityAddTraits(selected ? .isSelected : [])
                Spacer(minLength: 4)
            }
            Button { lane = nil } label: {
                PanelText("全部", bold: true).fixedSize().padding(.horizontal, 9).frame(height: 36)
            }
            .buttonStyle(PanelButtonStyle(fill: lane == nil ? colors.ink : nil, ink: lane == nil ? colors.card : nil,
                                          sunken: lane == nil))
            .accessibilityAddTraits(lane == nil ? .isSelected : [])
        }
        .padding(.leading, 12).padding(.trailing, 14).padding(.top, 12)
    }

    /// The two sources split the selected circle's number between them.
    private func sourceTabs(_ overview: Overview) -> some View {
        HStack(alignment: .bottom, spacing: 6) {
            ForEach(SourceCategory.allCases) { option in
                let selected = category == option
                Button { category = option } label: {
                    HStack(spacing: 8) {
                        PanelText(option.title, bold: true)
                        CountChip(count: lane.map { overview.count($0, in: option) }
                                    ?? library.conversations(in: option, matching: query).count, lane: lane)
                    }
                    .foregroundStyle(colors.ink)
                    .frame(maxWidth: .infinity)
                    .frame(height: selected ? 38 : 32)
                    .background(alignment: .top) { TabBackground(selected: selected) }
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .padding(.bottom, selected ? -2 : 0)
                .zIndex(selected ? 1 : 0)
                .accessibilityAddTraits(selected ? .isSelected : [])
            }
        }
        .padding(.horizontal, 12)
        .frame(height: 52, alignment: .bottom)
    }

    // MARK: One lane

    private func laneList(_ lane: Lane, _ overview: Overview) -> some View {
        let items = overview.items(lane, in: category)
        return ScrollView {
            VStack(alignment: .leading, spacing: 12) {
                if store.isStale { notice("采集器未更新，快照超过 15 秒，以下状态可能过期") }
                if !store.message.isEmpty { notice(store.message) }
                if resolutions.storageError != nil { notice("已处理记录暂时无法保存；请检查本机存储。") }
                if items.isEmpty { empty(lane.emptyMessage) }
                if lane == .answers && items.count > 3 {
                    Button { inbox.markRead(items) } label: {
                        PanelText("\(category.title) 的全部已读").padding(.horizontal, 10).frame(height: 28)
                    }
                    .buttonStyle(PanelButtonStyle())
                    .frame(maxWidth: .infinity, alignment: .trailing)
                }
                ForEach(items) { item in
                    ConversationCard(task: item, lane: lane, onOpen: { open(item) }, onTick: { tick(item) })
                }
                if lane != .answers { resolvedSection }
                thoughtsSection
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(.leading, 12).padding(.trailing, 14).padding(.vertical, 14)
        }
        .scrollIndicators(.never)
        .id("\(lane.rawValue):\(category.rawValue)")
    }

    private func empty(_ text: String) -> some View {
        VStack(spacing: 4) {
            PetFigure(pet: look.pet, scale: 0.8, pose: PetPose(asleep: true), status: .quiet)
            PanelText(text).foregroundStyle(colors.muted)
        }
        .frame(maxWidth: .infinity)
        .padding(.top, 22).padding(.bottom, 14)
    }

    @ViewBuilder
    private var resolvedSection: some View {
        let entries = resolutions.resolved.filter { category.includes($0.source) }.sorted { $0.resolvedAt > $1.resolvedAt }
        if !entries.isEmpty {
            disclosure("已处理", count: entries.count, isOpen: $showResolved)
            if showResolved {
                ForEach(entries) { entry in
                    let task = store.tasks.first { $0.id == entry.id }
                    HStack(alignment: .top, spacing: 8) {
                        PanelCheckbox(isOn: true, label: "取消勾选即可恢复") { restore(entry.id) }
                        PanelText(task?.displayTitle ?? (entry.title.isEmpty ? "未命名对话" : entry.title), limit: 2)
                            .foregroundStyle(colors.muted)
                            .padding(.top, 4)
                    }
                }
            }
        }
    }

    @ViewBuilder
    private var thoughtsSection: some View {
        if !thoughtStore.thoughts.isEmpty {
            disclosure("随手想法", count: thoughtStore.thoughts.count, isOpen: $showThoughts)
            if showThoughts {
                ForEach(thoughtStore.thoughts.prefix(20)) { thought in
                    PanelText(thought.text)
                        .foregroundStyle(colors.ink)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .padding(10)
                        .panelFrame(colors.card)
                }
            }
        }
    }

    private func disclosure(_ title: String, count: Int, isOpen: Binding<Bool>) -> some View {
        Button { isOpen.wrappedValue.toggle() } label: {
            HStack(spacing: 8) {
                PanelIcon(isOpen.wrappedValue ? .down : .right).frame(width: 14, height: 14)
                PanelText(title, bold: true)
                PanelText("\(count)")
                Spacer()
            }
            .foregroundStyle(colors.muted)
            .frame(maxWidth: .infinity, minHeight: 24, alignment: .leading)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityValue(isOpen.wrappedValue ? "已展开" : "已折叠")
    }

    private func notice(_ text: String) -> some View {
        HStack(alignment: .top, spacing: 10) {
            PanelIcon(.alert).padding(.top, 2)
            PanelText(text)
        }
        .foregroundStyle(colors.laneInk)
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(10)
        .panelFrame(colors.answers)
    }

    // MARK: Every conversation

    private var everyConversation: some View {
        let found = library.conversations(in: category, matching: query)
        return VStack(spacing: 0) {
            HStack(spacing: 8) {
                PanelIcon(.search).foregroundStyle(colors.muted)
                field("搜标题或项目", text: $query)
                if !query.isEmpty {
                    Button { query = "" } label: { PanelIcon(.close).foregroundStyle(colors.muted) }
                        .buttonStyle(.plain)
                        .help("清空")
                }
            }
            .padding(.horizontal, 10)
            .frame(height: 34)
            .panelFrame(colors.card)
            .padding(.leading, 12).padding(.trailing, 14).padding(.vertical, 12)
            ScrollView {
                LazyVStack(alignment: .leading, spacing: 0) {
                    if category == .claude && store.claudeDesktopAccessRequired {
                        Button { store.requestClaudeDesktopAccess() } label: {
                            HStack {
                                PanelText("允许读取 Claude 桌面聊天")
                                Spacer()
                                PanelIcon(.open)
                            }
                            .padding(10)
                        }
                        .buttonStyle(PanelButtonStyle())
                        .padding(.bottom, 12)
                    }
                    if found.isEmpty { empty(query.isEmpty ? "还没有读到对话" : "没有找到") }
                    ForEach(ConversationGroup.split(found)) { group in
                        PanelText(group.title, bold: true)
                            .foregroundStyle(colors.muted)
                            .padding(.top, group.isFirst ? 0 : 14).padding(.bottom, 4)
                        ForEach(group.conversations) { conversation in
                            ConversationLine(conversation: conversation, timeFormat: group.timeFormat) {
                                open(conversation.destination)
                            }
                        }
                    }
                }
                .padding(.leading, 12).padding(.trailing, 14).padding(.bottom, 14)
            }
            .scrollIndicators(.never)
            .id("all:\(category.rawValue)")
        }
    }

    // MARK: Quick thoughts

    private func field(_ prompt: String, text: Binding<String>) -> some View {
        TextField("", text: text, prompt: Text(prompt).foregroundColor(colors.muted), axis: .vertical)
            .font(theme.font(bold: false, scale: 1))
            .foregroundColor(colors.ink)
            .tint(colors.ink)
            .textFieldStyle(.plain)
            .accessibilityLabel(prompt)
    }

    private var composer: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack(alignment: .bottom, spacing: 10) {
                field("随手记下一个想法…", text: $thoughtDraft)
                    .lineLimit(1...3)
                    .padding(.horizontal, 10).padding(.vertical, 7)
                    .frame(minHeight: 34)
                    .panelFrame(colors.card)
                Button(action: saveThought) { PanelIcon(.up).frame(width: 34, height: 34) }
                    .buttonStyle(PanelButtonStyle(fill: colors.running, ink: colors.laneInk))
                    .disabled(thoughtDraft.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
                    .help("保存想法")
            }
            if !feedback.isEmpty { PanelText(feedback).foregroundStyle(colors.ink) }
        }
        // Keep the input and button inside the folded corner and the curved lower rim.
        .padding(theme.style == .pencil || theme.id == "nai"
                 ? EdgeInsets(top: 11, leading: 20, bottom: 16, trailing: 22)
                 : EdgeInsets(top: 11, leading: 12, bottom: 11, trailing: 14))
    }

    private func saveThought() {
        do {
            try thoughtStore.save(thoughtDraft)
            thoughtDraft = ""
            feedback = "已保存在本机"
        } catch {
            feedback = error.localizedDescription
        }
    }

    // MARK: Actions

    private func follow(_ lane: Lane) {
        show(lane, Overview(store: store, inbox: inbox, resolutions: resolutions))
    }

    /// Opens on the source that has something to show.
    private func show(_ lane: Lane, _ overview: Overview) {
        self.lane = lane
        if overview.count(lane, in: category) == 0,
           let other = SourceCategory.allCases.first(where: { overview.count(lane, in: $0) > 0 }) {
            category = other
        }
    }

    private func open(_ task: AgentTask) {
        if open(task.destination) { inbox.markRead([task]) }
    }

    @discardableResult
    private func open(_ destination: URL?) -> Bool {
        destination.map(NSWorkspace.shared.open) ?? false
    }

    /// Ticking an answer marks it read; ticking anything else files the task under 已处理.
    private func tick(_ task: AgentTask) {
        if task.lane == .answers {
            inbox.markRead([task])
        } else {
            do {
                try resolutions.markResolved(TaskResolutionObservation(task))
            } catch {
                feedback = "保存已处理状态失败：\(error.localizedDescription)"
                return
            }
        }
        celebrate()
    }

    private func restore(_ id: String) {
        do { try resolutions.restore(id: id) } catch { feedback = "恢复任务失败：\(error.localizedDescription)" }
    }

    /// Confetti flies out from the box that was just ticked.
    private func celebrate() {
        guard !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion,
              let event = NSApp.currentEvent, event.type == .leftMouseUp else { return }
        let next = PanelBurst(origin: CGPoint(x: event.locationInWindow.x, y: Self.size.height - event.locationInWindow.y),
                              theme: theme, start: Date())
        burst = next
        DispatchQueue.main.asyncAfter(deadline: .now() + PanelBurst.duration) {
            if burst?.id == next.id { burst = nil }
        }
    }
}

// MARK: Rows

private struct ConversationCard: View {
    @Environment(\.panelTheme) private var theme
    let task: AgentTask
    let lane: Lane
    let onOpen: () -> Void
    let onTick: () -> Void

    var body: some View {
        HStack(alignment: .top, spacing: 8) {
            PanelCheckbox(isOn: false, label: lane == .answers ? "标为已读" : "标为已处理", action: onTick)
            Button(action: onOpen) {
                HStack(alignment: .top, spacing: 8) {
                    VStack(alignment: .leading, spacing: 6) {
                        PanelText(task.displayTitle, bold: true, limit: 2).padding(.top, 3)
                        if let reason = task.reason { PanelText(reason, limit: 3) }
                        HStack(spacing: 8) {
                            PanelText(task.projectName ?? SourceStyle.label(task.source, id: task.id), limit: 1)
                            if let progress = task.observedProgress { PanelText(progress) }
                            Spacer(minLength: 0)
                            PanelText(TimeText.compact(task.updatedAt)).fixedSize()
                        }
                        .foregroundStyle(theme.colors.muted)
                    }
                    .foregroundStyle(theme.colors.ink)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    if task.destination != nil {
                        PanelIcon(.open).foregroundStyle(theme.colors.muted).padding(.top, 6)
                    }
                }
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .disabled(task.destination == nil)
            .help([task.hasDistinctTopicLabel ? task.title : nil, SourceStyle.label(task.source, id: task.id),
                   TimeText.display(task.updatedAt)].compactMap { $0 }.joined(separator: "\n"))
        }
        .padding(10)
        .panelFrame(theme.colors.card, lifted: true)
    }
}

private struct ConversationLine: View {
    @Environment(\.panelTheme) private var theme
    let conversation: Conversation
    let timeFormat: String
    let onOpen: () -> Void

    var body: some View {
        Button(action: onOpen) {
            VStack(alignment: .leading, spacing: 4) {
                PanelText(conversation.title, limit: 1).foregroundStyle(theme.colors.ink)
                HStack(spacing: 8) {
                    PanelText(conversation.project ?? SourceStyle.label(conversation.source, id: conversation.id), limit: 1)
                    Spacer(minLength: 0)
                    if let time = conversation.updatedAt { PanelText(TimeText.format(time, timeFormat)).fixedSize() }
                }
                .foregroundStyle(theme.colors.muted)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(.vertical, 8)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .disabled(conversation.destination == nil)
        .help(conversation.title)
        .overlay(alignment: .bottom) { PanelRule(faint: true) }
    }
}

/// Conversations under a day, week or month heading.
private struct ConversationGroup: Identifiable {
    let title: String
    let isFirst: Bool
    var conversations: [Conversation]
    var id: String { title }
    /// The heading already names the day for the newest two groups.
    var timeFormat: String { ["今天", "昨天"].contains(title) ? "HH:mm" : "M-d" }

    static func split(_ conversations: [Conversation]) -> [ConversationGroup] {
        let calendar = Calendar.current, now = Date()
        let month = DateFormatter()
        month.dateFormat = "yyyy 年 M 月"
        var groups: [ConversationGroup] = []
        for conversation in conversations {
            let title: String
            if let date = TimeText.date(conversation.updatedAt) {
                if calendar.isDateInToday(date) {
                    title = "今天"
                } else if calendar.isDateInYesterday(date) {
                    title = "昨天"
                } else {
                    title = now.timeIntervalSince(date) < 7 * 86_400 ? "过去 7 天" : month.string(from: date)
                }
            } else {
                title = "网页"
            }
            if groups.last?.title == title {
                groups[groups.count - 1].conversations.append(conversation)
            } else {
                groups.append(ConversationGroup(title: title, isFirst: groups.isEmpty, conversations: [conversation]))
            }
        }
        return groups
    }
}
