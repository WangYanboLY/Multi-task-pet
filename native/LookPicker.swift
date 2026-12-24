import AppKit
import SwiftUI

/// The window under the menu bar icon: every pet at a glance, then the panel themes.
struct LookPicker: View {
    @ObservedObject var look: PetLook
    let onQuit: () -> Void

    private static let columns = 6
    private static let cell = CGSize(width: 62, height: 50)
    static let size: NSSize = {
        let rows = (PetSkin.all.count + columns - 1) / columns
        let width = CGFloat(columns) * cell.width + CGFloat(columns - 1) * 6 + 2 * 14 + 8
        let height = 46 + 14 + CGFloat(rows) * cell.height + CGFloat(rows - 1) * 6 + 14 + 76 + 8
        return NSSize(width: width + PixelWindow<EmptyView>.shadow, height: height + PixelWindow<EmptyView>.shadow)
    }()

    private var theme: PixelTheme { look.theme }

    var body: some View {
        PixelWindow(theme: theme) {
            VStack(spacing: 0) {
                titleBar
                skins.padding(14)
                Spacer(minLength: 0)
                themes
            }
        }
        .frame(width: Self.size.width, height: Self.size.height)
    }

    private var titleBar: some View {
        HStack {
            PixelText(look.skin.name, bold: true, scale: 2)
                .foregroundStyle(theme.titleInk)
                .padding(.horizontal, 10)
                .frame(maxHeight: .infinity)
                .background(theme.title)
            Spacer()
            Button(action: onQuit) { PixelIcon.power.frame(width: 26, height: 26) }
                .buttonStyle(PixelButtonStyle())
                .help("退出 Agent Pet")
        }
        .padding(.leading, 12).padding(.trailing, 14)
        .frame(height: 46)
        .background(PixelTitleBar())
        .overlay(alignment: .bottom) { Rectangle().fill(theme.ink).frame(height: 2) }
    }

    private var skins: some View {
        let grid = Array(repeating: GridItem(.fixed(Self.cell.width), spacing: 6), count: Self.columns)
        return LazyVGrid(columns: grid, spacing: 6) {
            ForEach(PetSkin.all) { skin in
                let selected = skin.id == look.skin.id
                Button { look.skin = skin } label: {
                    PixelPet(skin: skin, pixel: 1.5)
                        .frame(width: Self.cell.width, height: Self.cell.height)
                }
                .buttonStyle(PixelButtonStyle(fill: selected ? theme.active : theme.card, sunken: selected))
                .help(skin.name)
                .accessibilityLabel(skin.name)
                .accessibilityAddTraits(selected ? .isSelected : [])
            }
        }
    }

    private var themes: some View {
        HStack(spacing: 0) {
            ForEach(PixelTheme.all) { option in
                if option != PixelTheme.all.first { Spacer(minLength: 4) }
                let selected = option == theme
                Button { look.theme = option } label: {
                    HStack(spacing: 8) {
                        Swatch(theme: option)
                        PixelText(option.name, bold: true, limit: 1)
                    }
                    .fixedSize()
                    .padding(.horizontal, 8)
                    .frame(height: 44)
                }
                .buttonStyle(PixelButtonStyle(fill: selected ? theme.active : theme.card,
                                              ink: selected ? theme.activeInk : nil, sunken: selected))
                .accessibilityAddTraits(selected ? .isSelected : [])
            }
        }
        .padding(.leading, 14).padding(.trailing, 16).padding(.vertical, 15)
        .frame(height: 76)
        .background(theme.paper)
        .overlay(alignment: .top) { Rectangle().fill(theme.ink).frame(height: 2) }
    }
}

/// A tiny window drawn in the theme's own colors.
private struct Swatch: View {
    let theme: PixelTheme

    var body: some View {
        VStack(spacing: 0) {
            theme.title.frame(height: 6)
            theme.ink.frame(height: 2)
            HStack(spacing: 2) {
                theme.working
                theme.waiting
                theme.failed
            }
            .frame(height: 4)
            .padding(2)
            .background(theme.paper)
        }
        .frame(width: 20)
        .padding(2)
        .background(PixelBox().fill(theme.ink))
    }
}

/// Owns the menu bar icon and shows the picker below it.
@MainActor
final class LookMenu: NSObject {
    private let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
    private let panel: NSPanel
    private var clickMonitor: Any?

    init(look: PetLook, panel: NSPanel, onQuit: @escaping () -> Void) {
        self.panel = panel
        super.init()
        panel.contentView = NSHostingView(rootView: LookPicker(look: look, onQuit: onQuit))
        item.button?.image = Self.icon
        item.button?.toolTip = "Agent Pet"
        item.button?.setAccessibilityLabel("Agent Pet 皮肤和界面风格")
        item.button?.target = self
        item.button?.action = #selector(toggle)
    }

    @objc private func toggle() {
        if panel.isVisible { close() } else { open() }
    }

    private func open() {
        guard let button = item.button, let window = button.window else { return }
        let anchor = window.convertToScreen(button.convert(button.bounds, to: nil))
        let visible = window.screen?.visibleFrame ?? anchor
        let size = LookPicker.size
        let x = min(max(anchor.midX - size.width / 2, visible.minX + 8), visible.maxX - size.width - 8)
        panel.setFrame(NSRect(x: x.rounded(), y: (anchor.minY - size.height - 4).rounded(),
                              width: size.width, height: size.height), display: true)
        panel.orderFrontRegardless()
        clickMonitor = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] _ in
            Task { @MainActor in self?.close() }
        }
    }

    private func close() {
        panel.orderOut(nil)
        if let clickMonitor { NSEvent.removeMonitor(clickMonitor) }
        clickMonitor = nil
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
