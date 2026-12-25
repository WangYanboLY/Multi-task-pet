import SwiftUI

// The dashboard has no title. Only the wider chooser needs space for the pet's name.
private func trimCenter(_ width: CGFloat) -> CGFloat {
    width * (width <= 430 ? 0.5 : 0.56)
}

/// One outline for the window clip, its border and the controls inside.
struct PanelBox: InsettableShape {
    enum Role { case window, card, control, blob }

    let style: PanelTheme.Style
    let role: Role
    private let themeID: String?
    private let motif: String?
    private var inset: CGFloat = 0

    init(_ style: PanelTheme.Style, _ role: Role = .card, themeID: String? = nil, motif: String? = nil) {
        self.themeID = themeID
        self.motif = motif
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
            case .window: return Self.lineWindow(rect, motif: motif ?? "cat")
            case .card: hand = (17, 1.1, (3, 8))
            case .control: hand = (13, 0.7, (3, 8))
            case .blob: hand = (60, 4, (2, 5))
            }
            return Self.handDrawn(rect.insetBy(dx: -inset, dy: -inset), radius: hand.radius, sway: hand.sway,
                                  turns: hand.turns, inset: inset)
        case .pencil:
            return role == .window ? Self.sketchbook(rect, inset: inset) : Self.rounded(rect, radius: size(0, 13, 10))
        case .honey:
            if role == .window {
                if themeID == "nai" { return Self.dome(rect) }
                return Self.roundedWindow(rect, inset: inset, handheld: themeID == "otto")
            }
            if themeID == "otto" { return Self.rounded(rect, radius: size(0, 12, 8)) }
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
    private static func lineWindow(_ r: CGRect, motif: String) -> Path {
        let x = r.minX, y = r.minY, w = r.width, h = r.height
        guard w >= 180, h >= 100 else { return Path(roundedRect: r, cornerRadius: 12) }
        let c = trimCenter(w)
        func p(_ a: CGFloat, _ b: CGFloat) -> CGPoint { CGPoint(x: x + a, y: y + b) }
        return Path { path in
            path.move(to: p(32, 6))
            path.addQuadCurve(to: p(c - 57, 6), control: p(c * 0.43, 4))
            func crest(_ left: CGFloat, _ mid: CGFloat, _ right: CGFloat, _ rise: CGFloat, _ flat: CGFloat) {
                path.addLine(to: p(c + left, 6))
                path.addCurve(to: p(c + mid, 0), control1: p(c + left + rise, 6), control2: p(c + mid - flat, 0))
                path.addCurve(to: p(c + right, 6), control1: p(c + mid + flat, 0), control2: p(c + right - rise, 6))
            }
            func ears(_ outer: CGFloat, _ mid: CGFloat, _ inner: CGFloat) {
                crest(-outer, -mid, -inner, 5, 7)
                crest(inner, mid, outer, 5, 7)
            }
            switch motif {
            case "bunny": ears(30, 21, 13)
            case "dog": ears(51, 37, 22)
            case "mouse": ears(40, 28, 16)
            case "bear": ears(47, 35, 23)
            case "penguin", "duck", "jellyfish": crest(-57, 0, 57, 24, 31)
            case "lamb":
                for mid: CGFloat in [-24, 0, 24] { crest(mid - 12, mid, mid + 12, 4, 8) }
            default: ears(57, 44, 29)
            }
            path.addLine(to: p(c + 57, 6))
            path.addQuadCurve(to: p(w - 32, 6), control: p(w * 0.82, 8))
            path.addCurve(to: p(w, 38), control1: p(w - 10, 6), control2: p(w, 16))
            path.addQuadCurve(to: p(w, h - 38), control: p(w - 3, h * 0.49))
            path.addCurve(to: p(w - 38, h), control1: p(w, h - 13), control2: p(w - 13, h))
            path.addQuadCurve(to: p(38, h), control: p(w * 0.48, h - 3))
            path.addCurve(to: p(0, h - 38), control1: p(13, h), control2: p(0, h - 13))
            path.addQuadCurve(to: p(0, 38), control: p(2, h * 0.54))
            path.addCurve(to: p(32, 6), control1: p(0, 16), control2: p(10, 6))
            path.closeSubpath()
        }
    }

    /// A die-cut sheet with a scalloped edge and one turned-up corner.
    private static func sketchbook(_ r: CGRect, inset: CGFloat) -> Path {
        let w = r.width, h = r.height
        guard w >= 120, h >= 100 else { return rounded(r, radius: 8) }
        func p(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: r.minX + x, y: r.minY + y) }
        let fold = 19 - 0.58 * inset
        var path = Path()
        func scallops(_ length: CGFloat, _ point: (CGFloat, CGFloat) -> CGPoint) {
            let n = max(1, Int(((length + 2 * inset) / 32).rounded()))
            let step = length / CGFloat(n)
            for i in 0..<n {
                let x = CGFloat(i) * step
                path.addCurve(to: point(x + step, 2.6), control1: point(x + step * 0.24, -0.6),
                              control2: point(x + step * 0.76, -0.6))
            }
        }
        path.move(to: p(21, 2.6))
        scallops(w - 42) { p(21 + $0, $1) }
        path.addCurve(to: p(w - 2.6, 21), control1: p(w - 7, 0), control2: p(w, 7))
        scallops(h - 42) { p(w - $1, 21 + $0) }
        path.addLine(to: p(w - 2.6, h - fold))
        path.addLine(to: p(w - fold, h - 2.6))
        path.addLine(to: p(w - 21, h - 2.6))
        scallops(w - 42) { p(w - 21 - $0, h - $1) }
        path.addCurve(to: p(2.6, h - 21), control1: p(7, h), control2: p(0, h - 7))
        scallops(h - 42) { p($1, h - 21 - $0) }
        path.addCurve(to: p(21, 2.6), control1: p(0, 7), control2: p(7, 0))
        path.closeSubpath()
        return path
    }

    /// The crest and the soft corners are part of the window silhouette.
    private static func dome(_ r: CGRect) -> Path {
        let w = r.width, h = r.height, c = trimCenter(w)
        guard w >= 240, h >= 110 else { return rounded(r, radius: 15) }
        func p(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: r.minX + x, y: r.minY + y) }
        return Path { path in
            path.move(to: p(44, 8))
            path.addLine(to: p(c - 58, 8))
            path.addCurve(to: p(c, 0), control1: p(c - 30, 8), control2: p(c - 32, 0))
            path.addCurve(to: p(c + 58, 8), control1: p(c + 32, 0), control2: p(c + 30, 8))
            path.addLine(to: p(w - 44, 8))
            path.addCurve(to: p(w, 52), control1: p(w - 10, 8), control2: p(w, 20))
            path.addQuadCurve(to: p(w - 2, h - 50), control: p(w - 4, h * 0.52))
            path.addCurve(to: p(w - 56, h - 2), control1: p(w - 1, h - 14), control2: p(w - 19, h - 2))
            path.addQuadCurve(to: p(56, h - 2), control: p(w * 0.5, h + 2))
            path.addCurve(to: p(2, h - 50), control1: p(19, h - 2), control2: p(1, h - 14))
            path.addQuadCurve(to: p(0, 52), control: p(4, h * 0.52))
            path.addCurve(to: p(44, 8), control1: p(0, 20), control2: p(10, 8))
            path.closeSubpath()
        }
    }

    private static func roundedWindow(_ r: CGRect, inset: CGFloat, handheld: Bool) -> Path {
        let top = max(0, min((handheld ? 22 : 24) - inset, min(r.width, r.height) / 2))
        let bottom = max(0, min((handheld ? 38 : 32) - inset, min(r.width, r.height) / 2))
        let left = handheld ? top : bottom
        return Path { path in
            path.move(to: CGPoint(x: r.minX + top, y: r.minY))
            for (x, y, radius, start) in [(r.maxX - top, r.minY + top, top, -90.0),
                                          (r.maxX - bottom, r.maxY - bottom, bottom, 0),
                                          (r.minX + left, r.maxY - left, left, 90),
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
    var titleInset: CGFloat {
        if id == "nai" { return 10 }
        if style == .pencil || id == "otto" { return 4 }
        return style == .ink || style == .honey ? 6 : 0
    }

    func outline(_ role: PanelBox.Role) -> (color: Color, width: CGFloat) {
        switch style {
        case .pixel: return (colors.ink, role == .window ? 2.4 : 1.6)
        case .ink: return role == .window ? (colors.ink.opacity(0.86), 2) : (colors.ink, 1.35)
        case .pencil: return (Color(hex: 0x557F73).opacity(role == .window ? 1 : 0.56), role == .window ? 1.6 : 1.15)
        case .honey:
            if id == "nai", role == .window { return (Color(hex: 0xA66433), 1.9) }
            if id == "otto" {
                return role == .window ? (Color(hex: 0x48637D), 1.9) : (Color(hex: 0x7C97AF), 1.15)
            }
            return (role == .window ? colors.ink : Color(hex: 0xBC8248), role == .window ? 2 : 1.2)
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
        case .ink: Canvas { context, size in linePet(&context, size) }
        case .pencil: Canvas { context, size in sketchbook(&context, size) }
        case .honey:
            Canvas { context, size in
                switch theme.id {
                case "nai": dome(&context, size)
                case "otto": handheld(&context, size)
                default: storefront(&context, size)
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

    private func linePet(_ draw: inout GraphicsContext, _ size: CGSize) {
        let rim = PanelBox(.ink, .window, motif: theme.frame?.motif).inset(by: 3.5)
        draw.stroke(rim.path(in: CGRect(origin: .zero, size: size)), with: .color(.white.opacity(0.72)), lineWidth: 1.6)
        draw.translateBy(x: trimCenter(size.width), y: 0)
        let motif = theme.frame?.motif ?? "cat"
        let ink = theme.colors.ink, accent = theme.frame?.accent ?? Color(hex: 0xF6A4A0)
        var strokes = Path()
        for side: CGFloat in [-1, 1] {
            func p(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: side * x, y: y) }
            draw.dot(p(10, 20), 1.8, 2.4, ink)
            draw.dot(p(20, 24), 4, 2, Color(hex: 0xF39898))
            draw.dot(CGPoint(x: side * 10 - 0.45, y: 19.25), 0.68, 0.68, .white)
            draw.dot(CGPoint(x: side * 20 - 1, y: 23.35), 0.95, 0.55, .white)
            switch motif {
            case "cat": draw.dot(p(43, 5.5), 5, 2.6, accent)
            case "bunny": draw.dot(p(21, 8.5), 2.8, 6, accent)
            case "mouse": draw.dot(p(28, 7), 6, 4.5, accent)
            case "bear": draw.dot(p(35, 6), 5, 3, accent)
            case "dog", "lamb":
                var ear = Path()
                if motif == "dog" {
                    ear.move(to: p(30, 6))
                    ear.addQuadCurve(to: p(46, 13), control: p(46, -1))
                    ear.addQuadCurve(to: p(37, 18), control: p(46, 28))
                } else {
                    ear.move(to: p(26, 11))
                    ear.addQuadCurve(to: p(40, 15), control: p(41, 6))
                    ear.addQuadCurve(to: p(26, 11), control: p(36, 22))
                }
                ear.closeSubpath()
                draw.fill(ear, with: .color(accent))
                draw.stroke(ear, with: .color(ink), style: StrokeStyle(lineWidth: 1.5, lineJoin: .round))
            case "jellyfish":
                draw.dot(p(30, 18), 4, 7, accent)
                var tendrils = Path()
                for x: CGFloat in [6, 19] {
                    tendrils.move(to: p(x, 30))
                    tendrils.addQuadCurve(to: p(x + 5, 34), control: p(x, 36))
                }
                draw.stroke(tendrils, with: .color(accent), style: StrokeStyle(lineWidth: 2.5, lineCap: .round))
            default: break
            }
            if motif == "cat" || motif == "mouse" {
                strokes.move(to: p(27, 20))
                strokes.addLine(to: p(35, 18))
                strokes.move(to: p(27, 24))
                strokes.addLine(to: p(34, 26))
            }
        }
        func p(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: x, y: y) }
        switch motif {
        case "duck", "penguin":
            var tuft = Path()
            tuft.move(to: p(0, 10))
            tuft.addQuadCurve(to: p(-9, 8), control: p(-6, 6))
            tuft.move(to: p(0, 10))
            tuft.addQuadCurve(to: p(5, 7), control: p(2, 5))
            draw.stroke(tuft, with: .color(accent), style: StrokeStyle(lineWidth: 2, lineCap: .round))
            var beak = Path()
            if motif == "duck" {
                beak.addEllipse(in: CGRect(x: -6, y: 20, width: 12, height: 6))
            } else {
                beak.addLines([p(-4, 21), p(4, 21), p(0, 26)])
                beak.closeSubpath()
            }
            draw.fill(beak, with: .color(accent))
            draw.stroke(beak, with: .color(ink), style: StrokeStyle(lineWidth: 1.25, lineJoin: .round))
        case "jellyfish":
            strokes.move(to: p(-4, 23))
            strokes.addQuadCurve(to: p(4, 23), control: p(0, 28))
        default:
            for side: CGFloat in [-1, 1] {
                strokes.move(to: p(0, 23))
                strokes.addQuadCurve(to: p(side * 5, 24), control: p(side * 2.6, 27))
            }
            switch motif {
            case "dog", "bear": draw.dot(p(0, 22), 3, 2, ink)
            case "mouse": draw.dot(p(0, 22), 2.4, 1.7, accent)
            default: draw.dot(p(0, 22), 1.6, 1.2, ink)
            }
        }
        draw.stroke(strokes, with: .color(ink), style: StrokeStyle(lineWidth: 1.65, lineCap: .round))
    }

    /// Small drawings to the left of the pencil tip, within a 24 × 22 point patch.
    private func doodle(_ draw: GraphicsContext, frame: PetFrame) {
        var pen = draw
        pen.translateBy(x: -21, y: 24)
        var shape = Path()
        func p(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: x, y: y) }
        func dot(_ x: CGFloat, _ y: CGFloat) { pen.dot(p(x, y), 1.1, 1.1, frame.accent) }
        switch frame.motif {
        case "cat":
            shape.addLines([p(-10, -7), p(-4, -3)])
            shape.addQuadCurve(to: p(4, -3), control: p(0, -4))
            shape.addLine(to: p(10, -7))
            shape.addLine(to: p(10, 2))
            shape.addCurve(to: p(-10, 2), control1: p(10, 11), control2: p(-10, 11))
            shape.closeSubpath()
            dot(-4, 2)
            dot(4, 2)
        case "shiba":
            shape.move(to: p(-6, 5))
            shape.addQuadCurve(to: p(6, 5), control: p(0, -4))
            shape.addCurve(to: p(-6, 5), control1: p(9, 12), control2: p(-9, 12))
            for toe in [p(-8, -2), p(0, -6), p(8, -2)] { pen.dot(toe, 2.3, 2.8, frame.accent) }
        case "penguin":
            var branch = Path()
            branch.addLines([p(0, -10), p(0, 10)])
            for y: CGFloat in [-1, 1] {
                branch.move(to: p(-3, y * 8))
                branch.addLine(to: p(0, y * 5))
                branch.addLine(to: p(3, y * 8))
            }
            for i in 0..<3 { shape.addPath(branch, transform: .init(rotationAngle: .pi * CGFloat(i) / 3)) }
        case "hamster":
            shape.move(to: p(8, -9))
            shape.addCurve(to: p(-8, 5), control1: p(10, 10), control2: p(-6, 13))
            shape.addQuadCurve(to: p(8, -9), control: p(-11, -3))
            shape.move(to: p(2, -3))
            shape.addLine(to: p(-4, 4))
        case "duck":
            shape.move(to: p(-11, 0))
            shape.addQuadCurve(to: p(-3, 0), control: p(-6, 3))
            shape.addCurve(to: p(8, -4), control1: p(-8, -12), control2: p(8, -12))
            shape.addLine(to: p(12, -2))
            shape.addLine(to: p(8, 0))
            shape.addQuadCurve(to: p(0, 9), control: p(8, 9))
            shape.addQuadCurve(to: p(-11, 0), control: p(-10, 9))
            dot(4, -4)
        case "seal":
            shape.move(to: p(-5, 0))
            shape.addQuadCurve(to: p(12, 0), control: p(3, -12))
            shape.addQuadCurve(to: p(-5, 0), control: p(3, 12))
            shape.addLine(to: p(-11, 5))
            shape.addLine(to: p(-11, -5))
            shape.closeSubpath()
            dot(6, -1)
        case "redpanda":
            shape.move(to: p(-11, 6))
            shape.addCurve(to: p(10, -6), control1: p(4, 10), control2: p(13, 3))
            shape.addQuadCurve(to: p(0, -4), control: p(7, -13))
            shape.addQuadCurve(to: p(-11, 0), control: p(-2, 0))
            shape.closeSubpath()
            for (a, b) in [(p(3, -7), p(10, -3)), (p(-1, -2), p(6, 4)), (p(-5, 0), p(-3, 7))] {
                shape.move(to: a)
                shape.addLine(to: b)
            }
        case "hedgehog":
            shape.addLines([p(-10, 6), p(-12, -1), p(-8, 0), p(-9, -6), p(-4, -4),
                            p(-2, -9), p(1, -4), p(5, -6), p(6, -1), p(12, 4)])
            shape.addQuadCurve(to: p(-10, 6), control: p(4, 10))
            dot(5, 2)
        case "capybara":
            shape.addEllipse(in: CGRect(x: -9, y: -5.5, width: 18, height: 15))
            shape.move(to: p(0, -6))
            shape.addQuadCurve(to: p(8, -9), control: p(2, -12))
            shape.addQuadCurve(to: p(0, -6), control: p(6, -5))
        default: return
        }
        shape.move(to: p(12, 7))
        shape.addQuadCurve(to: p(23, 7), control: p(17, 4))
        pen.stroke(shape, with: .color(frame.accent), style: StrokeStyle(lineWidth: 2, lineCap: .round, lineJoin: .round))
    }

    private func sketchbook(_ draw: inout GraphicsContext, _ size: CGSize) {
        let w = size.width, h = size.height, mint = Color(hex: 0x557F73)
        let rim = PanelBox(.pencil, .window).inset(by: 3.4)
        draw.stroke(rim.path(in: CGRect(origin: .zero, size: size)), with: .color(.white.opacity(0.85)), lineWidth: 1.1)
        let seam = Path(roundedRect: CGRect(x: 6.5, y: 6.5, width: w - 13, height: h - 13), cornerRadius: 17)
        draw.stroke(seam, with: .color(mint.opacity(0.42)),
                    style: StrokeStyle(lineWidth: 0.95, lineCap: .round, dash: [3, 4.5]))
        var fold = Path()
        fold.move(to: CGPoint(x: w - 19, y: h - 3.2))
        fold.addQuadCurve(to: CGPoint(x: w - 3.2, y: h - 19), control: CGPoint(x: w - 23, y: h - 23))
        fold.closeSubpath()
        draw.fill(fold, with: .color(theme.colors.desk))
        draw.stroke(fold, with: .color(mint), style: StrokeStyle(lineWidth: 1.4, lineJoin: .round))
        var crease = Path()
        crease.move(to: CGPoint(x: w - 17, y: h - 10))
        crease.addQuadCurve(to: CGPoint(x: w - 10, y: h - 17), control: CGPoint(x: w - 17, y: h - 17))
        draw.stroke(crease, with: .color(.white), style: StrokeStyle(lineWidth: 1.4, lineCap: .round))

        // Keep the same pencil tip and paper fold as the drawing changes.
        draw.translateBy(x: trimCenter(w), y: 0)
        func p(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: x, y: y) }
        let ink = Color(hex: 0x704F43)
        if let frame = theme.frame {
            doodle(draw, frame: frame)
        } else {
            var heart = Path()
            heart.move(to: p(-40, 33))
            heart.addCurve(to: p(-21, 34), control1: p(-31, 29), control2: p(-28, 39))
            heart.addCurve(to: p(-17, 18), control1: p(-1, 19), control2: p(-11, 8))
            heart.addCurve(to: p(-22, 34), control1: p(-28, 7), control2: p(-36, 22))
            heart.addCurve(to: p(2, 31), control1: p(-14, 41), control2: p(-9, 28))
            draw.stroke(heart, with: .color(Color(hex: 0xEA776E)),
                        style: StrokeStyle(lineWidth: 2.3, lineCap: .round, lineJoin: .round))
        }
        draw.dot(p(-38, 21), 2.2, 2.2, Color(hex: 0xF5BD55))
        draw.dot(p(-1, 15), 1.6, 1.6, .white)
        draw.translateBy(x: 2, y: 31)
        draw.rotate(by: .degrees(-29))
        var pencil = Path()
        pencil.addLines([p(0, 0), p(10, -4.7), p(36, -4.7)])
        pencil.addQuadCurve(to: p(36, 4.7), control: p(42, 0))
        pencil.addLine(to: p(10, 4.7))
        pencil.closeSubpath()
        draw.fill(pencil, with: .color(Color(hex: 0xFFDFAB)))
        var paint = Path()
        paint.addLines([p(10, -4.7), p(33, -4.7), p(33, 4.7), p(10, 4.7), p(12, 0)])
        paint.closeSubpath()
        paint.addLines([p(0, 0), p(5, -2.4), p(5, 2.4)])
        draw.fill(paint, with: .color(theme.frame?.accent ?? Color(hex: 0xFF9383)))
        let shine = theme.frame == nil ? Color(hex: 0xFFD6B8) : Color.white.opacity(0.55)
        draw.fill(Path(roundedRect: CGRect(x: 13, y: -3, width: 17, height: 2), cornerRadius: 1), with: .color(shine))
        draw.stroke(pencil, with: .color(ink), style: StrokeStyle(lineWidth: 1.5, lineJoin: .round))
    }

    private func dome(_ draw: inout GraphicsContext, _ size: CGSize) {
        let box = PanelBox(.honey, .window, themeID: "nai")
        let bounds = CGRect(origin: .zero, size: size)
        draw.stroke(box.inset(by: 3.8).path(in: bounds), with: .color(Color(hex: 0xFFD466)), lineWidth: 4)
        draw.stroke(box.inset(by: 3).path(in: bounds), with: .color(Color(hex: 0xFFF9DB)), lineWidth: 1.7)
        draw.translateBy(x: trimCenter(size.width), y: 0)
        let ink = theme.colors.ink
        var glint = Path()
        glint.move(to: CGPoint(x: -17, y: 10))
        glint.addQuadCurve(to: CGPoint(x: -7, y: 8.1), control: CGPoint(x: -11, y: 7.8))
        draw.stroke(glint, with: .color(.white.opacity(0.8)), style: StrokeStyle(lineWidth: 2.4, lineCap: .round))
        draw.dot(CGPoint(x: -3, y: 8), 1.15, 1.15, .white.opacity(0.8))
        var ledge = Path()
        ledge.move(to: CGPoint(x: -42, y: 37))
        ledge.addQuadCurve(to: CGPoint(x: 42, y: 37), control: CGPoint(x: 0, y: 33))
        draw.stroke(ledge, with: .color(ink.opacity(0.56)), style: StrokeStyle(lineWidth: 1.5, lineCap: .round))
        for side: CGFloat in [-1, 1] {
            func p(_ x: CGFloat, _ y: CGFloat) -> CGPoint { CGPoint(x: side * x, y: y) }
            draw.dot(p(13, 19), 5.1, 5.8, ink)
            draw.dot(p(13, 19), 4.3, 5, Color(hex: 0x81B65B))
            draw.dot(p(12.7, 19), 2.95, 3.7, Color(hex: 0x282B1F))
            draw.dot(CGPoint(x: side * 12.7 - 1, y: 17.4), 1.25, 1.25, .white)
            draw.dot(CGPoint(x: side * 12.7 + 1.55, y: 20.7), 0.56, 0.56, .white)
            draw.dot(p(23, 25), 4.6, 2.1, Color(hex: 0xFFA073))
            draw.dot(p(22, 24.6), 1.1, 1.1, .white.opacity(0.8))
            draw.dot(p(27, 35), 8.7, 6.7, ink)
            draw.dot(p(27, 35), 7.2, 5.2, Color(hex: 0xFFCA48))
            draw.dot(p(27, 33), 4.4, 1.6, Color(hex: 0xFFF2AC))
            var toes = Path()
            for x: CGFloat in [25, 29] {
                toes.move(to: p(x, 40))
                toes.addLine(to: p(x, 37.6))
            }
            draw.stroke(toes, with: .color(ink), style: StrokeStyle(lineWidth: 1.2, lineCap: .round))
        }
        var smile = Path()
        smile.move(to: CGPoint(x: -4.7, y: 25))
        smile.addQuadCurve(to: CGPoint(x: 4.7, y: 25), control: CGPoint(x: 0, y: 28.8))
        draw.stroke(smile, with: .color(ink), style: StrokeStyle(lineWidth: 1.9, lineCap: .round))
    }

    /// A small direction pad, speaker grille and two buttons on the handheld casing.
    private func handheld(_ draw: inout GraphicsContext, _ size: CGSize) {
        let rim = PanelBox(.honey, .window, themeID: "otto").inset(by: 3.6)
        draw.stroke(rim.path(in: CGRect(origin: .zero, size: size)), with: .color(.white.opacity(0.82)), lineWidth: 1.5)
        draw.translateBy(x: trimCenter(size.width), y: 25)
        let pad = Color(hex: 0x49647D)
        for bar in [CGRect(x: -36.5, y: -3, width: 17, height: 6),
                    CGRect(x: -31, y: -8.5, width: 6, height: 17)] {
            draw.fill(Path(roundedRect: bar, cornerRadius: 1.5), with: .color(pad))
        }
        draw.dot(CGPoint(x: -28, y: 0), 2, 2, Color(hex: 0x7394AE))
        let slot = Path(roundedRect: CGRect(x: -1.2, y: -5, width: 2.4, height: 10), cornerRadius: 1.2)
        for x: CGFloat in [-7.5, -2.5, 2.5, 7.5] {
            var grille = draw
            grille.translateBy(x: x, y: 0)
            grille.rotate(by: .degrees(14))
            grille.fill(slot, with: .color(Color(hex: 0x819DB4)))
        }
        for (center, paint) in [(CGPoint(x: 22, y: 3), Color(hex: 0x79AACB)),
                                (CGPoint(x: 34, y: -3), Color(hex: 0xEE8E84))] {
            draw.dot(center, 5.9, 5.9, Color(hex: 0x48637D))
            draw.dot(center, 4.7, 4.7, paint)
            draw.dot(CGPoint(x: center.x - 1.4, y: center.y - 1.8), 1.1, 1.1, .white.opacity(0.8))
        }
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
