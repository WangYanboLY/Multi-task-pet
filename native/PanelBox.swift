import SwiftUI

/// One outline for the window clip, its border and the controls inside.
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
            case .window: return Self.catWindow(rect)
            case .card: hand = (17, 1.1, (3, 8))
            case .control: hand = (13, 0.7, (3, 8))
            case .blob: hand = (60, 4, (2, 5))
            }
            return Self.handDrawn(rect.insetBy(dx: -inset, dy: -inset), radius: hand.radius, sway: hand.sway,
                                  turns: hand.turns, inset: inset)
        case .pencil:
            return role == .window ? Self.notebook(rect) : Self.rounded(rect, radius: size(0, 13, 10))
        case .honey:
            if role == .window { return Self.storefront(rect, inset: inset) }
            return Self.rounded(rect, radius: size(0, 18, rect.height))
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

    // Use an explicit path so the stroke has no straight spurs on circular buttons.
    private static func rounded(_ rect: CGRect, radius: CGFloat) -> Path {
        Path(CGPath(roundedRect: rect, cornerWidth: radius, cornerHeight: radius, transform: nil))
    }

    /// The ears follow the same contour as the lid, including the inner stroke.
    private static func catWindow(_ r: CGRect) -> Path {
        let x = r.minX, y = r.minY, w = r.width, h = r.height
        guard w >= 180, h >= 100 else { return Path(roundedRect: r, cornerRadius: 12) }
        let c = w * 0.56
        func p(_ a: CGFloat, _ b: CGFloat) -> CGPoint { CGPoint(x: x + a, y: y + b) }
        return Path { path in
            path.move(to: p(31, 6))
            path.addQuadCurve(to: p(c - 57, 6), control: p(c * 0.43, 4))
            path.addCurve(to: p(c - 44, 0), control1: p(c - 53, 6), control2: p(c - 52, 0))
            path.addCurve(to: p(c - 29, 6), control1: p(c - 35, 0), control2: p(c - 33, 6))
            path.addLine(to: p(c + 29, 6))
            path.addCurve(to: p(c + 44, 0), control1: p(c + 33, 6), control2: p(c + 35, 0))
            path.addCurve(to: p(c + 57, 6), control1: p(c + 52, 0), control2: p(c + 53, 6))
            path.addQuadCurve(to: p(w - 31, 6), control: p(w * 0.82, 8))
            path.addQuadCurve(to: p(w, 37), control: p(w, 6))
            path.addQuadCurve(to: p(w, h - 36), control: p(w - 3, h * 0.49))
            path.addQuadCurve(to: p(w - 36, h), control: p(w, h))
            path.addQuadCurve(to: p(36, h), control: p(w * 0.48, h - 3))
            path.addQuadCurve(to: p(0, h - 36), control: p(0, h))
            path.addQuadCurve(to: p(0, 37), control: p(2, h * 0.54))
            path.addQuadCurve(to: p(31, 6), control: p(0, 6))
            path.closeSubpath()
        }
    }

    private static func notebook(_ r: CGRect) -> Path {
        let radius = min(13, min(r.width, r.height) / 3)
        let fold = min(14, min(r.width, r.height) / 3)
        return Path { path in
            path.move(to: CGPoint(x: r.minX + radius, y: r.minY))
            path.addLine(to: CGPoint(x: r.maxX - radius, y: r.minY))
            path.addQuadCurve(to: CGPoint(x: r.maxX, y: r.minY + radius), control: CGPoint(x: r.maxX, y: r.minY))
            path.addLine(to: CGPoint(x: r.maxX, y: r.maxY - fold))
            path.addLine(to: CGPoint(x: r.maxX - fold, y: r.maxY))
            path.addLine(to: CGPoint(x: r.minX + radius, y: r.maxY))
            path.addQuadCurve(to: CGPoint(x: r.minX, y: r.maxY - radius), control: CGPoint(x: r.minX, y: r.maxY))
            path.addLine(to: CGPoint(x: r.minX, y: r.minY + radius))
            path.addQuadCurve(to: CGPoint(x: r.minX + radius, y: r.minY), control: CGPoint(x: r.minX, y: r.minY))
            path.closeSubpath()
        }
    }

    private static func storefront(_ r: CGRect, inset: CGFloat) -> Path {
        let top = max(0, min(24 - inset, min(r.width, r.height) / 2))
        let bottom = max(0, min(32 - inset, min(r.width, r.height) / 2))
        return Path { path in
            path.move(to: CGPoint(x: r.minX + top, y: r.minY))
            for (x, y, radius, start) in [(r.maxX - top, r.minY + top, top, -90.0),
                                          (r.maxX - bottom, r.maxY - bottom, bottom, 0),
                                          (r.minX + bottom, r.maxY - bottom, bottom, 90),
                                          (r.minX + top, r.minY + top, top, 180)] {
                path.addArc(center: CGPoint(x: x, y: y), radius: radius, startAngle: .degrees(start),
                            endAngle: .degrees(start + 90), clockwise: false)
            }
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
        case .pixel: return (colors.ink, role == .window ? 2.4 : 1.6)
        case .ink: return (colors.ink, role == .window ? 2.2 : 1.35)
        case .pencil: return (Color(hex: 0x557F73).opacity(role == .window ? 1 : 0.56), role == .window ? 1.6 : 1.15)
        case .honey: return (role == .window ? colors.ink : Color(hex: 0xBC8248), role == .window ? 2 : 1.2)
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
        case .pixel: EmptyView()
        case .ink: Canvas { context, size in cat(&context, size) }
        case .pencil: Canvas { context, size in notebook(&context, size) }
        case .honey: Canvas { context, size in storefront(&context, size) }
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

    private func cat(_ draw: inout GraphicsContext, _ size: CGSize) {
        draw.translateBy(x: size.width * 0.56, y: 0)
        let ink = theme.colors.ink
        var strokes = Path()
        for side: CGFloat in [-1, 1] {
            func p(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: side * x, y: y) }
            draw.dot(p(43, 5.5), 5, 2.6, Color(hex: 0xF6A4A0))
            draw.dot(p(10, 19), 1.8, 2.4, ink)
            draw.dot(p(20, 23), 4, 2, Color(hex: 0xF39898))
            strokes.move(to: p(0, 22))
            strokes.addQuadCurve(to: p(5, 23), control: p(2.6, 26))
            strokes.move(to: p(27, 19))
            strokes.addLine(to: p(35, 17))
            strokes.move(to: p(27, 23))
            strokes.addLine(to: p(34, 25))
        }
        draw.dot(CGPoint(x: 0, y: 21), 1.6, 1.2, ink)
        draw.stroke(strokes, with: .color(ink), style: StrokeStyle(lineWidth: 1.65, lineCap: .round))
    }

    private func notebook(_ draw: inout GraphicsContext, _ size: CGSize) {
        let mint = Color(hex: 0x557F73)
        var binding = Path()
        binding.move(to: CGPoint(x: 4.5, y: 14))
        binding.addLine(to: CGPoint(x: 4.5, y: size.height - 14))
        draw.stroke(binding, with: .color(mint.opacity(0.42)), lineWidth: 0.9)
        let count = max(2, Int(size.height / 30))
        for i in 0..<count {
            let y = 20 + CGFloat(i) * (size.height - 40) / CGFloat(count - 1)
            draw.dot(CGPoint(x: 6, y: y), 2.8, 2.8, mint)
            let ring = Path(roundedRect: CGRect(x: -2.2, y: y - 1.55, width: 9.7, height: 3.1), cornerRadius: 1.55)
            draw.fill(ring, with: .color(Color(hex: 0xFFF3D7)))
            draw.stroke(ring, with: .color(Color(hex: 0x94785C)), lineWidth: 0.95)
        }
        var fold = Path()
        fold.addLines([CGPoint(x: size.width - 14, y: size.height - 1),
                       CGPoint(x: size.width - 14, y: size.height - 14),
                       CGPoint(x: size.width - 1, y: size.height - 14)])
        draw.fill(fold, with: .color(Color(hex: 0xB0D6C2)))
        draw.stroke(fold, with: .color(mint), style: StrokeStyle(lineWidth: 1.2, lineJoin: .round))

        draw.translateBy(x: size.width * 0.57, y: 0)
        var vine = Path()
        vine.move(to: CGPoint(x: -22, y: 35))
        vine.addQuadCurve(to: CGPoint(x: 10, y: 18), control: CGPoint(x: -1, y: 33))
        draw.stroke(vine, with: .color(mint), style: StrokeStyle(lineWidth: 1.6, lineCap: .round))
        draw.leaf(at: CGPoint(x: -15, y: 27), degrees: 51, color: Color(hex: 0x78AC87))
        draw.leaf(at: CGPoint(x: 2, y: 31), degrees: 8, color: Color(hex: 0x75AC79))
        draw.dot(CGPoint(x: -29, y: 22), 1.9, 1.9, .white)
        draw.dot(CGPoint(x: 28, y: 26), 2.4, 2.4, Color(hex: 0xE9B763))
        draw.translateBy(x: 10, y: 17)
        for _ in 0..<7 {
            draw.dot(CGPoint(x: 0, y: -6.8), 3.5, 5.1, Color(hex: 0xFFFEF6))
            draw.rotate(by: .degrees(360.0 / 7.0))
        }
        draw.dot(.zero, 4.1, 4.1, Color(hex: 0xF4B94F))
    }

    private func storefront(_ draw: inout GraphicsContext, _ size: CGSize) {
        let bounds = CGRect(origin: .zero, size: size)
        let box = PanelBox(.honey, .window)
        var frame = draw
        frame.clip(to: Path(CGRect(x: 0, y: 10, width: size.width, height: size.height)))
        frame.stroke(box.inset(by: 4.5).path(in: bounds), with: .color(Color(hex: 0xE7AC55)), lineWidth: 1)
        draw.clip(to: box.inset(by: 2).path(in: bounds))
        let count = max(1, Int((size.width / 25).rounded()))
        let step = size.width / CGFloat(count)
        for i in 0..<count {
            let x = CGFloat(i) * step
            var awning = Path()
            awning.addLines([CGPoint(x: x, y: 0), CGPoint(x: x, y: 4)])
            awning.addQuadCurve(to: CGPoint(x: x + step, y: 4), control: CGPoint(x: x + step / 2, y: 14))
            awning.addLine(to: CGPoint(x: x + step, y: 0))
            draw.fill(awning, with: .color(Color(hex: i.isMultiple(of: 2) ? 0xFFBD60 : 0xFFF8E8)))
        }
        draw.translateBy(x: size.width * 0.56, y: 0)
        let green = Color(hex: 0x54774E)
        var stems = Path()
        stems.move(to: CGPoint(x: -8, y: 27))
        stems.addQuadCurve(to: CGPoint(x: 2, y: 12), control: CGPoint(x: 0, y: 21))
        stems.addQuadCurve(to: CGPoint(x: 9, y: 28), control: CGPoint(x: 8, y: 18))
        draw.stroke(stems, with: .color(green), style: StrokeStyle(lineWidth: 1.65, lineCap: .round))
        draw.leaf(at: CGPoint(x: -5, y: 14), degrees: -17, color: green)
        for side: CGFloat in [-1, 1] {
            let x = side * 8, y = 30 + side
            draw.dot(CGPoint(x: x, y: y), 7.2, 7, Color(hex: 0xAA4938))
            draw.dot(CGPoint(x: x, y: y - 0.65), 6.4, 6.1, Color(hex: 0xF47761))
            draw.dot(CGPoint(x: x - 2.4, y: y - 3), 1.6, 1.25, Color(hex: 0xFFF9E5))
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

private extension GraphicsContext {
    mutating func dot(_ center: CGPoint, _ rx: CGFloat, _ ry: CGFloat, _ color: Color) {
        let rect = CGRect(x: center.x - rx, y: center.y - ry, width: rx * 2, height: ry * 2)
        fill(Path(ellipseIn: rect), with: .color(color))
    }

    func leaf(at position: CGPoint, degrees: Double, color: Color) {
        var copy = self
        copy.translateBy(x: position.x, y: position.y)
        copy.rotate(by: .degrees(degrees))
        var leaf = Path()
        leaf.move(to: CGPoint(x: -8, y: 0))
        leaf.addQuadCurve(to: CGPoint(x: 8, y: 0), control: CGPoint(x: 0, y: -7))
        leaf.addQuadCurve(to: CGPoint(x: -8, y: 0), control: CGPoint(x: 0, y: 7))
        copy.fill(leaf, with: .color(color))
    }
}
