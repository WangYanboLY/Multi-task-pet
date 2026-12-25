import AppKit
import ImageIO
import SwiftUI

/// A new answer briefly overrides the current task activity.
enum TaskIcon: String {
    case active, attention, answers, quiet
    /// A selectable default with no associated task event.
    case chestnut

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
    let isOtto: Bool
    let options: [TaskIcon]
    private let quiet: NSImage
    private let stills: [TaskIcon: NSImage]
    private let animations: [TaskIcon: Clip]

    /// Keep the longer idle GIF unopened until a visible view requests playback.
    private final class Clip {
        let url: URL
        init(_ folder: URL, _ icon: TaskIcon) {
            url = folder.appendingPathComponent(icon.rawValue + ".gif")
        }

        lazy var image: NSImage? = {
            guard let image = NSImage(contentsOf: url),
                  let bitmap = image.representations.first as? NSBitmapImageRep,
                  let count = bitmap.value(forProperty: .frameCount) as? Int, count > 1,
                  bitmap.cgImage != nil else { return nil }
            return image
        }()

        var firstFrame: NSImage? {
            guard let image, let bitmap = image.representations.first as? NSBitmapImageRep,
                  let first = bitmap.cgImage else { return nil }
            return NSImage(cgImage: first, size: image.size)
        }
    }

    init?(folder: URL, bounds: [String: [Int]]?, isOtto: Bool = false) {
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
        guard let answers = load(.answers), let quiet = load(.quiet) else { return nil }
        self.isOtto = isOtto
        self.quiet = quiet
        var stills: [TaskIcon: NSImage] = [.quiet: quiet, .answers: answers]

        if isOtto {
            // Working and waiting share one image, so the GIF keeps its frame cursor.
            guard let attention = load(.attention) else { return nil }
            stills[.attention] = attention
            stills[.active] = quiet
            stills[.chestnut] = load(.chestnut)
            options = [.quiet, .answers, .attention, .chestnut].filter { stills[$0] != nil }
            let idle = Clip(folder, .quiet)
            animations = [.active: idle, .quiet: idle]
        } else {
            // Keep a separate still for each GIF, even after playback has advanced.
            guard let fallback = load(.active) else { return nil }
            let working = Clip(folder, .active), waiting = Clip(folder, .attention)
            stills[.active] = working.firstFrame ?? fallback
            stills[.attention] = waiting.firstFrame ?? fallback
            options = [.active, .attention, .answers, .quiet]
            animations = [.active: working, .attention: waiting, .answers: Clip(folder, .answers)]
        }
        self.stills = stills
    }

    func animation(for icon: TaskIcon) -> NSImage? { animations[icon]?.image }

    subscript(icon: TaskIcon) -> NSImage { stills[icon] ?? quiet }
}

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
                    return TaskIcons(folder: path, bounds: pet.iconBounds, isOtto: theme.id == "otto")
                        .map { Pet(id: pet.id, name: pet.name, art: .status($0)) }
                }
                return PetPictures(folder: path)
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
