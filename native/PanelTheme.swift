import SwiftUI

extension Color {
    init(hex: UInt32) {
        self.init(.sRGB, red: Double(hex >> 16 & 0xFF) / 255, green: Double(hex >> 8 & 0xFF) / 255,
                  blue: Double(hex & 0xFF) / 255)
    }
}

/// A drawing style for the panel together with the pets that belong to it.
struct PanelTheme: Identifiable {
    enum Style: String { case pixel, line }

    let id: String
    let name: String
    let style: Style
    let colors: Colors
    let pets: [Pet]

    struct Colors {
        var desk: Color
        var paper: Color
        var card: Color
        var ink: Color
        var muted: Color
        /// The lanes, used for the circles above the pet and everything that belongs to them.
        var running: Color
        var answers: Color
        var attention: Color
        var laneInk: Color
    }

    func color(_ lane: Lane) -> Color {
        switch lane {
        case .running: return colors.running
        case .answers: return colors.answers
        case .attention: return colors.attention
        }
    }

    static func builtIn(_ style: Style) -> Colors {
        switch style {
        case .pixel:
            return Colors(desk: Color(hex: 0xC8B3F7), paper: Color(hex: 0xF1EADA), card: Color(hex: 0xFFFCF4),
                          ink: Color(hex: 0x1C1B17), muted: Color(hex: 0x5F5848), running: Color(hex: 0xCDED72),
                          answers: Color(hex: 0xF8CE5E), attention: Color(hex: 0xFF7350), laneInk: Color(hex: 0x1C1B17))
        case .line:
            return Colors(desk: Color(hex: 0xFFF1DC), paper: Color(hex: 0xFFFDF8), card: Color(hex: 0xFFFFFF),
                          ink: Color(hex: 0x3D3634), muted: Color(hex: 0x877C75), running: Color(hex: 0xA9DFA6),
                          answers: Color(hex: 0xFFD978), attention: Color(hex: 0xFF9C93), laneInk: Color(hex: 0x3D3634))
        }
    }

    static let pixel = PanelTheme(
        id: "pixel", name: "像素", style: .pixel, colors: builtIn(.pixel),
        pets: ["cream", "shiba", "panda", "capybara", "frog", "octopus", "ghost", "unicorn", "mushroom"].compactMap { id in
            PetSkin.all.first { $0.id == id }.map { Pet(id: id, name: $0.name, art: .pixel($0)) }
        })

    static let line = PanelTheme(
        id: "line", name: "线条", style: .line, colors: builtIn(.line),
        pets: LinePet.all.map { Pet(id: $0.id, name: $0.name, art: .line($0)) })

    /// The drawn themes, then any picture themes the user has added.
    static func all() -> [PanelTheme] { [pixel, line] + PictureSkins.themes() }

    func font(bold: Bool, scale: CGFloat) -> Font {
        style == .pixel ? PixelFont.input : .custom(bold ? "STYuanti-SC-Bold" : "STYuanti-SC-Regular", size: 13.5 * scale)
    }
}

private struct PanelThemeKey: EnvironmentKey {
    static let defaultValue = PanelTheme.pixel
}

extension EnvironmentValues {
    var panelTheme: PanelTheme {
        get { self[PanelThemeKey.self] }
        set { self[PanelThemeKey.self] = newValue }
    }
}
