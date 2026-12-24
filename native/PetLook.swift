import Foundation

/// The chosen pet and panel theme, remembered between launches.
@MainActor
final class PetLook: ObservableObject {
    @Published var skin: PetSkin {
        didSet { UserDefaults.standard.set(skin.id, forKey: Self.skinKey) }
    }
    @Published var theme: PixelTheme {
        didSet { UserDefaults.standard.set(theme.id, forKey: Self.themeKey) }
    }

    private static let skinKey = "petSkin"
    private static let themeKey = "panelTheme"

    init() {
        let defaults = UserDefaults.standard
        skin = PetSkin.all.first { $0.id == defaults.string(forKey: Self.skinKey) } ?? PetSkin.all[0]
        theme = PixelTheme.all.first { $0.id == defaults.string(forKey: Self.themeKey) } ?? PixelTheme.all[0]
    }
}
