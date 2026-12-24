using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgentPet;

/// <summary>How a theme draws its boxes, buttons and text.</summary>
enum Shape { Pixel, Ink, Pencil, Jade, Tech }

sealed class Palette
{
    public Color Desk, Paper, Card, Ink, Muted, Running, Answers, Attention, LaneInk;
}

/// <summary>A drawing style for the panel together with the pets that belong to it.</summary>
sealed class Theme
{
    public string Id = "", Name = "";
    public Shape Shape;
    public Palette Colors = new();
    public IReadOnlyList<Pet> Pets = [];

    public bool IsPixel => Shape == Shape.Pixel;

    public Color Of(Lane lane) => lane switch
    {
        Lane.Running => Colors.Running,
        Lane.Answers => Colors.Answers,
        _ => Colors.Attention
    };
}

abstract class Pet
{
    public string Id = "", Name = "";
}

/// <summary>A pet made of colored blocks on a 32 x 23 grid.</summary>
sealed class PixelPet : Pet
{
    public const int Columns = 32, Rows = 23;

    public readonly record struct Block(int Row, int Start, int End, Color Color);

    public IReadOnlyList<Block> Awake = [], Asleep = [];
    /// <summary>The row that folds away when the pet breathes out.</summary>
    public int Bend;

    /// <summary>Row by row, for turning one pet into another.</summary>
    public Color?[] Cells
    {
        get
        {
            var cells = new Color?[Columns * Rows];
            foreach (var block in Awake)
                for (var column = block.Start; column < block.End; column++) cells[block.Row * Columns + column] = block.Color;
            return cells;
        }
    }
}

/// <summary>A pet made of transparent pictures that share one canvas. Only <c>idle</c> is required.</summary>
sealed class PicturePet : Pet
{
    readonly Func<string, BitmapSource?> open;
    readonly Dictionary<string, BitmapSource?> pictures = [];

    public PicturePet(Func<string, BitmapSource?> open) => this.open = open;

    public BitmapSource? For(Pose pose) =>
        pose.Asleep ? Picture("sleep") ?? Picture("blink") ?? Picture("idle")
        : pose.Lift > 0 || pose.Happy ? Picture("hop") ?? Picture("idle")
        : pose.EyesClosed ? Picture("blink") ?? Picture("idle")
        : Picture("idle");

    BitmapSource? Picture(string name)
    {
        if (!pictures.TryGetValue(name, out var picture)) pictures[name] = picture = open(name);
        return picture;
    }
}

/// <summary>The themes that come with the app, then the ones the user has added as pictures.</summary>
static class Themes
{
    [DataContract]
    sealed class File
    {
        [DataMember(Name = "themes", IsRequired = true)] public List<ThemeEntry> Themes = [];
    }

    [DataContract]
    sealed class ThemeEntry
    {
        [DataMember(Name = "id", IsRequired = true)] public string Id = "";
        [DataMember(Name = "name", IsRequired = true)] public string Name = "";
        [DataMember(Name = "shape", IsRequired = true)] public string Shape = "";
        [DataMember(Name = "colors", IsRequired = true)] public Dictionary<string, string> Colors = [];
        [DataMember(Name = "pets", IsRequired = true)] public List<PetEntry> Pets = [];
    }

    [DataContract]
    sealed class PetEntry
    {
        [DataMember(Name = "id", IsRequired = true)] public string Id = "";
        [DataMember(Name = "name", IsRequired = true)] public string Name = "";
        [DataMember(Name = "awake")] public List<List<string>>? Awake;
        [DataMember(Name = "asleep")] public List<List<string>>? Asleep;
        [DataMember(Name = "bend")] public int Bend;
    }

    static readonly string Shipped = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "skins");

    public static List<Theme> All()
    {
        var themes = Read(Path.Combine(Shipped, "pixel.json")).Concat(Read(Path.Combine(Shipped, "skins.json"))).ToList();
        var line = themes.FirstOrDefault(theme => theme.Shape == Shape.Ink) ?? themes[0];
        themes.AddRange(Added(Storage.PathOf("skins"), line));
        return themes;
    }

    static IEnumerable<Theme> Read(string path)
    {
        foreach (var entry in Storage.Read<File>(path)?.Themes ?? [])
        {
            var folder = Path.Combine(Shipped, entry.Id);
            yield return new Theme
            {
                Id = entry.Id, Name = entry.Name, Colors = Colors(entry.Colors),
                Shape = Enum.TryParse<Shape>(entry.Shape, true, out var shape) ? shape : Shape.Ink,
                Pets = entry.Pets.Select(pet => pet.Awake is { } awake
                    ? new PixelPet { Id = pet.Id, Name = pet.Name, Awake = Blocks(awake), Asleep = Blocks(pet.Asleep ?? awake), Bend = pet.Bend }
                    : (Pet)new PicturePet(name => Open(Path.Combine(folder, pet.Id, name + ".png"))) { Id = pet.Id, Name = pet.Name }).ToList()
            };
        }
    }

    /// <summary>The user's own themes: <c>.agent-pet\skins\theme\pet\idle.png</c>.</summary>
    static IEnumerable<Theme> Added(string folder, Theme style) =>
        from theme in Folders(folder)
        let pets = (from pet in Folders(theme)
                    where System.IO.File.Exists(Path.Combine(pet, "idle.png"))
                    select (Pet)new PicturePet(name => Open(Path.Combine(pet, name + ".png"))) { Id = Path.GetFileName(pet), Name = Path.GetFileName(pet) }).ToList()
        where pets.Count > 0
        select new Theme { Id = "pictures/" + Path.GetFileName(theme), Name = Path.GetFileName(theme), Shape = style.Shape, Colors = style.Colors, Pets = pets };

    static IEnumerable<string> Folders(string path) => Directory.Exists(path)
        ? Directory.GetDirectories(path).Where(folder => !Path.GetFileName(folder).StartsWith(".")).OrderBy(folder => folder, StringComparer.CurrentCultureIgnoreCase)
        : [];

    static List<PixelPet.Block> Blocks(List<List<string>> rows) =>
        rows.Select(row => new PixelPet.Block(int.Parse(row[0]), int.Parse(row[1]), int.Parse(row[2]), Parse(row[3]))).ToList();

    static Palette Colors(Dictionary<string, string> colors) => new()
    {
        Desk = Parse(colors["desk"]), Paper = Parse(colors["paper"]), Card = Parse(colors["card"]), Ink = Parse(colors["ink"]),
        Muted = Parse(colors["muted"]), Running = Parse(colors["running"]), Answers = Parse(colors["answers"]),
        Attention = Parse(colors["attention"]), LaneInk = Parse(colors["laneInk"])
    };

    static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    static BitmapSource? Open(string path)
    {
        if (!System.IO.File.Exists(path)) return null;
        var picture = new BitmapImage();
        picture.BeginInit();
        picture.CacheOption = BitmapCacheOption.OnLoad;
        picture.UriSource = new Uri(path);
        picture.EndInit();
        picture.Freeze();
        return picture;
    }
}

/// <summary>The chosen theme and the pet chosen within each theme, remembered between launches.</summary>
sealed class Look
{
    [DataContract]
    sealed class Saved
    {
        [DataMember(Name = "theme")] public string? Theme;
        [DataMember(Name = "pets")] public Dictionary<string, string>? Pets;
    }

    readonly string path = Storage.PathOf("look.json");
    readonly Dictionary<string, string> chosen;

    public Look()
    {
        Saved? saved = null;
        try { saved = Storage.Read<Saved>(path); }
        catch (Exception error) when (error is IOException or SerializationException or UnauthorizedAccessException) { }
        chosen = saved?.Pets ?? [];
        Themes = AgentPet.Themes.All();
        Theme = Themes.FirstOrDefault(theme => theme.Id == saved?.Theme) ?? Themes[0];
        Pet = ChosenPet(Theme);
    }

    public event Action? Changed;

    public List<Theme> Themes { get; private set; }
    public Theme Theme { get; private set; }
    public Pet Pet { get; private set; }

    public void Choose(Theme theme)
    {
        Theme = theme;
        Pet = ChosenPet(theme);
        Save();
    }

    public void Choose(Pet pet)
    {
        Pet = pet;
        chosen[Theme.Id] = pet.Id;
        Save();
    }

    /// <summary>Picks up picture themes added while the app is running.</summary>
    public void Refresh()
    {
        Themes = AgentPet.Themes.All();
        Theme = Themes.FirstOrDefault(theme => theme.Id == Theme.Id) ?? Themes[0];
        Pet = ChosenPet(Theme);
        Changed?.Invoke();
    }

    Pet ChosenPet(Theme theme) => theme.Pets.FirstOrDefault(pet => chosen.TryGetValue(theme.Id, out var id) && pet.Id == id) ?? theme.Pets[0];

    void Save()
    {
        try { Storage.Write(path, new Saved { Theme = Theme.Id, Pets = chosen }); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        Changed?.Invoke();
    }
}
