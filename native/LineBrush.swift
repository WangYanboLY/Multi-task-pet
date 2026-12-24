import SwiftUI

typealias Spot = (x: CGFloat, y: CGFloat)

/// Repeatable noise in -1...1.
private func noise(_ a: Int, _ b: Int, _ c: Int = 0) -> CGFloat {
    let wave = sin(Double(a * 127 + b * 311 + c * 743) * 12.9898) * 43758.5453
    return CGFloat(wave - wave.rounded(.down)) * 2 - 1
}

/// A smooth curve through the points, sampled finely.
private func sampled(_ points: [CGPoint], closed: Bool, steps: Int = 14) -> [CGPoint] {
    let count = points.count
    guard count > 1 else { return points }
    func at(_ index: Int) -> CGPoint { closed ? points[(index + count) % count] : points[min(max(index, 0), count - 1)] }
    func mix(_ a: CGFloat, _ b: CGFloat, _ c: CGFloat, _ d: CGFloat, _ t: CGFloat) -> CGFloat {
        let square = t * t, cube = square * t
        return 0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * square + (3 * b - a - 3 * c + d) * cube)
    }
    var result: [CGPoint] = []
    for index in 0..<(closed ? count : count - 1) {
        let (a, b, c, d) = (at(index - 1), at(index), at(index + 1), at(index + 2))
        for step in 0..<steps {
            let t = CGFloat(step) / CGFloat(steps)
            result.append(CGPoint(x: mix(a.x, b.x, c.x, d.x, t), y: mix(a.y, b.y, c.y, d.y, t)))
        }
    }
    if !closed { result.append(points[count - 1]) }
    return result
}

private func polygon(_ points: [CGPoint], closed: Bool = true) -> Path {
    var path = Path()
    path.addLines(points)
    if closed { path.closeSubpath() }
    return path
}

/// Draws a pet with thin soft lines, round shapes, flat pale color and a lot of white,
/// first as a white cut-out edge and then for real. The canvas is 114 x 84.
struct LineBrush {
    enum Pass { case edge, paint }
    static let ink: UInt32 = 0x3D3634
    var context: GraphicsContext
    let pass: Pass
    var take = 0
    var eyesClosed = false
    private var strokes = 0
    init(_ context: GraphicsContext, _ pass: Pass, take: Int, eyesClosed: Bool) { self.context = context; self.pass = pass; self.take = take; self.eyesClosed = eyesClosed }

    private mutating func hand(_ spots: [Spot], _ amount: CGFloat = 0.38) -> [CGPoint] {
        strokes += 1
        return spots.enumerated().map { CGPoint(x: $1.x + noise(strokes, $0, take * 2) * amount, y: $1.y + noise(strokes, $0, take * 2 + 1) * amount) }
    }
    /// The width swells and thins a little, like a soft brush pen.
    private func pressed(_ points: [CGPoint], width: CGFloat, closed: Bool) -> Path {
        let n = points.count; guard n > 2 else { return Path() }
        var left: [CGPoint] = [], right: [CGPoint] = []; let seed = CGFloat(strokes)
        for i in 0..<n {
            let a = closed ? points[(i - 1 + n) % n] : points[max(i - 1, 0)], b = closed ? points[(i + 1) % n] : points[min(i + 1, n - 1)]
            let length = max(hypot(b.x - a.x, b.y - a.y), 0.001), nx = -(b.y - a.y) / length, ny = (b.x - a.x) / length, t = CGFloat(i) / CGFloat(n - 1)
            let half = width * (1 + sin(t * 2 * .pi * 2 + seed) * 0.13) / 2 * (closed ? 1 : min(1, 0.55 + min(t, 1 - t) * 4))
            left.append(CGPoint(x: points[i].x + nx * half, y: points[i].y + ny * half)); right.append(CGPoint(x: points[i].x - nx * half, y: points[i].y - ny * half))
        }
        var path = Path()
        if closed { path.addLines(left); path.closeSubpath(); path.addLines(right.reversed()); path.closeSubpath() } else { path.addLines(left + right.reversed()); path.closeSubpath() }
        return path
    }
    private func edge(_ path: Path, filled: Bool = true) {
        if filled { context.fill(path, with: .color(.white)) }
        context.stroke(path, with: .color(.white), style: StrokeStyle(lineWidth: 7, lineCap: .round, lineJoin: .round))
    }
    mutating func body(_ spots: [Spot], _ color: UInt32 = 0xFFFFFF, patches: [([Spot], UInt32)] = [], width: CGFloat = 1.9) {
        let points = sampled(hand(spots), closed: true), path = polygon(points)
        guard pass == .paint else { edge(path); return }
        context.fill(path, with: .color(Color(hex: color)))
        if !patches.isEmpty { context.drawLayer { l in l.clip(to: path); for p in patches { l.fill(polygon(sampled(p.0.map { CGPoint(x: $0.x, y: $0.y) }, closed: true)), with: .color(Color(hex: p.1))) } } }
        context.fill(pressed(points, width: width, closed: true), with: .color(Color(hex: Self.ink)), style: FillStyle(eoFill: true))
    }
    /// A woolly outline: round bumps that meet in soft creases.
    mutating func cloud(_ x: CGFloat, _ y: CGFloat, _ width: CGFloat, _ height: CGFloat, bumps: Int, puff: CGFloat, turn: CGFloat = 0, _ color: UInt32 = 0xFFFFFF) {
        let corners = hand((0..<bumps).map { index -> Spot in
            let angle = (CGFloat(index) / CGFloat(bumps) + turn) * 2 * .pi
            return (x + cos(angle) * width, y + sin(angle) * height)
        })
        var points: [CGPoint] = []
        for index in 0..<bumps {
            let from = corners[index], to = corners[(index + 1) % bumps]
            for step in 0..<12 {
                let t = CGFloat(step) / 12, rise = sin(t * .pi)
                let px = from.x + (to.x - from.x) * (t + sin(t * 2 * .pi) * -0.05), py = from.y + (to.y - from.y) * (t + sin(t * 2 * .pi) * -0.05)
                let length = max(hypot(px - x, py - y), 1)
                points.append(CGPoint(x: px + (px - x) / length * puff * pow(rise, 0.7), y: py + (py - y) / length * puff * pow(rise, 0.7)))
            }
        }
        let path = polygon(points)
        guard pass == .paint else { edge(path); return }
        context.fill(path, with: .color(Color(hex: color)))
        context.stroke(path, with: .color(Color(hex: Self.ink)), style: StrokeStyle(lineWidth: 1.85, lineCap: .round, lineJoin: .round))
    }
    mutating func line(_ spots: [Spot], _ width: CGFloat = 2, _ color: UInt32 = LineBrush.ink, outside: Bool = false) {
        let points = sampled(hand(spots), closed: false)
        guard pass == .paint else { if outside { edge(polygon(points, closed: false), filled: false) }; return }
        context.fill(pressed(points, width: width, closed: false), with: .color(Color(hex: color)))
    }
    mutating func dot(_ x: CGFloat, _ y: CGFloat, _ rx: CGFloat, _ ry: CGFloat? = nil, _ color: UInt32 = LineBrush.ink, _ alpha: Double = 1) {
        guard pass == .paint else { return }; let ry = ry ?? rx
        context.fill(Path(ellipseIn: CGRect(x: x - rx, y: y - ry, width: rx * 2, height: ry * 2)), with: .color(Color(hex: color).opacity(alpha)))
    }
    mutating func face(_ x: CGFloat, _ y: CGFloat, spread: CGFloat, size: CGFloat = 2.1, cheek: UInt32 = 0xFFB3BA, nose: Bool = true, mouth: Bool = true) {
        for side in [-1, 1] as [CGFloat] {
            if eyesClosed { line([(x + side * spread - 3.4, y - 0.3), (x + side * spread, y + 1.8), (x + side * spread + 3.4, y - 0.3)], 1.8) } else { dot(x + side * spread, y, size, size * 1.18) }
            dot(x + side * (spread + 7), y + 6.4, 4.4, 2.6, cheek, 0.85)
        }
        if nose { dot(x, y + 4.4, 2.2, 1.6) }
        if mouth { line([(x - 3.8, y + 7), (x - 1.9, y + 9.1), (x, y + 7.2), (x + 1.9, y + 9.1), (x + 3.8, y + 7)], 1.6) }
    }
    mutating func heart(_ x: CGFloat, _ y: CGFloat, _ s: CGFloat, _ color: UInt32) {
        body([(x, y + s), (x - s * 0.62, y + s * 0.42), (x - s * 1.02, y - s * 0.12), (x - s * 0.84, y - s * 0.66), (x - s * 0.4, y - s * 0.74), (x, y - s * 0.34), (x + s * 0.4, y - s * 0.74), (x + s * 0.84, y - s * 0.66), (x + s * 1.02, y - s * 0.12), (x + s * 0.62, y + s * 0.42)], color, width: 1.7)
    }
}
