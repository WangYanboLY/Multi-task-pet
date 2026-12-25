using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace AgentPet;

/// <summary>How a theme draws its boxes, buttons and text.</summary>
enum Shape { Pixel, Ink, Pencil, Honey, Jade, Tech }

sealed record Palette
{
    public Color Desk, Paper, Card, Ink, Muted, Running, Answers, Attention, LaneInk;
}

sealed record PetFrame(Color Desk, Color Accent, string Motif, string[]? Glyph);

/// <summary>A drawing style for the panel together with the pets that belong to it.</summary>
sealed class Theme
{
    public string Id = "", Name = "";
    public Shape Shape;
    public Palette Colors = new();
    public IReadOnlyList<Pet> Pets = [];

    public PetFrame? Frame { get; private set; }

    /// <summary>Both windows get the same frame without recoloring the shared theme or its task lanes.</summary>
    public Theme For(Pet pet)
    {
        if (pet.Frame is not { } frame || !Pets.Contains(pet)) return this;
        var panel = (Theme)MemberwiseClone();
        panel.Frame = frame;
        panel.Colors = Colors with { Desk = frame.Desk };
        return panel;
    }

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
    public PetFrame? Frame;
    public string Id = "", Name = "";
}

enum TaskIcon { Active, Attention, Answers, Quiet, Chestnut }

/// <summary>The picker and desktop reuse each bundled file's frozen frames.</summary>
sealed class StatusPet(BitmapSource active, BitmapSource answers, BitmapSource quiet, string? answerGif = null,
    string? activeGif = null, string? attentionGif = null, BitmapSource? attentionStill = null,
    string? quietGif = null, string? answerSound = null, BitmapSource? chestnut = null) : Pet
{
    static IReadOnlyList<TaskIcon> Options(bool otto, bool hasChestnut)
    {
        if (!otto) return [TaskIcon.Active, TaskIcon.Attention, TaskIcon.Answers, TaskIcon.Quiet];
        return hasChestnut ? [TaskIcon.Quiet, TaskIcon.Answers, TaskIcon.Attention, TaskIcon.Chestnut]
            : [TaskIcon.Quiet, TaskIcon.Answers, TaskIcon.Attention];
    }

    static Lazy<ObjectAnimationUsingKeyFrames?> Gif(string? path, bool indexed = false) =>
        new(() => path == null ? null : AnswerGif.Load(path, indexed));
    readonly Lazy<ObjectAnimationUsingKeyFrames?> work = Gif(activeGif), request = Gif(attentionGif), reply = Gif(answerGif),
        normal = Gif(quietGif, indexed: true);
    WeakReference<AnimationClock>? playback;
    TaskIcon playing;
    TimeSpan startedAt;
    public BitmapSource ActiveFallback { get; } = active;
    public BitmapSource Active => work.Value?.KeyFrames[0].Value as BitmapSource ?? ActiveFallback;
    public BitmapSource Answers { get; } = answers;
    public BitmapSource Quiet { get; } = quiet;
    readonly BitmapSource? attentionPicture = attentionStill;
    public BitmapSource Attention => attentionPicture ?? request.Value?.KeyFrames[0].Value as BitmapSource ?? ActiveFallback;
    public bool IsOtto => attentionPicture != null;
    public BitmapSource Chestnut { get; } = chestnut ?? quiet;
    public IReadOnlyList<TaskIcon> Choices { get; } = Options(attentionStill != null, chestnut != null);
    // No choice yet and an explicit egg share a thumbnail, but only the former types during work.
    TaskIcon? chosenIcon;
    public bool HasExplicitDefault => chosenIcon.HasValue;
    public TaskIcon DefaultIcon => chosenIcon ?? TaskIcon.Quiet;
    public string? AnswerSound { get; } = answerSound;
    public bool Round(TaskIcon state) => IsOtto && state == TaskIcon.Attention;
    public bool ShowIdleHint(TaskIcon state) => !IsOtto && state == TaskIcon.Quiet;

    public bool ChooseDefault(TaskIcon state)
    {
        if (chosenIcon == state || !Choices.Contains(state)) return false;
        chosenIcon = state;
        return true;
    }

    public void ResetDefault() => chosenIcon = null;

    public BitmapSource Still(TaskIcon state) => state switch
    {
        TaskIcon.Answers => Answers, TaskIcon.Attention => Attention, TaskIcon.Active => Active,
        TaskIcon.Chestnut => Chestnut, _ => Quiet
    };

    public ObjectAnimationUsingKeyFrames? Animation(TaskIcon state, bool allowMotion) => !allowMotion ? null : state switch
    {
        TaskIcon.Answers => reply.Value, TaskIcon.Attention => request.Value, TaskIcon.Active => work.Value,
        TaskIcon.Quiet => normal.Value, _ => null
    };

    public ObjectAnimationUsingKeyFrames? AnswerAnimation(bool reacting, bool allowMotion) =>
        Animation(TaskIcon.Answers, reacting && allowMotion);

    // Keep the desktop clock through a refresh. If it was hidden, rejoin the original deadline.
    public AnimationClock? ClockFor(TaskIcon state, AnswerReaction reaction)
    {
        // A chosen laugh can play continuously, independent of the three-second notification.
        var timed = state == TaskIcon.Answers && DefaultIcon != TaskIcon.Answers;
        if (timed && !reaction.Active) return null;
        var gif = Animation(state, SystemParameters.ClientAreaAnimation);
        if (gif == null) return null;
        if (playing == state && (!timed || startedAt == reaction.StartedAt)
            && playback != null && playback.TryGetTarget(out var current))
        {
            startedAt = reaction.StartedAt;
            return current;
        }
        var clock = gif.CreateClock();
        if (timed) clock.Controller?.SeekAlignedToLastTick(reaction.Elapsed, TimeSeekOrigin.BeginTime);
        playing = state;
        startedAt = reaction.StartedAt;
        playback = new WeakReference<AnimationClock>(clock);
        return clock;
    }

    TaskIcon State(int running, int attention, bool reacting)
    {
        if (reacting) return TaskIcon.Answers;
        if (attention > 0) return TaskIcon.Attention;
        return chosenIcon ?? (running > 0 && !IsOtto ? TaskIcon.Active : TaskIcon.Quiet);
    }

    public TaskIcon State(Overview overview, bool reacting) =>
        State(overview.Count(Lane.Running), overview.Count(Lane.Attention), reacting && overview.Count(Lane.Answers) > 0);

    public BitmapSource Select(Overview overview, bool reacting) => Still(State(overview, reacting));
    public BitmapSource Select(int running, int attention, bool reacting) => Still(State(running, attention, reacting));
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
    /// <summary>How far the rim reaches beyond the picture, in the picture's own pixels.</summary>
    public const int Rim = 5;

    readonly Func<string, BitmapSource?> open;
    readonly Dictionary<string, BitmapSource?> pictures = [];
    readonly Dictionary<BitmapSource, BitmapSource> rimmed = [];

    public PicturePet(Func<string, BitmapSource?> open) => this.open = open;

    /// <summary>The picture with a thin pale rim, which keeps dark drawings visible on a dark desktop.</summary>
    public BitmapSource? RimmedFor(Pose pose)
    {
        if (For(pose) is not { } picture) return null;
        return rimmed.TryGetValue(picture, out var ready) ? ready : rimmed[picture] = AddRim(picture);
    }

    static BitmapSource AddRim(BitmapSource picture)
    {
        int width = picture.PixelWidth, height = picture.PixelHeight, wide = width + 2 * Rim, tall = height + 2 * Rim;
        var pixels = new byte[width * height * 4];
        new FormatConvertedBitmap(picture, PixelFormats.Pbgra32, null, 0).CopyPixels(pixels, width * 4, 0);
        int Alpha(int x, int y) => x < 0 || y < 0 || x >= width || y >= height ? 0 : pixels[(y * width + x) * 4 + 3];

        var rim = new double[wide * tall];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var alpha = Alpha(x, y);
                if (alpha == 0 || Math.Min(Math.Min(Alpha(x - 1, y), Alpha(x + 1, y)), Math.Min(Alpha(x, y - 1), Alpha(x, y + 1))) == 255) continue;
                // Every point of the edge leaves a round dab.
                for (var dy = -Rim; dy <= Rim; dy++)
                    for (var dx = -Rim; dx <= Rim; dx++)
                    {
                        var strength = Math.Min(1, Rim + 0.5 - Math.Sqrt(dx * dx + dy * dy)) * alpha / 255;
                        var spot = (y + dy + Rim) * wide + x + dx + Rim;
                        if (strength > rim[spot]) rim[spot] = strength;
                    }
            }

        var result = new byte[wide * tall * 4];
        for (var y = 0; y < tall; y++)
            for (var x = 0; x < wide; x++)
            {
                int spot = (y * wide + x) * 4, from = ((y - Rim) * width + x - Rim) * 4;
                var alpha = Alpha(x - Rim, y - Rim);
                var behind = rim[y * wide + x] * (255 - alpha) / 255;
                var pale = PetArt.Edge;
                byte Mix(int channel, byte color) => (byte)Math.Round((alpha == 0 ? 0 : pixels[from + channel]) + behind * color);
                (result[spot], result[spot + 1], result[spot + 2], result[spot + 3]) = (Mix(0, pale.B), Mix(1, pale.G), Mix(2, pale.R), Mix(3, 255));
            }
        var edged = BitmapSource.Create(wide, tall, 96, 96, PixelFormats.Pbgra32, null, result, wide * 4);
        edged.Freeze();
        return edged;
    }

    public BitmapSource? For(Pose pose) =>
        pose.Asleep ? Picture("sleep") ?? Picture("blink") ?? Picture("idle")
        : pose.Happy ? Picture("hop") ?? Picture("idle")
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
    sealed class Frames
    {
        [DataMember(Name = "frames")] public List<FrameEntry> Entries = [];
        [DataMember(Name = "glyphs")] public List<Glyph> Glyphs = [];
    }

    [DataContract]
    sealed class FrameEntry
    {
        [DataMember(Name = "theme")] public string Theme = "";
        [DataMember(Name = "pet")] public string Pet = "";
        [DataMember(Name = "motif")] public string Motif = "";
        [DataMember(Name = "desk")] public string Desk = "";
        [DataMember(Name = "accent")] public string Accent = "";
    }

    [DataContract]
    sealed class Glyph
    {
        [DataMember(Name = "id")] public string Id = "";
        [DataMember(Name = "rows")] public string[] Rows = [];
    }

    [DataContract]
    sealed class File
    {
        [DataMember(Name = "customColors")] public Dictionary<string, string>? CustomColors;
        [DataMember(Name = "themes", IsRequired = true)] public List<ThemeEntry> Themes = [];
    }

    [DataContract]
    sealed class ThemeEntry
    {
        [DataMember(Name = "hidden")] public bool Hidden;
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
        [DataMember(Name = "statusIcons")] public bool StatusIcons;
        [DataMember(Name = "iconBounds")] public Dictionary<string, int[]>? IconBounds;
    }

    static readonly string Shipped = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "skins");

    // Only the exact legacy folder set is superseded. Leave all files on disk.
    public static string? CurrentId(string? id, List<Theme> bundled)
    {
        if (id != "pictures/奶龙" || !bundled.Any(t => t.Id == "nai" && t.Pets.Any(p => p is StatusPet))) return id;
        var names = Folders(Path.Combine(Storage.PathOf("skins"), "奶龙")).Select(path => Path.GetFileName(path));
        return new HashSet<string> { "原版奶龙", "哈哈大笑的奶龙", "奶蛋" }.SetEquals(names) ? "nai" : id;
    }

    public static List<Theme> All()
    {
        var themes = Bundled(Shipped, out var customColors).ToList();
        foreach (var theme in Added(Storage.PathOf("skins"), customColors ?? themes[0].Colors))
            if (CurrentId(theme.Id, themes) == theme.Id) themes.Add(theme);
        return themes;
    }

    public static IEnumerable<Theme> Bundled(string folder) => Bundled(folder, out _);

    static IEnumerable<Theme> Bundled(string folder, out Palette? customColors)
    {
        var skins = Storage.Read<File>(Path.Combine(folder, "skins.json"));
        customColors = skins?.CustomColors is { } colors ? Colors(colors) : null;
        var themes = Read(folder, Storage.Read<File>(Path.Combine(folder, "pixel.json"))).Concat(Read(folder, skins)).ToList();
        try
        {
            var frames = Storage.Read<Frames>(Path.Combine(folder, "frames.json"));
            foreach (var entry in frames?.Entries ?? [])
            {
                if (entry == null || entry.Theme is not ("pixel" or "line" or "pencil" or "otto") || string.IsNullOrEmpty(entry.Motif)) continue;
                var pet = themes.FirstOrDefault(t => t.Id == entry.Theme)?.Pets.FirstOrDefault(p => p.Id == entry.Pet);
                if (pet == null || !Hex(entry.Desk) || !Hex(entry.Accent)) continue;
                var glyph = entry.Theme == "pixel" ? frames?.Glyphs?.FirstOrDefault(g => g?.Id == entry.Motif)?.Rows : null;
                if (entry.Theme == "pixel" && (glyph == null || glyph.Length != 9 || glyph.Any(row => row?.Length != 9))) continue;
                pet.Frame = new PetFrame(Parse(entry.Desk), Parse(entry.Accent), entry.Motif, glyph);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SerializationException) { }
        return themes;

        static bool Hex(string? value) => value is { Length: 7 } && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit);
    }

    static IEnumerable<Theme> Read(string root, File? file)
    {
        foreach (var entry in file?.Themes ?? [])
        {
            if (entry.Hidden) continue;
            var folder = Path.Combine(root, entry.Id);
            var pets = entry.Pets.Select(pet => Load(folder, pet)).OfType<Pet>().ToList();
            if (pets.Count == 0) continue;
            yield return new Theme
            {
                Id = entry.Id, Name = entry.Name, Colors = Colors(entry.Colors),
                Shape = Enum.TryParse<Shape>(entry.Shape, true, out var shape) ? shape : Shape.Ink,
                Pets = pets
            };
        }
    }

    static Pet? Load(string folder, PetEntry pet)
    {
        if (pet.StatusIcons)
        {
            var path = Path.Combine(folder, pet.Id);
            if (Icon(path, pet, "answers") is not { } answers || Icon(path, pet, "quiet") is not { } quiet) return null;
            if (Path.GetFileName(folder) == "otto" && pet.Id == "family")
            {
                if (Icon(path, pet, "attention") is not { } attention) return null;
                return new StatusPet(quiet, answers, quiet, attentionStill: attention,
                    quietGif: Path.Combine(path, "quiet.gif"), answerSound: Path.Combine(path, "suona.wav"),
                    chestnut: Icon(path, pet, "chestnut"))
                    { Id = pet.Id, Name = pet.Name };
            }
            if (Icon(path, pet, "active") is not { } active) return null;
            string? Gif(string state) => Path.GetFileName(folder) == "nai" && pet.Id == "family"
                ? Path.Combine(path, state + ".gif") : null;
            return new StatusPet(active, answers, quiet, Gif("answers"), Gif("active"), Gif("attention"))
                { Id = pet.Id, Name = pet.Name };
        }
        return pet.Awake is { } awake
            ? new PixelPet { Id = pet.Id, Name = pet.Name, Awake = Blocks(awake), Asleep = Blocks(pet.Asleep ?? awake), Bend = pet.Bend }
            : new PicturePet(name => Open(Path.Combine(folder, pet.Id, name + ".png"))) { Id = pet.Id, Name = pet.Name };
    }

    static BitmapSource? Icon(string path, PetEntry pet, string name)
    {
        try
        {
            var image = Open(Path.Combine(path, name + ".png"));
            if (image == null || pet.IconBounds == null || !pet.IconBounds.TryGetValue(name, out var rect)) return image;
            if (rect == null || rect.Length != 4) return null;
            int x = rect[0], y = rect[1], width = rect[2], height = rect[3];
            if (x < 0 || y < 0 || width < 1 || height < 1
                || x > image.PixelWidth - width || y > image.PixelHeight - height) return null;
            var crop = new CroppedBitmap(image, new System.Windows.Int32Rect(x, y, width, height));
            crop.Freeze();
            return crop;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException) { return null; }
    }

    /// <summary>The user's own themes: <c>.agent-pet\skins\theme\pet\idle.png</c>.</summary>
    static IEnumerable<Theme> Added(string folder, Palette colors) =>
        from theme in Folders(folder)
        let pets = (from pet in Folders(theme)
                    where System.IO.File.Exists(Path.Combine(pet, "idle.png"))
                    select (Pet)new PicturePet(name => Open(Path.Combine(pet, name + ".png"))) { Id = Path.GetFileName(pet), Name = Path.GetFileName(pet) }).ToList()
        where pets.Count > 0
        select new Theme { Id = "pictures/" + Path.GetFileName(theme), Name = Path.GetFileName(theme), Shape = Shape.Honey, Colors = colors, Pets = pets };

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
        [DataMember(Name = "defaults")] public Dictionary<string, string>? Defaults;
    }

    readonly string path = Storage.PathOf("look.json");
    readonly Dictionary<string, string> chosen;
    readonly Dictionary<string, string> defaults;

    public Look()
    {
        Saved? saved = null;
        try { saved = Storage.Read<Saved>(path); }
        catch (Exception error) when (error is IOException or SerializationException or UnauthorizedAccessException) { }
        chosen = saved?.Pets ?? [];
        defaults = saved?.Defaults ?? [];
        if (chosen.TryGetValue("otto", out var old) && old is "otto" or "log" or "daoli" or "chestnut") chosen["otto"] = "family";
        Themes = AgentPet.Themes.All();
        RestoreDefaults();
        Theme = FindTheme(saved?.Theme);
        Pet = ChosenPet(Theme);
    }

    public event Action? Changed;

    public List<Theme> Themes { get; private set; }
    public Theme Theme { get; private set; }
    public Pet Pet { get; private set; }
    public Theme PanelTheme => Theme.For(Pet);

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

    public void Choose(TaskIcon state)
    {
        if (Pet is not StatusPet icons || !icons.ChooseDefault(state)) return;
        defaults[Theme.Id] = state.ToString().ToLowerInvariant();
        Save();
    }

    public void ResetNaiDefault()
    {
        if (Theme.Id != "nai" || Pet is not StatusPet { HasExplicitDefault: true } icons) return;
        icons.ResetDefault();
        defaults.Remove(Theme.Id);
        Save();
    }

    void RestoreDefaults()
    {
        foreach (var theme in Themes)
        {
            if (theme.Pets.FirstOrDefault() is not StatusPet icons || !defaults.TryGetValue(theme.Id, out var key)) continue;
            foreach (var state in icons.Choices)
                if (string.Equals(state.ToString(), key, StringComparison.OrdinalIgnoreCase)) icons.ChooseDefault(state);
        }
    }

    /// <summary>Picks up picture themes added while the app is running.</summary>
    public void Refresh()
    {
        // The picker refreshes custom pictures. Keep bundled files and their clocks intact.
        var refreshed = AgentPet.Themes.All();
        foreach (var theme in Themes.Where(t => t.Pets.Any(p => p is StatusPet)))
        {
            var index = refreshed.FindIndex(t => t.Id == theme.Id);
            if (index >= 0) refreshed[index] = theme;
        }
        Themes = refreshed;
        RestoreDefaults();
        Theme = FindTheme(Theme.Id);
        Pet = ChosenPet(Theme);
        Changed?.Invoke();
    }

    Theme FindTheme(string? id)
    {
        var current = AgentPet.Themes.CurrentId(id, Themes);
        return Themes.FirstOrDefault(theme => theme.Id == current) ?? Themes[0];
    }

    Pet ChosenPet(Theme theme) => theme.Pets.FirstOrDefault(pet => chosen.TryGetValue(theme.Id, out var id) && pet.Id == id) ?? theme.Pets[0];

    void Save()
    {
        try { Storage.Write(path, new Saved { Theme = Theme.Id, Pets = chosen, Defaults = defaults }); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        Changed?.Invoke();
    }
}
