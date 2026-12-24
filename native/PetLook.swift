import Foundation

/// The chosen theme and the pet chosen within each theme, remembered between launches.
@MainActor
final class PetLook: ObservableObject {
    @Published private(set) var themes: [PanelTheme]
    @Published private(set) var theme: PanelTheme
    @Published private(set) var pet: Pet

    private static let themeKey = "theme"
    private static let petsKey = "petByTheme"
    private let defaults = UserDefaults.standard

    init() {
        let themes = PanelTheme.all()
        let theme = themes.first { $0.id == UserDefaults.standard.string(forKey: Self.themeKey) } ?? themes[0]
        self.themes = themes
        self.theme = theme
        pet = Self.pet(in: theme)
    }

    func choose(_ theme: PanelTheme) {
        self.theme = theme
        pet = Self.pet(in: theme)
        defaults.set(theme.id, forKey: Self.themeKey)
    }

    func choose(_ pet: Pet) {
        self.pet = pet
        var chosen = defaults.dictionary(forKey: Self.petsKey) ?? [:]
        chosen[theme.id] = pet.id
        defaults.set(chosen, forKey: Self.petsKey)
    }

    /// Picks up picture themes added while the app is running.
    func reloadThemes() {
        themes = PanelTheme.all()
        theme = themes.first { $0.id == theme.id } ?? themes[0]
        pet = Self.pet(in: theme)
    }

    private static func pet(in theme: PanelTheme) -> Pet {
        let chosen = UserDefaults.standard.dictionary(forKey: petsKey)?[theme.id] as? String
        return theme.pets.first { $0.id == chosen } ?? theme.pets[0]
    }
}
