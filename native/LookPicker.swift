import AppKit
import SwiftUI

/// Themes along the top, the chosen theme's pets below.
struct LookPicker: View {
    static let size = NSSize(width: 372, height: 412)

    @ObservedObject var look: PetLook
    let onQuit: () -> Void

    private var theme: PanelTheme { look.theme }

    var body: some View {
        PanelWindow(theme: theme) {
            VStack(spacing: 0) {
                titleBar
                themes
                pets
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
        }
        .frame(width: Self.size.width, height: Self.size.height)
    }

    private var titleBar: some View {
        HStack {
            PanelText(look.pet.name, bold: true, scale: 2, limit: 1)
                .foregroundStyle(theme.colors.ink)
                .padding(.horizontal, 10)
                .frame(maxHeight: .infinity)
                .background(theme.colors.desk)
            Spacer()
            Button(action: onQuit) { PanelIcon(.power).frame(width: 26, height: 26) }
                .buttonStyle(PanelButtonStyle())
                .help("退出 Agent Pet")
        }
        .padding(.leading, 12).padding(.trailing, 14)
        .frame(height: 46)
        .background(PanelTitleBar())
        .overlay(alignment: .bottom) { PanelRule() }
    }

    private var themes: some View {
        HStack(alignment: .bottom, spacing: 6) {
            ForEach(look.themes) { option in
                let selected = option.id == theme.id
                Button { look.choose(option) } label: {
                    PanelText(option.name, bold: true, limit: 1)
                        .foregroundStyle(theme.colors.ink)
                        .frame(maxWidth: .infinity)
                        .frame(height: selected ? 36 : 30)
                        .background(alignment: .top) { TabBackground(selected: selected) }
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .padding(.bottom, selected ? -2 : 0)
                .zIndex(selected ? 1 : 0)
                .accessibilityAddTraits(selected ? .isSelected : [])
            }
        }
        .padding(.horizontal, 14)
        .frame(height: 46, alignment: .bottom)
        .zIndex(1)
    }

    private var pets: some View {
        let columns = Array(repeating: GridItem(.flexible(), spacing: 10), count: 3)
        return LazyVGrid(columns: columns, spacing: 10) {
            ForEach(theme.pets) { pet in
                let selected = pet.id == look.pet.id
                Button { look.choose(pet) } label: {
                    PetFigure(pet: pet, scale: 0.857)
                        .frame(maxWidth: .infinity)
                        .frame(height: 84)
                }
                .buttonStyle(PanelButtonStyle(fill: selected ? theme.colors.running : theme.colors.card, sunken: selected))
                .help(pet.name)
                .accessibilityLabel(pet.name)
                .accessibilityAddTraits(selected ? .isSelected : [])
            }
        }
        .padding(14)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .top)
        .background(theme.colors.paper)
        .overlay(alignment: .top) { PanelRule() }
    }
}

/// Owns the menu bar icon and shows the picker below it or beside the pet.
@MainActor
final class LookMenu: NSObject {
    private let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
    private let look: PetLook
    private let panel: NSPanel
    private var clickMonitors: [Any] = []

    var isOpen: Bool { panel.isVisible }

    init(look: PetLook, panel: NSPanel, onQuit: @escaping () -> Void) {
        self.look = look
        self.panel = panel
        super.init()
        panel.contentView = NSHostingView(rootView: LookPicker(look: look, onQuit: onQuit))
        item.button?.image = Self.icon
        item.button?.toolTip = "Agent Pet"
        item.button?.setAccessibilityLabel("Agent Pet 皮肤和主题")
        item.button?.target = self
        item.button?.action = #selector(toggleBelowIcon)
    }

    @objc private func toggleBelowIcon() {
        if isOpen { close(); return }
        guard let button = item.button, let window = button.window else { return }
        let icon = window.convertToScreen(button.convert(button.bounds, to: nil))
        let size = LookPicker.size
        open(at: NSPoint(x: icon.midX - size.width / 2, y: icon.minY - size.height - 4), on: window.screen)
    }

    /// Opens on whichever side of the pet has room, standing on the same ground.
    func toggle(beside pet: NSRect) {
        if isOpen { close(); return }
        let screen = NSScreen.screens.first { $0.frame.contains(NSPoint(x: pet.midX, y: pet.midY)) }
        let width = LookPicker.size.width
        let fitsRight = pet.maxX + 8 + width <= (screen ?? NSScreen.main)?.visibleFrame.maxX ?? .infinity
        open(at: NSPoint(x: fitsRight ? pet.maxX + 8 : pet.minX - width - 8, y: pet.minY), on: screen)
    }

    private func open(at origin: NSPoint, on screen: NSScreen?) {
        look.reloadThemes()
        let size = LookPicker.size
        let visible = (screen ?? NSScreen.main)?.visibleFrame ?? NSRect(origin: origin, size: size)
        panel.setFrame(NSRect(x: min(max(origin.x, visible.minX + 8), visible.maxX - size.width - 8).rounded(),
                              y: min(max(origin.y, visible.minY + 8), visible.maxY - size.height).rounded(),
                              width: size.width, height: size.height), display: true)
        panel.orderFrontRegardless()
        clickMonitors = [
            NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] _ in
                Task { @MainActor in self?.close() }
            },
            NSEvent.addLocalMonitorForEvents(matching: [.leftMouseDown, .keyDown]) { [weak self] event in
                guard let self else { return event }
                if event.type == .keyDown {
                    guard event.keyCode == 53 else { return event }
                    self.close()
                    return nil
                }
                // A control-click on the pet opens or closes the picker by itself.
                if !event.modifierFlags.contains(.control), event.window !== self.panel,
                   event.window !== self.item.button?.window { self.close() }
                return event
            }
        ].compactMap { $0 }
    }

    func close() {
        panel.orderOut(nil)
        clickMonitors.forEach(NSEvent.removeMonitor)
        clickMonitors = []
    }

    /// A cat face that follows the menu bar's light or dark color.
    private static let icon: NSImage = {
        let rows = [
            "##..........##",
            "###........###",
            "####......####",
            "##############",
            "##############",
            "###..####..###",
            "###..####..###",
            "###..####..###",
            "##############",
            "######..######",
            ".############.",
            "..##########.."
        ]
        let size = NSSize(width: rows[0].count, height: rows.count)
        let image = NSImage(size: size, flipped: true) { _ in
            NSColor.black.setFill()
            for (y, row) in rows.enumerated() {
                for (x, cell) in row.enumerated() where cell == "#" {
                    NSRect(x: x, y: y, width: 1, height: 1).fill()
                }
            }
            return true
        }
        image.isTemplate = true
        return image
    }()
}
