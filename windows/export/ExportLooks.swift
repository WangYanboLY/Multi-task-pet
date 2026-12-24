import AppKit
import SwiftUI

/// Writes the Mac app's themes and pets as plain files, so the Windows app shows exactly
/// the same ones. Pixel pets become blocks of color, every other pet becomes pictures.
@main
private struct ExportLooks {
    /// Pictures are drawn this many times larger than a pet on screen.
    private static let scale: CGFloat = 4

    @MainActor
    static func main() throws {
        let output = URL(fileURLWithPath: CommandLine.arguments[1], isDirectory: true)
        var themes: [[String: Any]] = []
        for theme in [PanelTheme.pixel, PanelTheme.line] {
            let folder = output.appendingPathComponent(theme.id)
            try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
            themes.append([
                "id": theme.id, "name": theme.name, "style": theme.style.rawValue, "colors": colors(theme.colors),
                "pets": try theme.pets.map { try export($0, to: folder) }
            ])
        }
        let data = try JSONSerialization.data(withJSONObject: ["themes": themes], options: [.sortedKeys, .withoutEscapingSlashes])
        try data.write(to: output.appendingPathComponent("looks.json"))
    }

    @MainActor
    private static func export(_ pet: Pet, to folder: URL) throws -> [String: Any] {
        var entry: [String: Any] = ["id": pet.id, "name": pet.name]
        switch pet.art {
        case .pixel(let skin):
            entry["pixels"] = ["awake": blocks(skin.awake), "asleep": blocks(skin.asleep), "bend": skin.bend] as [String: Any]
        case .line(let drawn):
            for take in 0..<3 {
                for closed in [false, true] {
                    let picture = Canvas { context, _ in
                        context.translateBy(x: 3, y: 3)
                        for pass in [LineBrush.Pass.edge, .paint] {
                            var brush = LineBrush(context, pass, take: take, eyesClosed: closed)
                            drawn.draw(&brush)
                        }
                    }
                    let name = "\(pet.id)-\(closed ? "closed" : "open")-\(take).png"
                    try png(picture.frame(width: 120, height: 90)).write(to: folder.appendingPathComponent(name))
                }
            }
            entry["takes"] = 3
        case .pictures:
            fatalError("Picture themes are the user's own files and are not exported")
        }
        return entry
    }

    private static func blocks(_ blocks: [PetSkin.Block]) -> [[Any]] {
        blocks.map { [$0.row, $0.columns.lowerBound, $0.columns.upperBound, hex($0.color)] }
    }

    private static func colors(_ colors: PanelTheme.Colors) -> [String: String] {
        Dictionary(uniqueKeysWithValues: Mirror(reflecting: colors).children.map { ($0.label!, hex($0.value as! Color)) })
    }

    private static func hex(_ color: Color) -> String {
        let color = NSColor(color).usingColorSpace(.sRGB)!
        return String(format: "#%02X%02X%02X", Int((color.redComponent * 255).rounded()),
                      Int((color.greenComponent * 255).rounded()), Int((color.blueComponent * 255).rounded()))
    }

    @MainActor
    private static func png(_ view: some View) throws -> Data {
        let renderer = ImageRenderer(content: view)
        renderer.scale = scale
        renderer.colorMode = .nonLinear
        let image = NSBitmapImageRep(cgImage: renderer.cgImage!)
        return image.representation(using: .png, properties: [:])!
    }
}
