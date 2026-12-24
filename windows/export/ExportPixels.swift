import AppKit
import SwiftUI

/// Writes the Mac app's pixel theme as JSON, so the Windows app shows exactly the same pets.
/// The other themes are pictures in `skins/`, which both apps read directly.
@main
private struct ExportPixels {
    static func main() throws {
        let theme = PanelTheme.pixel
        let pets: [[String: Any]] = theme.pets.compactMap { pet in
            guard case .pixel(let skin) = pet.art else { return nil }
            return ["id": pet.id, "name": pet.name, "awake": blocks(skin.awake), "asleep": blocks(skin.asleep), "bend": skin.bend]
        }
        let colors = Dictionary(uniqueKeysWithValues: Mirror(reflecting: theme.colors).children.map { ($0.label!, hex($0.value as! Color)) })
        let entry: [String: Any] = ["id": theme.id, "name": theme.name, "shape": "pixel", "colors": colors, "pets": pets]
        let data = try JSONSerialization.data(withJSONObject: ["themes": [entry]], options: [.sortedKeys])
        try data.write(to: URL(fileURLWithPath: CommandLine.arguments[1]))
    }

    /// Row, first column, end column, color.
    private static func blocks(_ blocks: [PetSkin.Block]) -> [[String]] {
        blocks.map { ["\($0.row)", "\($0.columns.lowerBound)", "\($0.columns.upperBound)", hex($0.color)] }
    }

    private static func hex(_ color: Color) -> String {
        let color = NSColor(color).usingColorSpace(.sRGB)!
        return String(format: "#%02X%02X%02X", Int((color.redComponent * 255).rounded()),
                      Int((color.greenComponent * 255).rounded()), Int((color.blueComponent * 255).rounded()))
    }
}
