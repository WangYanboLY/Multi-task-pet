import SwiftUI

extension Color {
    init(hex: UInt32) {
        self.init(.sRGB, red: Double(hex >> 16 & 0xFF) / 255, green: Double(hex >> 8 & 0xFF) / 255,
                  blue: Double(hex & 0xFF) / 255)
    }
}

/// One complete look for the panel and the menu bar window.
struct PixelTheme: Identifiable, Equatable {
    enum Bar { case stripes, checker, dots }

    let id: String
    let name: String
    let bar: Bar
    let scanlines: Bool
    let desk: Color
    let title: Color
    let titleInk: Color
    let ink: Color
    let paper: Color
    let card: Color
    let muted: Color
    let shadow: Color
    let working: Color
    let waiting: Color
    let failed: Color
    let done: Color
    let idle: Color
    /// Fills for the selected or primary control, and for anything that needs attention.
    let active: Color
    let attention: Color
    let activeInk: Color

    func status(_ status: String) -> Color {
        switch status {
        case "working": return working
        case "waiting": return waiting
        case "failed": return failed
        case "done": return done
        default: return idle
        }
    }

    static let soda = PixelTheme(
        id: "soda", name: "葡萄汽水", bar: .stripes, scanlines: false,
        desk: Color(hex: 0xC8B3F7), title: Color(hex: 0xC8B3F7), titleInk: Color(hex: 0x1C1B17),
        ink: Color(hex: 0x1C1B17), paper: Color(hex: 0xF1EADA), card: Color(hex: 0xFFFCF4),
        muted: Color(hex: 0x5F5848), shadow: Color(hex: 0x1C1B17),
        working: Color(hex: 0xCDED72), waiting: Color(hex: 0xF8CE5E), failed: Color(hex: 0xF8522C),
        done: Color(hex: 0x5B78F0), idle: Color(hex: 0xF1EADA),
        active: Color(hex: 0xCDED72), attention: Color(hex: 0xF8CE5E), activeInk: Color(hex: 0x1C1B17))

    static let handheld = PixelTheme(
        id: "handheld", name: "掌机", bar: .checker, scanlines: false,
        desk: Color(hex: 0x8BAC0F), title: Color(hex: 0x306230), titleInk: Color(hex: 0xC6DB5A),
        ink: Color(hex: 0x0F380F), paper: Color(hex: 0x9BBC0F), card: Color(hex: 0xB4CF3C),
        muted: Color(hex: 0x306230), shadow: Color(hex: 0x0F380F),
        working: Color(hex: 0xD9EC7E), waiting: Color(hex: 0x8BAC0F), failed: Color(hex: 0x0F380F),
        done: Color(hex: 0x306230), idle: Color(hex: 0xB4CF3C),
        active: Color(hex: 0xD9EC7E), attention: Color(hex: 0xD9EC7E), activeInk: Color(hex: 0x0F380F))

    static let classic = PixelTheme(
        id: "classic", name: "老 Mac", bar: .stripes, scanlines: false,
        desk: Color(hex: 0xFFFFFF), title: Color(hex: 0xFFFFFF), titleInk: Color(hex: 0x000000),
        ink: Color(hex: 0x000000), paper: Color(hex: 0xFFFFFF), card: Color(hex: 0xFFFFFF),
        muted: Color(hex: 0x5A5A5A), shadow: Color(hex: 0x000000),
        working: Color(hex: 0x000000), waiting: Color(hex: 0xB4B4B4), failed: Color(hex: 0x6A6A6A),
        done: Color(hex: 0xC4C4C4), idle: Color(hex: 0xFFFFFF),
        active: Color(hex: 0x000000), attention: Color(hex: 0x000000), activeInk: Color(hex: 0xFFFFFF))

    static let arcade = PixelTheme(
        id: "arcade", name: "街机", bar: .dots, scanlines: true,
        desk: Color(hex: 0x14112B), title: Color(hex: 0x14112B), titleInk: Color(hex: 0xFFE14D),
        ink: Color(hex: 0x3DE8FF), paper: Color(hex: 0x0B0918), card: Color(hex: 0x1A1638),
        muted: Color(hex: 0x9C95D6), shadow: Color(hex: 0xFF2E88),
        working: Color(hex: 0x4DFF9A), waiting: Color(hex: 0xFFE14D), failed: Color(hex: 0xFF2E88),
        done: Color(hex: 0x3DE8FF), idle: Color(hex: 0x3A3370),
        active: Color(hex: 0x4DFF9A), attention: Color(hex: 0xFFE14D), activeInk: Color(hex: 0x0B0918))

    static let all = [soda, handheld, classic, arcade]
}

private struct PixelThemeKey: EnvironmentKey {
    static let defaultValue = PixelTheme.soda
}

extension EnvironmentValues {
    var pixelTheme: PixelTheme {
        get { self[PixelThemeKey.self] }
        set { self[PixelThemeKey.self] = newValue }
    }
}

/// A rectangle whose corners are cut into stair steps.
struct PixelBox: Shape {
    var steps = 1

    func path(in rect: CGRect) -> Path {
        var path = Path()
        for index in 0...steps {
            path.addRect(rect.insetBy(dx: CGFloat(index) * 2, dy: CGFloat(steps - index) * 2))
        }
        return path
    }
}

extension View {
    /// Fill, a 2 pt outline and an optional hard shadow.
    func pixelFrame(_ fill: Color, line: Color, shadow: Color? = nil, depth: CGFloat = 3) -> some View {
        background {
            ZStack {
                if let shadow { PixelBox().fill(shadow).offset(x: depth, y: depth) }
                PixelBox().fill(line)
                PixelBox().fill(fill).padding(2)
            }
        }
    }
}

/// Lifts off its shadow and sinks into it while pressed.
struct PixelButtonStyle: ButtonStyle {
    @Environment(\.pixelTheme) private var theme
    @Environment(\.isEnabled) private var isEnabled
    var fill: Color?
    var ink: Color?
    var sunken = false

    func makeBody(configuration: Configuration) -> some View {
        let down = configuration.isPressed || sunken
        return configuration.label
            .foregroundStyle(ink ?? theme.ink)
            .opacity(isEnabled ? 1 : 0.35)
            .pixelFrame(fill ?? theme.card, line: theme.ink, shadow: down ? nil : theme.shadow, depth: 2)
            .offset(x: down ? 2 : 0, y: down ? 2 : 0)
            .contentShape(Rectangle())
    }
}

struct PixelCheckbox: View {
    @Environment(\.pixelTheme) private var theme
    let title: String
    let isOn: Bool
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            HStack(spacing: 6) {
                PixelIcon.check
                    .foregroundStyle(isOn ? theme.activeInk : .clear)
                    .frame(width: 18, height: 18)
                    .pixelFrame(isOn ? theme.active : theme.card, line: theme.ink)
                if !title.isEmpty { PixelText(title).foregroundStyle(theme.ink) }
            }
            .padding(.vertical, 3)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(title.isEmpty ? "已处理" : title)
        .accessibilityAddTraits(.isButton)
        .accessibilityValue(isOn ? "已勾选" : "未勾选")
    }
}

struct PixelIcon: Shape {
    let rows: [String]
    var unit: CGFloat = 2

    func sizeThatFits(_ proposal: ProposedViewSize) -> CGSize {
        CGSize(width: CGFloat(rows[0].count) * unit, height: CGFloat(rows.count) * unit)
    }

    func path(in rect: CGRect) -> Path {
        var path = Path()
        for (y, row) in rows.enumerated() {
            for (x, cell) in row.enumerated() where cell == "#" {
                path.addRect(CGRect(x: rect.minX + CGFloat(x) * unit, y: rect.minY + CGFloat(y) * unit,
                                    width: unit, height: unit))
            }
        }
        return path
    }

    static let refresh = PixelIcon(rows: ["..####.#", ".#....##", "#....###", "#.......", "#......#", "#......#", ".#....#.", "..####.."])
    static let close = PixelIcon(rows: ["#.....#", "##...##", ".##.##.", "..###..", ".##.##.", "##...##", "#.....#"])
    static let power = PixelIcon(rows: ["...##...", ".#.##.#.", "#..##..#", "#..##..#", "#......#", "#......#", ".#....#.", "..####.."])
    static let right = PixelIcon(rows: ["#...", "##..", "###.", "####", "###.", "##..", "#..."])
    static let down = PixelIcon(rows: ["#######", ".#####.", "..###..", "...#..."])
    static let up = PixelIcon(rows: ["...#...", "..###..", ".#####.", "#######", "..###..", "..###..", "..###.."])
    static let open = PixelIcon(rows: [".#####", "....##", "...#.#", "..#..#", ".#....", "#....."])
    static let check = PixelIcon(rows: ["......#", ".....##", "#...##.", "##.##..", ".###...", "..#...."])
    static let alert = PixelIcon(rows: ["##", "##", "##", "##", "..", "##"])
}

/// The outer frame shared by the panel and the menu bar window.
struct PixelWindow<Content: View>: View {
    static var shadow: CGFloat { 6 }
    let theme: PixelTheme
    @ViewBuilder let content: Content

    var body: some View {
        content
            .background(theme.desk)
            .overlay { if theme.scanlines { Scanlines() } }
            .clipShape(PixelBox(steps: 2))
            .padding(4)
            .background {
                PixelBox(steps: 4).fill(theme.shadow).offset(x: Self.shadow, y: Self.shadow)
                PixelBox(steps: 4).fill(theme.ink)
            }
            .padding([.trailing, .bottom], Self.shadow)
            .environment(\.pixelTheme, theme)
    }
}

private struct Scanlines: View {
    var body: some View {
        Canvas { context, size in
            var lines = Path()
            for y in stride(from: 0, to: size.height, by: 4) {
                lines.addRect(CGRect(x: 0, y: y, width: size.width, height: 1))
            }
            context.fill(lines, with: .color(.black.opacity(0.16)))
        }
        .allowsHitTesting(false)
    }
}

/// The texture behind a window title.
struct PixelTitleBar: View {
    @Environment(\.pixelTheme) private var theme

    var body: some View {
        Canvas { context, size in
            var marks = Path()
            switch theme.bar {
            case .stripes:
                for y in stride(from: 10, to: size.height - 10, by: 4) {
                    marks.addRect(CGRect(x: 0, y: y, width: size.width, height: 2))
                }
            case .checker:
                for row in 0..<Int(size.height / 4) {
                    for column in 0..<Int(size.width / 4) where (row + column).isMultiple(of: 2) {
                        marks.addRect(CGRect(x: CGFloat(column) * 4, y: CGFloat(row) * 4, width: 4, height: 4))
                    }
                }
            case .dots:
                for row in 0..<Int(size.height / 8) {
                    for column in 0..<Int(size.width / 8) {
                        marks.addRect(CGRect(x: CGFloat(column) * 8 + 2, y: CGFloat(row) * 8 + 4, width: 2, height: 2))
                    }
                }
            }
            let color = theme.bar == .stripes ? theme.titleInk : theme.ink.opacity(theme.bar == .checker ? 1 : 0.55)
            context.fill(marks, with: .color(color))
        }
        .background(theme.title)
    }
}

/// A short burst of square confetti.
struct PixelBurst: View {
    static let duration = 0.75
    let id = UUID()
    let origin: CGPoint
    let colors: [Color]
    let start: Date

    var body: some View {
        TimelineView(.periodic(from: start, by: 0.05)) { timeline in
            frame(at: timeline.date.timeIntervalSince(start))
        }
        .allowsHitTesting(false)
    }

    func frame(at time: TimeInterval) -> some View {
        Canvas { context, _ in
            guard time < Self.duration else { return }
            for index in 0..<22 {
                let angle = Double(index) / 22 * 2 * .pi + Double(index % 3) * 0.2
                let speed = 150 + Double(index * 37 % 90)
                let x = origin.x + cos(angle) * speed * time
                let y = origin.y + sin(angle) * speed * time + 420 * time * time
                let size: CGFloat = index.isMultiple(of: 3) ? 6 : 4
                let spot = CGRect(x: (x / 2).rounded() * 2, y: (y / 2).rounded() * 2, width: size, height: size)
                context.fill(Path(spot.insetBy(dx: -1, dy: -1)), with: .color(PetSkin.ink))
                context.fill(Path(spot), with: .color(colors[index % colors.count]))
            }
        }
    }
}
