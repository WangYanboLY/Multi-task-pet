import AppKit
import SwiftUI

struct PetPose: Equatable {
    var bent = false
    var eyesClosed = false
    var asleep = false
    /// Steps above the ground during a hop.
    var lift = 0
    /// Which "z" is rising while asleep.
    var dream = 0
    /// Stays on for a moment after the landing.
    var happy = false
}

struct Pet: Identifiable {
    enum Art {
        case pixel(PetSkin)
        case pictures(PetPictures)
        case status(TaskIcons)
    }

    let id: String
    let name: String
    let art: Art

    var usesOwnArtwork: Bool {
        switch art {
        case .pixel: return false
        case .pictures(let pictures): return pictures.isSticker
        case .status: return true
        }
    }
}

/// One pet in any style, standing on the same ground. The frame is 120 x 90 at scale 1.
struct PetFigure: View {
    let pet: Pet
    var scale: CGFloat = 1
    var pose = PetPose()
    var status: TaskIcon = .active
    var animate = false
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        Group {
            switch pet.art {
            case .pixel(let skin):
                MorphingPet(skin: skin, pixel: 3.5 * scale, edge: max(scale, 0.5), pose: pose)
                    .offset(x: 3 * scale, y: 3.5 * scale)
            case .pictures(let pictures) where pictures.isSticker:
                Group {
                    if animate, !reduceMotion, let clip = pictures.clip {
                        StatusPlayer(image: clip, idle: false)
                    } else if pictures.circular {
                        Image(nsImage: pictures.image(for: PetPose()))
                            .resizable().interpolation(.high).scaledToFit().clipShape(Circle())
                    } else {
                        Image(nsImage: pictures.image(for: PetPose()))
                            .resizable().interpolation(.high).scaledToFit()
                    }
                }
                .allowsHitTesting(false)
                .frame(width: 114 * scale, height: 82 * scale, alignment: .bottom)
                .offset(x: -1 * scale, y: 3 * scale)
            case .pictures(let pictures):
                Image(nsImage: pictures.image(for: pose))
                    .resizable()
                    .interpolation(.high)
                    .scaledToFit()
                    .frame(width: 114 * scale, height: 82 * scale, alignment: .bottom)
                    .scaleEffect(x: 1, y: pose.bent ? 0.97 : 1, anchor: .bottom)
                    .offset(x: -1 * scale, y: 3 * scale)
            case .status(let icons):
                TaskPicture(icons: icons, status: status, animate: animate)
                    .frame(width: 114 * scale, height: 82 * scale, alignment: .bottom)
                    .offset(x: -1 * scale, y: 3 * scale)
            }
        }
        .frame(width: 120 * scale, height: 90 * scale, alignment: .topLeading)
    }
}

/// Each preview plays independently of the desktop status.
struct TaskPicture: View {
    let icons: TaskIcons
    let status: TaskIcon
    var animate = true
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    var body: some View {
        let clip = icons.animation(for: status)
        if animate, !reduceMotion, status == .quiet || clip != nil {
            StatusPlayer(image: clip ?? icons[status], idle: status == .quiet)
                .allowsHitTesting(false)
        } else {
            Image(nsImage: icons[status])
                .resizable()
                .interpolation(.high)
                .scaledToFit()
        }
    }
}

/// Panels keep their content when ordered out. Pause until the window returns.
private final class StatusImageView: NSImageView {
    private var visibility: NSKeyValueObservation?
    private var source: NSImage?
    private(set) var idle = false

    func display(_ next: NSImage?, idle: Bool) {
        guard next !== source || self.idle != idle else { return }
        animates = false
        self.idle = idle
        source = next
        // Each GIF representation has its own mutable frame cursor.
        image = idle ? next : next?.copy() as? NSImage
        updatePlayback()
    }

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        visibility = window?.observe(\.isVisible) { [weak self] _, _ in
            MainActor.assumeIsolated { self?.updatePlayback() }
        }
        updatePlayback()
    }

    override func viewDidHide() {
        super.viewDidHide()
        animates = false
        layer?.removeAnimation(forKey: "idleNudge")
    }

    override func viewDidUnhide() {
        super.viewDidUnhide()
        updatePlayback()
    }

    private func updatePlayback() {
        let visible = image != nil && window?.isVisible == true && !isHiddenOrHasHiddenAncestor
        animates = visible && !idle
        guard visible && idle else {
            layer?.removeAnimation(forKey: "idleNudge")
            return
        }
        guard let layer, layer.animation(forKey: "idleNudge") == nil else { return }
        // A brief one-point nudge of the idle control, with no layout or hit area change.
        let nudge = CAKeyframeAnimation(keyPath: "transform.translation.x")
        nudge.values = [0, -1, 1, -0.65, 0.4, 0, 0]
        nudge.keyTimes = [0, 0.014, 0.028, 0.042, 0.056, 0.072, 1]
        nudge.duration = 5
        nudge.repeatCount = .infinity
        layer.add(nudge, forKey: "idleNudge")
    }
}

private struct StatusPlayer: NSViewRepresentable {
    let image: NSImage
    let idle: Bool

    func makeNSView(context: Context) -> StatusImageView {
        let view = StatusImageView()
        view.wantsLayer = true
        view.imageScaling = .scaleProportionallyUpOrDown
        view.imageAlignment = .alignBottom
        return view
    }

    func updateNSView(_ view: StatusImageView, context: Context) {
        view.display(image, idle: idle)
    }

    func sizeThatFits(_ proposal: ProposedViewSize, nsView: StatusImageView, context: Context) -> CGSize? {
        proposal.replacingUnspecifiedDimensions(by: image.size)
    }

    static func dismantleNSView(_ view: StatusImageView, coordinator: ()) {
        view.display(nil, idle: false)
    }
}

// MARK: What surrounds the pet

/// The circle that stands for a lane, both above the pet and in the panel.
struct LaneBadge: View {
    let lane: Lane
    let count: Int
    let theme: PanelTheme
    let diameter: CGFloat

    var body: some View {
        let isPixel = theme.style == .pixel
        let shadow = isPixel ? CGSize(width: 1, height: 1.5) : .zero
        let fontSize = diameter * (count > 99 ? 0.34 : 0.46)
        Text(count > 99 ? "99+" : "\(count)")
            .font(isPixel ? .system(size: fontSize, weight: .semibold) : .custom("STYuanti-SC-Bold", size: fontSize))
            .foregroundStyle(theme.colors.laneInk)
            .frame(width: diameter, height: diameter)
            .background { Circle().inset(by: 0.6).fill(theme.color(lane)) }
            .overlay { Circle().strokeBorder(theme.colors.laneInk, lineWidth: isPixel ? 1.25 : 1.6) }
            .background { Circle().fill(theme.colors.laneInk).offset(shadow) }
            .background { Circle().fill(PixelPet.edgeColor).padding(-1) }
            .background { Circle().fill(PixelPet.edgeColor).padding(-1).offset(shadow) }
            .help("\(lane.title)：\(count)")
            .accessibilityLabel("\(lane.title) \(count)")
    }
}

extension View {
    /// A thin pale rim that keeps dark drawings visible on a dark desktop.
    func stickerEdge() -> some View {
        let rim = PixelPet.edgeColor
        return shadow(color: rim, radius: 0, x: 1).shadow(color: rim, radius: 0, x: -1)
            .shadow(color: rim, radius: 0, y: 1).shadow(color: rim, radius: 0, y: -1)
    }
}

/// The little "z z z" of a sleeping pet, one more letter per frame.
struct PetDream: View {
    let frame: Int
    let theme: PanelTheme
    private static let glyph = ["#####", "...#.", "..#..", ".#...", "#####"]
    private static let spots: [(x: CGFloat, y: CGFloat, unit: CGFloat)] = [(1, 28, 1), (6, 16, 1.5), (12, 1, 2)]

    var body: some View {
        Canvas { context, _ in
            for spot in Self.spots.prefix(frame) {
                if theme.style != .pixel {
                    let letter = Text("z").font(.custom("STYuanti-SC-Bold", size: spot.unit * 8.5))
                    for (x, y) in [(-1, 0), (1, 0), (0, -1), (0, 1)] {
                        context.draw(letter.foregroundColor(PixelPet.edgeColor), at: CGPoint(x: spot.x + 4 + CGFloat(x), y: spot.y + 4 + CGFloat(y)))
                    }
                    context.draw(letter.foregroundColor(theme.colors.ink), at: CGPoint(x: spot.x + 4, y: spot.y + 4))
                    continue
                }
                var letter = Path(), outline = Path()
                for (y, row) in Self.glyph.enumerated() {
                    for (x, cell) in row.enumerated() where cell == "#" {
                        let rect = CGRect(x: spot.x + 1 + CGFloat(x) * spot.unit, y: spot.y + 1 + CGFloat(y) * spot.unit,
                                          width: spot.unit, height: spot.unit)
                        letter.addRect(rect)
                        outline.addRect(rect.insetBy(dx: -1, dy: -1))
                    }
                }
                context.fill(outline, with: .color(PixelPet.edgeColor))
                context.fill(letter, with: .color(PetSkin.ink))
            }
        }
        .frame(width: 25, height: 36)
    }
}
