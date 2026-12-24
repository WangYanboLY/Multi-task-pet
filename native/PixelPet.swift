import SwiftUI

/// One pet drawn as pixel art. Each character of `art` is one pixel: `#` is the outline,
/// a space is transparent and every other character is a color from `colors`.
struct PetSkin: Identifiable {
    struct Block {
        let row: Int
        let columns: Range<Int>
        let color: Color
    }

    /// Where the eyes sit, so they can close. The right eye mirrors the left one.
    struct Eyes {
        var column = 8
        var right: Int?
        var row = 9
        var width = 2
        var height = 4
        /// Taken from the pixels beside the eye unless given.
        var fill: Character?
        var lid: Character = "#"
    }

    static let columns = 32
    static let rows = 23
    static let ink = Color(hex: 0x1C1B17)

    let id: String
    let name: String
    let awake: [Block]
    let asleep: [Block]
    /// Row by row, for turning one pet into another.
    let cells: [Color?]
    /// The row that folds away when the pet breathes out.
    let bend: Int

    init(_ id: String, _ name: String, _ colors: [Character: UInt32], eyes: Eyes? = Eyes(), bend: Int = 20,
         _ art: String) {
        self.id = id
        self.name = name
        self.bend = bend
        var grid = art.split(separator: "\n", omittingEmptySubsequences: false).map { line in
            Array(String(line).padding(toLength: Self.columns, withPad: " ", startingAt: 0))
        }
        while grid.count < Self.rows { grid.append(Array(repeating: " ", count: Self.columns)) }
        let palette = colors.mapValues { Color(hex: $0) }.merging(["#": Self.ink]) { color, _ in color }
        cells = grid.flatMap { $0.map { palette[$0] } }
        awake = Self.blocks(grid, palette)
        asleep = Self.blocks(eyes.map { Self.close($0, in: grid) } ?? grid, palette)
    }

    private static func close(_ eyes: Eyes, in grid: [[Character]]) -> [[Character]] {
        var closed = grid
        let right = eyes.right ?? 28 - eyes.column - eyes.width
        for (start, isLeft) in [(eyes.column, true), (right, false)] {
            let end = start + eyes.width
            for row in eyes.row..<(eyes.row + eyes.height) {
                let beside = isLeft ? [grid[row][start - 1], grid[row][end]] : [grid[row][end], grid[row][start - 1]]
                let fill = eyes.fill ?? beside.first { $0 != "#" } ?? "#"
                for column in start..<end {
                    closed[row][column] = row == eyes.row + eyes.height - 1 ? eyes.lid : fill
                }
            }
        }
        return closed
    }

    /// Neighboring pixels of one color are drawn as a single block.
    private static func blocks(_ grid: [[Character]], _ palette: [Character: Color]) -> [Block] {
        grid.enumerated().flatMap { row, cells -> [Block] in
            var blocks: [Block] = []
            var start = 0
            while start < cells.count {
                let end = cells[start...].firstIndex { $0 != cells[start] } ?? cells.count
                if let color = palette[cells[start]] {
                    blocks.append(Block(row: row, columns: start..<end, color: color))
                }
                start = end
            }
            return blocks
        }
    }
}

struct PetPose: Equatable {
    var bent = false
    var eyesClosed = false
    var asleep = false
    /// Art pixels above the ground.
    var lift = 0
    /// Which "z" is rising while asleep.
    var dream = 0
}

struct PixelPet: View {
    /// A change of pet spreads over this many steps, a few scattered pixels at a time.
    static let morphSteps = 9
    static let edgeColor = Color(hex: 0xF6F1E3)

    let skin: PetSkin
    var pixel: CGFloat = 3.5
    /// A thin light edge keeps the black outline readable over dark windows.
    var edge: CGFloat = 1
    var pose = PetPose()
    var morph: (from: PetSkin, step: Int)?
    @Environment(\.displayScale) private var displayScale

    private static let order: [Int] = {
        var seed: UInt32 = 7
        return (0..<(PetSkin.columns * PetSkin.rows)).map { _ in
            seed = seed &* 1_664_525 &+ 1_013_904_223
            return Int(seed >> 16) % (morphSteps - 1)
        }
    }()

    var body: some View {
        Canvas { context, _ in
            let blocks = blocks
            var outline = Path()
            for block in blocks {
                outline.addRect(rect(block).insetBy(dx: -edge, dy: -edge))
            }
            context.fill(outline, with: .color(Self.edgeColor))
            for block in blocks {
                context.fill(Path(rect(block)), with: .color(block.color))
            }
        }
        .frame(width: CGFloat(PetSkin.columns) * pixel + 2 * edge,
               height: CGFloat(PetSkin.rows) * pixel + 2 * edge)
    }

    private var blocks: [PetSkin.Block] {
        guard let morph, morph.step < Self.morphSteps else {
            let blocks = pose.eyesClosed || pose.asleep ? skin.asleep : skin.awake
            guard pose.bent else { return blocks }
            return blocks.compactMap { block in
                if block.row == skin.bend { return nil }
                return block.row > skin.bend ? block
                    : PetSkin.Block(row: block.row + 1, columns: block.columns, color: block.color)
            }
        }
        return (0..<skin.cells.count).compactMap { index in
            let turn = Self.order[index]
            var color = turn < morph.step ? skin.cells[index] : morph.from.cells[index]
            if turn == morph.step, color != nil || skin.cells[index] != nil { color = .white }
            guard let color else { return nil }
            let column = index % PetSkin.columns
            return PetSkin.Block(row: index / PetSkin.columns, columns: column..<(column + 1), color: color)
        }
    }

    /// Snaps to device pixels so blocks keep hard edges on 1x and 2x displays.
    private func rect(_ block: PetSkin.Block) -> CGRect {
        func snap(_ index: Int) -> CGFloat {
            ((edge + CGFloat(index) * pixel) * displayScale).rounded() / displayScale
        }
        let left = snap(block.columns.lowerBound), top = snap(block.row)
        return CGRect(x: left, y: top,
                      width: snap(block.columns.upperBound) - left, height: snap(block.row + 1) - top)
    }
}

/// Plays the change whenever the pet is swapped.
struct MorphingPet: View {
    let skin: PetSkin
    var pixel: CGFloat = 3.5
    var edge: CGFloat = 1
    var pose = PetPose()
    @State private var previous: PetSkin?
    @State private var step = 0
    @State private var player: Task<Void, Never>?

    var body: some View {
        PixelPet(skin: skin, pixel: pixel, edge: edge, pose: pose, morph: previous.map { ($0, step) })
            .onChange(of: skin.id) { [skin] _ in
                player?.cancel()
                previous = skin
                step = 0
                player = Task { @MainActor in
                    for next in 1...PixelPet.morphSteps {
                        try? await Task.sleep(nanoseconds: 45_000_000)
                        if Task.isCancelled { return }
                        step = next
                    }
                    previous = nil
                }
            }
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

/// A numbered circle with an ink outline and a hard offset shadow.
struct CountBadge: View {
    let count: Int
    let color: Color
    let label: String
    let diameter: CGFloat

    var body: some View {
        Text(count > 9 ? "9+" : "\(count)")
            .font(.system(size: diameter * 0.46, weight: .semibold))
            .foregroundStyle(PetSkin.ink)
            .frame(width: diameter, height: diameter)
            .background { Circle().inset(by: 0.6).fill(color) }
            .overlay { Circle().strokeBorder(PetSkin.ink, lineWidth: 1.25) }
            .background { disc }
            .background { disc.offset(Self.shadowOffset) }
            .background { lightEdge }
            .background { lightEdge.offset(Self.shadowOffset) }
            .help("\(label)：\(count)")
    }

    private static let shadowOffset = CGSize(width: 1, height: 1.5)
    private var disc: some View { Circle().fill(PetSkin.ink) }
    private var lightEdge: some View { Circle().fill(PixelPet.edgeColor).padding(-1) }
}
