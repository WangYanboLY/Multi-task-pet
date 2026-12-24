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
    /// Which hand-drawn take a line pet shows.
    var take = 0
}

struct Pet: Identifiable {
    enum Art {
        case pixel(PetSkin)
        case line(LinePet)
        case pictures(PetPictures)
    }

    let id: String
    let name: String
    let art: Art
}

/// One pet in any style, standing on the same ground. The frame is 120 x 90 at scale 1.
struct PetFigure: View {
    let pet: Pet
    var scale: CGFloat = 1
    var pose = PetPose()

    var body: some View {
        Group {
            switch pet.art {
            case .pixel(let skin):
                MorphingPet(skin: skin, pixel: 3.5 * scale, edge: max(scale, 0.5), pose: pose)
                    .offset(x: 3 * scale, y: 3.5 * scale)
            case .line(let drawn):
                Canvas { context, _ in
                    var context = context
                    context.scaleBy(x: scale, y: scale)
                    context.translateBy(x: 3, y: 3 + (pose.bent ? 3.3 : 0))
                    context.scaleBy(x: 1, y: pose.bent ? 0.96 : 1)
                    for pass in [LineBrush.Pass.edge, .paint] {
                        var brush = LineBrush(context, pass, take: pose.take, eyesClosed: pose.eyesClosed || pose.asleep)
                        drawn.draw(&brush)
                    }
                }
            case .pictures(let pictures):
                Image(nsImage: pictures.image(for: pose))
                    .resizable()
                    .interpolation(.high)
                    .scaledToFit()
                    .frame(width: 114 * scale, height: 82 * scale, alignment: .bottom)
                    .scaleEffect(x: 1, y: pose.bent ? 0.97 : 1, anchor: .bottom)
                    .offset(x: -1 * scale, y: 3 * scale)
            }
        }
        .frame(width: 120 * scale, height: 90 * scale, alignment: .topLeading)
    }
}

// MARK: Picture skins

/// Transparent pictures of one pet, one per pose. Only `idle` is required.
struct PetPictures {
    let idle: NSImage
    let blink: NSImage?
    let sleep: NSImage?
    let hop: NSImage?

    init?(folder: URL) {
        func picture(_ name: String) -> NSImage? { NSImage(contentsOf: folder.appendingPathComponent(name + ".png")) }
        guard let idle = picture("idle") else { return nil }
        self.idle = idle
        blink = picture("blink")
        sleep = picture("sleep")
        hop = picture("hop")
    }

    func image(for pose: PetPose) -> NSImage {
        if pose.asleep { return sleep ?? blink ?? idle }
        if pose.lift > 0 { return hop ?? idle }
        return pose.eyesClosed ? blink ?? idle : idle
    }
}

/// Themes made of pictures: `~/.agent-pet/skins/<theme>/<pet>/idle.png`.
enum PictureSkins {
    static let folder = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".agent-pet/skins")

    static func themes() -> [PanelTheme] {
        subfolders(of: folder).compactMap { theme in
            let pets = subfolders(of: theme).compactMap { pet in
                PetPictures(folder: pet).map {
                    Pet(id: theme.lastPathComponent + "/" + pet.lastPathComponent, name: pet.lastPathComponent, art: .pictures($0))
                }
            }
            guard !pets.isEmpty else { return nil }
            return PanelTheme(id: "pictures/" + theme.lastPathComponent, name: theme.lastPathComponent, style: .line,
                              colors: PanelTheme.builtIn(.line), pets: Array(pets.prefix(9)))
        }
    }

    private static func subfolders(of url: URL) -> [URL] {
        let contents = (try? FileManager.default.contentsOfDirectory(at: url, includingPropertiesForKeys: [.isDirectoryKey],
                                                                     options: .skipsHiddenFiles)) ?? []
        return contents
            .filter { (try? $0.resourceValues(forKeys: [.isDirectoryKey]))?.isDirectory == true }
            .sorted { $0.lastPathComponent.localizedStandardCompare($1.lastPathComponent) == .orderedAscending }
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

/// The little "z z z" of a sleeping pet, one more letter per frame.
struct PetDream: View {
    let frame: Int
    private static let glyph = ["#####", "...#.", "..#..", ".#...", "#####"]
    private static let spots: [(x: CGFloat, y: CGFloat, unit: CGFloat)] = [(1, 28, 1), (6, 16, 1.5), (12, 1, 2)]

    var body: some View {
        Canvas { context, _ in
            for spot in Self.spots.prefix(frame) {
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
