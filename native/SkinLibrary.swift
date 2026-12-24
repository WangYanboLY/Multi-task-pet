import AppKit
import SwiftUI

/// Transparent pictures of one pet, one per pose. Only `idle` is required.
struct PetPictures {
    private let files: [String: URL]
    private static let loaded = NSCache<NSURL, NSImage>()

    init?(folder: URL) {
        files = Dictionary(uniqueKeysWithValues: ["idle", "blink", "sleep", "hop"].compactMap { name in
            let file = folder.appendingPathComponent(name + ".png")
            return FileManager.default.fileExists(atPath: file.path) ? (name, file) : nil
        })
        if files["idle"] == nil { return nil }
    }

    func image(for pose: PetPose) -> NSImage {
        let wanted = pose.asleep ? ["sleep", "blink"] : (pose.happy ? ["hop"] : (pose.eyesClosed ? ["blink"] : []))
        let file = (wanted + ["idle"]).lazy.compactMap { files[$0] }.first!
        if let image = Self.loaded.object(forKey: file as NSURL) { return image }
        let image = NSImage(contentsOf: file) ?? NSImage()
        Self.loaded.setObject(image, forKey: file as NSURL)
        return image
    }
}

/// Themes made of pictures: the ones in `skins`, shared with the other platforms,
/// then any the user has put in `~/.agent-pet/skins/<theme>/<pet>/idle.png`.
enum SkinLibrary {
    private struct Manifest: Decodable {
        struct Entry: Decodable {
            let id: String
            let name: String
        }
        struct Theme: Decodable {
            let id: String
            let name: String
            let hidden: Bool?
            let shape: PanelTheme.Style
            let colors: PanelTheme.Colors
            let pets: [Entry]
        }
        let customColors: PanelTheme.Colors?
        let themes: [Theme]
    }

    private static let manifest: Manifest? = {
        guard let folder = Bundle.main.resourceURL?.appendingPathComponent("skins"),
              let data = try? Data(contentsOf: folder.appendingPathComponent("skins.json")) else { return nil }
        return try? JSONDecoder().decode(Manifest.self, from: data)
    }()

    static let bundled: [PanelTheme] = {
        guard let folder = Bundle.main.resourceURL?.appendingPathComponent("skins"), let manifest else { return [] }
        return manifest.themes.compactMap { theme in
            guard theme.hidden != true else { return nil }
            let pets = theme.pets.compactMap { pet in
                PetPictures(folder: folder.appendingPathComponent(theme.id).appendingPathComponent(pet.id))
                    .map { Pet(id: pet.id, name: pet.name, art: .pictures($0)) }
            }
            return pets.isEmpty ? nil : PanelTheme(id: theme.id, name: theme.name, style: theme.shape, colors: theme.colors, pets: pets)
        }
    }()

    static func added() -> [PanelTheme] {
        let folder = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".agent-pet/skins")
        return subfolders(of: folder).compactMap { theme in
            let pets = subfolders(of: theme).prefix(9).compactMap { pet in
                PetPictures(folder: pet).map {
                    Pet(id: theme.lastPathComponent + "/" + pet.lastPathComponent, name: pet.lastPathComponent, art: .pictures($0))
                }
            }
            guard !pets.isEmpty else { return nil }
            return PanelTheme(id: "pictures/" + theme.lastPathComponent, name: theme.lastPathComponent,
                              style: .honey, colors: manifest?.customColors ?? bundled.first?.colors ?? PanelTheme.pixel.colors, pets: pets)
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
