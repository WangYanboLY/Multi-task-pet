import SwiftUI

/// The outline of a box, drawn the way each theme draws: an unsteady hand, a page
/// torn from a notebook, a cloud collar or cut corners.
struct PanelBox: InsettableShape {
    enum Role { case window, card, control, blob }

    let style: PanelTheme.Style
    let role: Role
    private var inset: CGFloat = 0

    init(_ style: PanelTheme.Style, _ role: Role = .card) {
        self.style = style
        self.role = role
    }

    func inset(by amount: CGFloat) -> Self {
        var box = self
        box.inset += amount
        return box
    }

    func path(in rect: CGRect) -> Path {
        let rect = rect.insetBy(dx: inset, dy: inset)
        guard rect.width > 0, rect.height > 0 else { return Path() }
        func size(_ window: CGFloat, _ card: CGFloat, _ control: CGFloat) -> CGFloat {
            min(max([.window: window, .card: card, .control: control][role, default: card] - inset, 2), min(rect.width, rect.height) / 2)
        }
        switch style {
        case .pixel:
            return PixelBox(steps: role == .window ? 4 : 1).path(in: rect)
        case .ink:
            let hand: (radius: CGFloat, sway: CGFloat, turns: (Double, Double))
            switch role {
            case .window: hand = (30, 1.8, (3, 8))
            case .card: hand = (17, 1.1, (3, 8))
            case .control: hand = (13, 0.7, (3, 8))
            case .blob: hand = (60, 4, (2, 5))
            }
            return Self.handDrawn(rect.insetBy(dx: -inset, dy: -inset), radius: hand.radius, sway: hand.sway,
                                  turns: hand.turns, inset: inset)
        case .pencil:
            return role == .window ? Self.tornPage(rect) : Path(roundedRect: rect, cornerRadius: size(0, 9, 8), style: .continuous)
        case .jade:
            switch role {
            case .window: return Self.corners(rect, top: .cloud(size(13, 0, 0)), bottom: .tucked(size(12, 0, 0)))
            case .card: return Self.corners(rect, top: .tucked(size(0, 7, 0)), bottom: .tucked(size(0, 7, 0)))
            case .control, .blob: return Capsule(style: .circular).path(in: rect)
            }
        case .tech:
            return Self.cut(rect, long: size(22, 11, 8), short: size(7, 3, 2))
        }
    }

    // MARK: One hand each

    /// A rounded box whose edge drifts a little in and out. An inset one follows the same line.
    private static func handDrawn(_ rect: CGRect, radius: CGFloat, sway: CGFloat, turns: (Double, Double), inset: CGFloat) -> Path {
        let box = rect.insetBy(dx: sway, dy: sway)
        let radius = min(radius, min(box.width, box.height) / 2)
        let centers = [CGPoint(x: box.maxX - radius, y: box.minY + radius), CGPoint(x: box.maxX - radius, y: box.maxY - radius),
                       CGPoint(x: box.minX + radius, y: box.maxY - radius), CGPoint(x: box.minX + radius, y: box.minY + radius)]
        var spots: [(point: CGPoint, out: CGVector)] = []
        func onCorner(_ corner: Int, _ part: Double) -> (point: CGPoint, out: CGVector) {
            let angle = (Double(corner) - 1 + part) * .pi / 2, center = centers[corner % 4]
            let out = CGVector(dx: cos(angle), dy: sin(angle))
            return (CGPoint(x: center.x + out.dx * radius, y: center.y + out.dy * radius), out)
        }
        for corner in 0..<4 {
            let bends = max(3, Int(radius / 5))
            for bend in 0...bends { spots.append(onCorner(corner, Double(bend) / Double(bends))) }
            let from = spots.last!, to = onCorner(corner + 1, 0).point
            let steps = Int(hypot(to.x - from.point.x, to.y - from.point.y) / 24)
            for step in 1..<max(steps, 1) {
                let part = CGFloat(step) / CGFloat(steps)
                spots.append((CGPoint(x: from.point.x + (to.x - from.point.x) * part,
                                      y: from.point.y + (to.y - from.point.y) * part), from.out))
            }
        }
        let start = Double(rect.width * 0.37 + rect.height * 0.11)
        let points = spots.enumerated().map { index, spot -> CGPoint in
            let turn = Double(index) / Double(spots.count) * 2 * .pi
            let drift = CGFloat(sin(turn * turns.0 + start) * 0.6 + sin(turn * turns.1 + start * 1.7) * 0.4) * sway - inset
            return CGPoint(x: spot.point.x + spot.out.dx * drift, y: spot.point.y + spot.out.dy * drift)
        }
        return Path { path in
            func between(_ a: CGPoint, _ b: CGPoint) -> CGPoint { CGPoint(x: (a.x + b.x) / 2, y: (a.y + b.y) / 2) }
            path.move(to: between(points[points.count - 1], points[0]))
            for (index, point) in points.enumerated() {
                path.addQuadCurve(to: between(point, points[(index + 1) % points.count]), control: point)
            }
            path.closeSubpath()
        }
    }

    /// Half holes along the top where the wire was, an uneven tear along the bottom.
    private static func tornPage(_ rect: CGRect) -> Path {
        let hole: CGFloat = 3.6, gap: CGFloat = 19, corner: CGFloat = 9
        return Path { path in
            path.move(to: CGPoint(x: rect.minX, y: rect.minY + corner))
            path.addQuadCurve(to: CGPoint(x: rect.minX + corner, y: rect.minY), control: CGPoint(x: rect.minX, y: rect.minY))
            let count = Int((rect.width - 2 * corner - gap) / gap)
            let first = rect.midX - CGFloat(count - 1) * gap / 2
            for index in 0..<count {
                path.addArc(center: CGPoint(x: first + CGFloat(index) * gap, y: rect.minY + 1), radius: hole,
                            startAngle: .degrees(195), endAngle: .degrees(-15), clockwise: true)
            }
            path.addLine(to: CGPoint(x: rect.maxX - corner, y: rect.minY))
            path.addQuadCurve(to: CGPoint(x: rect.maxX, y: rect.minY + corner), control: CGPoint(x: rect.maxX, y: rect.minY))
            var x = rect.maxX, step = 0
            path.addLine(to: CGPoint(x: x, y: rect.maxY - 4))
            while x > rect.minX + 12 {
                let wide = 7 + CGFloat(step * 7 % 6), deep = CGFloat(step * 5 % 7) * 0.55
                path.addQuadCurve(to: CGPoint(x: x - wide, y: rect.maxY - deep),
                                  control: CGPoint(x: x - wide / 2, y: rect.maxY - deep - (step.isMultiple(of: 2) ? 1.4 : -0.4)))
                x -= wide
                step += 1
            }
            path.addLine(to: CGPoint(x: rect.minX, y: rect.maxY - 3))
            path.closeSubpath()
        }
    }

    private enum Corner {
        /// Two scallops, like the shoulder of a cloud collar.
        case cloud(CGFloat)
        /// A small bite, like an old plaque.
        case tucked(CGFloat)
    }

    private static func corners(_ rect: CGRect, top: Corner, bottom: Corner) -> Path {
        Path { path in
            // Each corner is drawn as if it were the top left one, then turned into place.
            for (index, corner) in [top, top, bottom, bottom].enumerated() {
                let origin = [CGPoint(x: rect.minX, y: rect.minY), CGPoint(x: rect.maxX, y: rect.minY),
                              CGPoint(x: rect.maxX, y: rect.maxY), CGPoint(x: rect.minX, y: rect.maxY)][index]
                let turn = CGAffineTransform(translationX: origin.x, y: origin.y).rotated(by: CGFloat(index) * .pi / 2)
                func spot(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: x, y: y).applying(turn) }
                func start(_ point: CGPoint) { if index == 0 { path.move(to: point) } else { path.addLine(to: point) } }
                let quarter = CGFloat(index) * 90
                switch corner {
                case .cloud(let r):
                    start(spot(0, 2 * r))
                    path.addArc(center: spot(r, 2 * r), radius: r, startAngle: .degrees(180 + quarter), endAngle: .degrees(270 + quarter), clockwise: false)
                    path.addArc(center: spot(2 * r, r), radius: r, startAngle: .degrees(180 + quarter), endAngle: .degrees(270 + quarter), clockwise: false)
                case .tucked(let r):
                    start(spot(0, r))
                    path.addArc(center: spot(0, 0), radius: r, startAngle: .degrees(90 + quarter), endAngle: .degrees(quarter), clockwise: true)
                }
            }
            path.closeSubpath()
        }
    }

    private static func cut(_ rect: CGRect, long: CGFloat, short: CGFloat) -> Path {
        Path { path in
            path.addLines([
                CGPoint(x: rect.minX + long, y: rect.minY), CGPoint(x: rect.maxX - short, y: rect.minY),
                CGPoint(x: rect.maxX, y: rect.minY + short), CGPoint(x: rect.maxX, y: rect.maxY - long),
                CGPoint(x: rect.maxX - long, y: rect.maxY), CGPoint(x: rect.minX + short, y: rect.maxY),
                CGPoint(x: rect.minX, y: rect.maxY - short), CGPoint(x: rect.minX, y: rect.minY + long)
            ])
            path.closeSubpath()
        }
    }
}

extension PanelTheme {
    func outline(_ role: PanelBox.Role) -> (color: Color, width: CGFloat) {
        switch style {
        case .pixel, .ink: return (colors.ink, role == .window ? 2.4 : 1.6)
        case .pencil: return (colors.ink.opacity(role == .window ? 0.7 : 0.4), role == .window ? 1.5 : 1.2)
        case .jade: return (role == .window ? colors.ink.opacity(0.7) : Color(hex: 0x8DB394), role == .window ? 1.5 : 1.1)
        case .tech: return (colors.ink.opacity(role == .window ? 1 : 0.32), role == .window ? 1.6 : 1.1)
        }
    }
}

/// The small things that make a window belong to its theme.
struct PanelTrim: View {
    let theme: PanelTheme

    var body: some View {
        switch theme.style {
        case .pixel, .ink:
            EmptyView()
        case .pencil:
            Canvas { context, size in
                // A strip of paper tape over the wire holes.
                var tape = context
                tape.translateBy(x: size.width * 0.58, y: 11)
                tape.rotate(by: .degrees(-3))
                let strip = CGRect(x: -31, y: -8, width: 62, height: 16)
                tape.fill(Path(strip), with: .color(theme.colors.answers.opacity(0.75)))
                for x in stride(from: strip.minX + 6, to: strip.maxX, by: 12) {
                    tape.fill(Path(CGRect(x: x, y: strip.minY, width: 5, height: strip.height)), with: .color(.white.opacity(0.45)))
                }
            }
        case .jade:
            ZStack(alignment: .top) {
                PanelBox(.jade, .window).inset(by: 4.5).stroke(Color(hex: 0xD9BE7A), lineWidth: 0.9)
                JadeClasp(theme: theme).padding(.top, 3)
            }
        case .tech:
            Canvas { context, size in
                let glow = Gradient(colors: [theme.colors.running, Color(hex: 0x8FB8FF), theme.colors.attention.opacity(0.9)])
                var top = Path(), bottom = Path()
                top.addLines([CGPoint(x: 4, y: 58), CGPoint(x: 4, y: 24), CGPoint(x: 24, y: 4), CGPoint(x: size.width * 0.42, y: 4)])
                bottom.addLines([CGPoint(x: size.width - 4, y: size.height - 64), CGPoint(x: size.width - 4, y: size.height - 24),
                                 CGPoint(x: size.width - 24, y: size.height - 4), CGPoint(x: size.width * 0.72, y: size.height - 4)])
                let stroke = StrokeStyle(lineWidth: 2.4, lineCap: .round, lineJoin: .round)
                context.stroke(top, with: .linearGradient(glow, startPoint: CGPoint(x: 4, y: 58), endPoint: CGPoint(x: size.width * 0.42, y: 4)), style: stroke)
                context.stroke(bottom, with: .linearGradient(glow, startPoint: CGPoint(x: size.width, y: size.height - 64),
                                                             endPoint: CGPoint(x: size.width * 0.72, y: size.height)), style: stroke)
            }
        }
    }
}

/// A jade ring on a gold cord, closing the collar.
private struct JadeClasp: View {
    let theme: PanelTheme

    var body: some View {
        Canvas { context, size in
            let gold = GraphicsContext.Shading.color(Color(hex: 0xD9BE7A)), middle = CGPoint(x: size.width / 2, y: 13)
            for side in [-1.0, 1.0] {
                var cord = Path()
                cord.move(to: CGPoint(x: middle.x + side * 10, y: middle.y))
                // Short enough to stay clear of the window's title.
                cord.addCurve(to: CGPoint(x: middle.x + side * 24, y: 2), control1: CGPoint(x: middle.x + side * 17, y: middle.y + 1),
                              control2: CGPoint(x: middle.x + side * 16, y: 2))
                context.stroke(cord, with: gold, style: StrokeStyle(lineWidth: 1.6, lineCap: .round))
                context.fill(Path(ellipseIn: CGRect(x: middle.x + side * 12 - 2.2, y: middle.y - 2.4, width: 4.4, height: 4.4)), with: gold)
            }
            var ring = Path(ellipseIn: CGRect(x: middle.x - 10, y: middle.y - 10, width: 20, height: 20))
            ring.addEllipse(in: CGRect(x: middle.x - 3.6, y: middle.y - 3.6, width: 7.2, height: 7.2))
            context.fill(ring, with: .linearGradient(Gradient(colors: [Color(hex: 0xD2EDD3), Color(hex: 0x86BE94)]),
                                                     startPoint: CGPoint(x: 0, y: 3), endPoint: CGPoint(x: 0, y: 23)), style: FillStyle(eoFill: true))
            context.stroke(ring, with: .color(Color(hex: 0x5E9270)), lineWidth: 1)
        }
        .frame(width: 80, height: 26)
    }
}
