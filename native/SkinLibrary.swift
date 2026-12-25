import AppKit
import ImageIO
import SwiftUI

/// A new answer briefly overrides the current task activity.
enum TaskIcon: String {
    case active, attention, answers, quiet

    static func current(running: Int, answers: Int, attention: Int, showingNewAnswer: Bool = false) -> Self {
        if showingNewAnswer && answers > 0 { return .answers }
        if attention > 0 { return .attention }
        return running > 0 ? .active : .quiet
    }
}

extension Overview {
    var taskIcon: TaskIcon {
        .current(running: count(.running), answers: count(.answers), attention: count(.attention),
                 showingNewAnswer: showingNewAnswer)
    }
}

struct TaskIcons {
    private let active, attention, answers, quiet: NSImage
    private let animations: [TaskIcon: NSImage]

    init?(folder: URL, bounds: [String: [Int]]?) {
        func load(_ icon: TaskIcon) -> NSImage? {
            let url = folder.appendingPathComponent(icon.rawValue + ".png")
            guard let source = CGImageSourceCreateWithURL(url as CFURL, nil),
                  CGImageSourceGetCount(source) == 1,
                  var image = CGImageSourceCreateImageAtIndex(source, 0, nil) else { return nil }
            // Bounds are top-left pixel coordinates, regardless of image DPI.
            if let rect = bounds?[icon.rawValue] {
                guard rect.count == 4, rect[2] > 0, rect[3] > 0 else { return nil }
                let area = CGRect(x: rect[0], y: rect[1], width: rect[2], height: rect[3])
                guard CGRect(x: 0, y: 0, width: image.width, height: image.height).contains(area),
                      let icon = image.cropping(to: area) else { return nil }
                image = icon
            }
            return NSImage(cgImage: image, size: NSSize(width: image.width, height: image.height))
        }
        guard let fallback = load(.active), let answers = load(.answers), let quiet = load(.quiet) else { return nil }
        self.answers = answers
        self.quiet = quiet

        // A GIF owns its full canvas. Keep its first frame separate so Reduce Motion
        // still distinguishes running from attention, even after a player has advanced.
        var clips: [TaskIcon: NSImage] = [:]
        func loadClip(_ icon: TaskIcon) -> NSImage? {
            let url = folder.appendingPathComponent(icon.rawValue + ".gif")
            guard let image = NSImage(contentsOf: url),
                  let bitmap = image.representations.first as? NSBitmapImageRep,
                  let count = bitmap.value(forProperty: .frameCount) as? Int, count > 1,
                  let first = bitmap.cgImage else { return nil }
            clips[icon] = image
            return NSImage(cgImage: first, size: image.size)
        }
        active = loadClip(.active) ?? fallback
        attention = loadClip(.attention) ?? fallback
        _ = loadClip(.answers)
        animations = clips
    }

    func animation(for icon: TaskIcon) -> NSImage? { animations[icon] }

    subscript(icon: TaskIcon) -> NSImage {
        switch icon {
        case .active: return active
        case .attention: return attention
        case .answers: return answers
        case .quiet: return quiet
        }
    }
}

/// Transparent pictures of one pet, one per pose. Only `idle` is required.
struct PetPictures {
    private let files: [String: URL]
    private static let loaded = NSCache<NSURL, NSImage>()

    let isSticker: Bool
    let circular: Bool
    private let clipURL: URL?

    init?(folder: URL, isSticker: Bool = false, circular: Bool = false) {
        self.isSticker = isSticker
        self.circular = circular
        let gif = folder.appendingPathComponent("idle.gif")
        clipURL = isSticker && FileManager.default.fileExists(atPath: gif.path) ? gif : nil
        files = Dictionary(uniqueKeysWithValues: ["idle", "blink", "sleep", "hop"].compactMap { name in
            let file = folder.appendingPathComponent(name + ".png")
            return FileManager.default.fileExists(atPath: file.path) ? (name, file) : nil
        })
        if files["idle"] == nil { return nil }
    }

    // Only decode the bundled sticker when visible and motion is enabled.
    var clip: NSImage? {
        guard let url = clipURL else { return nil }
        if let image = Self.loaded.object(forKey: url as NSURL) { return image }
        guard let image = NSImage(contentsOf: url),
              let rep = image.representations.first as? NSBitmapImageRep,
              let frames = rep.value(forProperty: .frameCount) as? Int, frames > 1 else { return nil }
        Self.loaded.setObject(image, forKey: url as NSURL, cost: Int(image.size.width * image.size.height) * 4 * frames)
        return image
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
            let statusIcons: Bool?
            let iconBounds: [String: [Int]]?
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
            let pets = theme.pets.compactMap { pet -> Pet? in
                let path = folder.appendingPathComponent(theme.id).appendingPathComponent(pet.id)
                if pet.statusIcons == true {
                    return TaskIcons(folder: path, bounds: pet.iconBounds)
                        .map { Pet(id: pet.id, name: pet.name, art: .status($0)) }
                }
                return PetPictures(folder: path, isSticker: theme.id == "otto",
                                   circular: theme.id == "otto" && pet.id == "log")
                    .map { Pet(id: pet.id, name: pet.name, art: .pictures($0)) }
            }
            return pets.isEmpty ? nil : PanelTheme(id: theme.id, name: theme.name, style: theme.shape, colors: theme.colors, pets: pets)
        }
    }()

    private static let custom = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".agent-pet/skins")
    private static let legacyName = "奶龙"

    /// Leave local files in place and keep customized variants available.
    static func currentID(_ id: String?) -> String? {
        guard id == "pictures/" + legacyName, bundled.contains(where: { $0.id == "nai" }) else { return id }
        let folders = subfolders(of: custom.appendingPathComponent(legacyName))
        let names: Set<String> = ["原版奶龙", "哈哈大笑的奶龙", "奶蛋"]
        return Set(folders.map(\.lastPathComponent)) == names ? "nai" : id
    }

    static func added() -> [PanelTheme] {
        return subfolders(of: custom).compactMap { theme in
            let id = "pictures/" + theme.lastPathComponent
            guard currentID(id) == id else { return nil }
            let pets = subfolders(of: theme).prefix(9).compactMap { pet in
                PetPictures(folder: pet).map {
                    Pet(id: theme.lastPathComponent + "/" + pet.lastPathComponent, name: pet.lastPathComponent, art: .pictures($0))
                }
            }
            guard !pets.isEmpty else { return nil }
            return PanelTheme(id: id, name: theme.lastPathComponent,
                              style: .honey, colors: manifest?.customColors ?? bundled.first?.colors ?? PanelTheme.pixel.colors, pets: pets)
        }
    }

    private static func subfolders(of url: URL) -> [URL] {
        // Some redirected home directories mark every descendant as hidden.
        let contents = (try? FileManager.default.contentsOfDirectory(at: url, includingPropertiesForKeys: [.isDirectoryKey])) ?? []
        return contents
            .filter { !$0.lastPathComponent.hasPrefix(".") && (try? $0.resourceValues(forKeys: [.isDirectoryKey]))?.isDirectory == true }
            .sorted { $0.lastPathComponent.localizedStandardCompare($1.lastPathComponent) == .orderedAscending }
    }
}
