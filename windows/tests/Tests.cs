using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AgentPet;

/// <summary>
/// Checks the app's rules and draws every window to a picture.
/// Usage: Tests.exe draw [folder]   or   Tests.exe live [Agent Pet folder] [demo.py] [folder]
/// </summary>
static class Tests
{
    static int failures;

    [STAThread]
    static int Main(string[] arguments)
    {
        if (arguments[0] == "live") return Live.Run(arguments[1], arguments[2], arguments[3]);
        // Read only the collector's demo data. Keep the test skins and look.json private to this run.
        var temp = Environment.GetEnvironmentVariable("RUNNER_TEMP") ?? Path.GetTempPath();
        var demo = Path.Combine(temp, "user", ".agent-pet");
        var home = Directory.CreateDirectory(Path.Combine(temp, Path.GetRandomFileName())).FullName;
        try
        {
            Environment.SetEnvironmentVariable("AGENT_PET_HOME", home);
            foreach (var name in new[] { "tasks.json", "conversations.json", "resolved-tasks.json", "thoughts.jsonl" })
                File.Copy(Path.Combine(demo, name), Path.Combine(home, name));
            _ = new Application();
            Rules(home);
            Draw(arguments[1]);
        }
        finally { Directory.Delete(home, true); }
        Console.WriteLine(failures == 0 ? "All checks passed" : $"{failures} checks failed");
        return failures;
    }

    static void Check(bool passed, string what)
    {
        Console.WriteLine($"{(passed ? "ok  " : "FAIL")} {what}");
        if (!passed) failures++;
    }

    static void Rules(string testHome)
    {
        if (Storage.Home != testHome) throw new InvalidOperationException("Draw needs its isolated test folder");
        var id = Guid.NewGuid().ToString();
        Check(Links.ForTask("codex:" + id, "Codex", null) == "codex://threads/" + id, "Codex conversations open by their ID");
        Check(Links.ForTask("claude-code:x", "Claude", "claude://code/continue?session=local_" + id) != null, "Claude Code sessions open in the desktop app");
        Check(Links.ForTask("claude-code:x", "Claude", "claude://code/continue?session=local_x&run=1") == null, "other claude links are dropped");
        Check(Links.ForTask("x", "Claude", "file:///C:/Windows/System32/calc.exe") == null, "files are never launched");
        Check(Links.ForTask("claude-code:x", "Claude Code", null) == null, "terminal sessions have no link");

        var folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var path = Path.Combine(folder, "resolved-tasks.json");
        AgentTask Task(string revision, string status = "idle") =>
            new() { Id = "codex:" + id, Source = "Codex", Title = "t", Lane = "answers", Status = status, AnswerRevision = revision, UpdatedAt = "2026-12-24T00:00:00Z" };
        var readPath = Path.Combine(folder, "read-answers.json");
        var read = new ReadAnswers(readPath);
        read.Add([Task("1")]);
        read = new ReadAnswers(readPath);
        var handled = new Handled(path);
        Check(new Overview([Task("1")], handled, read).Count(Lane.Answers) == 0, "a ticked answer leaves the yellow circle, also after a restart");
        Check(new Overview([Task("2")], handled, read).Count(Lane.Answers) == 1, "the next answer counts again");
        read = new ReadAnswers(path + ".none");
        handled.Add(Task("1"));
        Check(new Overview([Task("1")], handled, read).Count(Lane.Answers) == 0, "a handled conversation leaves its circle");
        handled = new Handled(path);
        handled.Reconcile([Task("1")]);
        Check(handled.Contains("codex:" + id), "it stays away after a restart");
        handled.Reconcile([Task("1", "unknown")]);
        Check(handled.Contains("codex:" + id), "a silent browser tab does not bring it back");
        handled.Reconcile([Task("2")]);
        Check(new Overview([Task("2")], handled, read).Count(Lane.Answers) == 1, "a new answer brings it back");

        var tasks = new TaskStore();
        tasks.Reload();
        var overview = new Overview(tasks.Tasks, new Handled(path), read);
        Check(Lanes.All.All(lane => overview.Count(lane) > 0), "the collector filled all three circles");
        Check(Lanes.All.All(lane => overview.Count(lane) == overview.Count(lane, Category.Gpt) + overview.Count(lane, Category.Claude)), "GPT plus Claude is the number in the circle");
        Check(tasks.Tasks.Where(task => task.Lane is "answers" or "attention").All(task => task.Reason != null), "everything that waits says why");
        Check(tasks.Tasks.Any(task => task.Project == "shop-web"), "projects go by their folder name");
        Check(tasks.Tasks.All(task => task.Project?.Contains("scratch") != true), "chats without a folder show no made-up project");

        var library = new Library();
        library.Reload();
        Check(library.Find(Category.Claude, "数据库").Count == 1 && library.Find(Category.Gpt, "SHOP-web").Count == 2, "search looks at titles and projects");

        var font = PixelFont.For(1);
        var lines = font.Lines("把数据库迁移脚本拆成小步骤，并写清楚每一步", false, 16 * 13, 0);
        Check(lines.Count == 2 && lines[1][0] != "，", "a line never starts with a comma");
        Check(string.Concat(font.Lines("一二三四五六七八九十", false, 16 * 6, 1)[0]).EndsWith("..."), "long titles end in dots");
        Check(font["给"].Runs.Length > 10 && font["A"].Runs.Length > 5 && PixelFont.For(1.5).Height == 24, "bitmap lettering is available");

        var all = Themes.All();
        Check(all.Select(theme => theme.Id).Take(3).SequenceEqual(new[] { "pixel", "line", "pencil" }),
            "the three core themes stay available");
        foreach (var theme in all.Where(theme => theme.Id != "nai"))
        {
            var isComplete = theme.Pets.All(pet => pet is PixelPet { Awake.Count: > 0 }
                || pet is PicturePet pictures && new[] { new Pose(), new Pose { Asleep = true }, new Pose { Happy = true } }.Select(pictures.For).Distinct().Count(picture => picture != null) == 3);
            Check(isComplete && theme.Pets.Count >= 9, $"{theme.Name}: all {theme.Pets.Count} pets have their pictures");
        }
        StatusIcons(all);
        Directory.Delete(folder, true);
    }

    static void StatusIcons(List<Theme> all)
    {
        var nai = all.SingleOrDefault(theme => theme.Id == "nai");
        if (nai is not { Name: "奶龙", Shape: Shape.Honey } || nai.Pets.Count != 1
            || nai.Pets[0] is not StatusPet { Id: "family", Name: "奶龙" } pet)
        {
            Check(false, "one status pet is bundled in the 奶龙 theme");
            return;
        }
        var icons = new[] { pet.Active, pet.Answers, pet.Quiet };
        Check(icons.Distinct().Count() == 3 && icons.All(icon => icon is CroppedBitmap && icon.IsFrozen
            && icon.PixelWidth > 0 && icon.PixelHeight > 0), "three distinct static status icons load with their viewports");
        var shipped = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "skins", "nai");
        var sources = File.ReadAllText(Path.Combine(shipped, "sources.json"));
        using var sha = SHA256.Create();
        Check(new[] { "active", "answers", "quiet" }.All(name => sources.Contains(BitConverter.ToString(
            sha.ComputeHash(File.ReadAllBytes(Path.Combine(shipped, "family", name + ".png")))).Replace("-", "").ToLowerInvariant())),
            "the three task pictures ship with the app and match their recorded sources");
        Check(pet.Select(0, 0, 0) == pet.Quiet && pet.Select(2, 0, 0) == pet.Active
            && pet.Select(0, 0, 3) == pet.Active && pet.Select(2, 0, 3) == pet.Active,
            "only empty task counts show the quiet icon");
        Check(pet.Select(0, 1, 0) == pet.Answers && pet.Select(2, 5, 3) == pet.Answers,
            "unread answers take priority over work and attention");
        var gif = Path.Combine(shipped, "family", "answers.gif");
        Check(File.Exists(gif) && sources.Contains(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(gif))).Replace("-", "").ToLowerInvariant()),
            "the laugh GIF ships with the app and matches its recorded source");
        AnswerPlayback(pet);

        // Rules runs in a fresh AGENT_PET_HOME. Exercise startup and refresh with real saved preferences.
        var legacy = Path.Combine(Storage.PathOf("skins"), "奶龙");
        var source = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "skins", "line", "dog", "idle.png");
        var names = new[] { "原版奶龙", "哈哈大笑的奶龙", "奶蛋" };
        void Add(string name) => File.Copy(source, Path.Combine(Directory.CreateDirectory(Path.Combine(legacy, name)).FullName, "idle.png"));
        const string previous = "pictures/奶龙";
        Add(names[0]);
        Add(names[1]);
        var look = new Look();
        look.Choose(look.Themes.Single(theme => theme.Id == previous));
        Add(names[2]);
        look.Refresh();
        Check(look.Theme.Id == "nai" && look.Pet.Id == "family" && look.Themes.All(t => t.Id != previous)
            && new Look().Theme.Id == "nai", "the exact legacy set maps to the single status pet on refresh and startup");
        Check(names.All(name => File.Exists(Path.Combine(legacy, name, "idle.png")))
            && Themes.CurrentId(previous, all.Where(t => t.Id != "nai").ToList()) == previous,
            "the legacy files are preserved and still work without the bundled theme");
        Add("自定义");
        Check(Themes.All().Any(t => t.Id == previous && t.Pets.Count == 4), "a fourth local pet keeps the custom theme available");
        Directory.Delete(legacy, true);
        File.Delete(Storage.PathOf("look.json"));
    }

    static void AnswerPlayback(StatusPet pet)
    {
        var missing = new StatusPet(pet.Active, pet.Answers, pet.Quiet, Storage.PathOf("missing.gif"));
        Check(missing.AnswerAnimation(1, true) == null && missing.Select(0, 1, 0) == pet.Answers,
            "without a GIF the still answer icon remains available");
        Check(pet.AnswerAnimation(0, true) == null && pet.AnswerAnimation(1, false) == null,
            "no animation without unread answers or with Windows animation effects off");
        if (pet.AnswerAnimation(1, true) is not { } animation)
        {
            Check(false, "the bundled answer GIF decodes");
            return;
        }
        var keys = animation.KeyFrames.Cast<ObjectKeyFrame>().ToArray();
        Check(animation.IsFrozen && animation == pet.AnswerAnimation(3, true) && animation.RepeatBehavior == RepeatBehavior.Forever
            && animation.Duration == TimeSpan.FromMilliseconds(1140) && keys.All(key => key is DiscreteObjectKeyFrame)
            && keys.Select(key => (int)key.KeyTime.TimeSpan.TotalMilliseconds).SequenceEqual(new[] { 0, 140, 290, 430, 570, 710, 860, 1000 }),
            "unread answers keep the original eight frame delays on one repeating timeline");
        var frames = keys.Select(key => (BitmapSource)key.Value).ToArray();
        Check(frames.All(frame => frame.IsFrozen && frame.PixelWidth == 192 && frame.PixelHeight == 208),
            "every patch stays on the full canvas independent of the still PNG viewport");
        (int Top, int Opaque) Silhouette(BitmapSource frame)
        {
            var pixels = new int[frame.PixelWidth * frame.PixelHeight];
            frame.CopyPixels(pixels, frame.PixelWidth * 4, 0);
            return (Array.FindIndex(pixels, pixel => (pixel >> 24) != 0) / frame.PixelWidth,
                pixels.Count(pixel => (pixel >> 24) != 0));
        }
        var shapes = frames.Select(Silhouette).ToArray();
        Check(shapes.Select(shape => shape.Top).SequenceEqual(new[] { 7, 7, 12, 26, 13, 53, 71, 22 })
            && shapes.Select(shape => shape.Opaque).SequenceEqual(new[] { 10417, 10365, 10752, 10557, 10396, 8848, 8191, 9323 }),
            "the laugh visibly bends forward and clears the previous frame to transparent");
    }

    static void Draw(string folder)
    {
        Directory.CreateDirectory(folder);
        var store = new Store();
        store.Tasks.Reload();
        store.Library.Reload();
        var dashboard = new Dashboard(store);
        store.Look.Changed += dashboard.Dress;
        var picker = new LookPicker(store.Look);
        foreach (var theme in store.Look.Themes) Render(theme, theme.Id);

        // Below the tabs, only the three pictures are visible.
        var tasks = store.Look.Themes.Single(theme => theme.Id == "nai");
        store.Look.Choose(tasks);
        Save(picker, 1, folder, "nai-picker");
        var words = Parts(picker).OfType<Label>().Select(label => label.Text).ToList();
        Check(words.OrderBy(word => word, StringComparer.Ordinal).SequenceEqual(store.Look.Themes.Select(theme => theme.Name)
            .Concat(new[] { tasks.Pets[0].Name }).OrderBy(word => word, StringComparer.Ordinal)),
            "only the picker title and theme tabs have visible labels");
        var images = Parts(picker).OfType<System.Windows.Controls.Image>().ToList();
        Check(images.Count == 3 && images.All(image => image.Source != null && image.Visibility == Visibility.Visible
            && image.ActualHeight > 0 && image.ToolTip == null && !string.IsNullOrEmpty(AutomationProperties.GetName(image))),
            "three task pictures have accessible names without captions or tooltips");
        Check(images.Any(image => image.Source == ((StatusPet)tasks.Pets[0]).Answers), "the picker keeps the still answer preview");
        Check(picker.ActualHeight is > 250 and < 270, $"the task page is only as tall as its row, {picker.ActualHeight:0}");

        // Add only static artwork after drawing the default picker, then exercise the normal refresh path.
        var line = store.Look.Themes.Single(theme => theme.Id == "line");
        foreach (var pet in line.Pets)
        {
            var target = Directory.CreateDirectory(Path.Combine(Storage.PathOf("skins"), "自选", pet.Name));
            File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "skins", "line", pet.Id, "idle.png"),
                Path.Combine(target.FullName, "idle.png"));
        }
        store.Look.Refresh();
        var custom = store.Look.Themes.SingleOrDefault(theme => theme.Id == "pictures/自选");
        Check(custom is { Name: "自选", Shape: Shape.Honey } && custom.Pets.Count == line.Pets.Count
            && custom.Pets.All(pet => pet is PicturePet picture && picture.For(new Pose()) != null),
            "a local picture theme uses the honey frame and loads every static pet");
        if (custom != null)
        {
            var panel = new Rect(0, 0, 404, 552);
            var paper = Shapes.Window(store.Look.Themes.Single(theme => theme.Id == "pencil"), panel);
            Check(!paper.FillContains(new Point(21, 1.4)) && paper.FillContains(new Point(37, 1.4))
                && !paper.FillContains(new Point(396, 544)) && paper.FillContains(new Point(390, 538)),
                "the pencil page keeps its scalloped edge and folded corner");
            var honey = Shapes.Window(custom, panel);
            var nai = Shapes.Window(tasks, panel);
            Check(honey.FillContains(new Point(100, 4)) && !nai.FillContains(new Point(100, 4))
                && honey.FillContains(new Point(226, 4)) && nai.FillContains(new Point(226, 4))
                && Shapes.Ornament(tasks, panel).Width > Shapes.Ornament(custom, panel).Width,
                "the 奶龙 frame and ornament are distinct from a custom picture theme");
            Render(custom, "custom");
        }

        void Render(Theme theme, string key)
        {
            store.Look.Choose(theme);
            foreach (var lane in Lanes.All)
            {
                dashboard.Show(lane);
                Save(dashboard, 1, folder, $"{key}-{Lanes.Key(lane)}");
            }
            dashboard.ShowAll();
            Save(dashboard, 1, folder, $"{key}-all");
            Save(picker, 1, folder, $"{key}-picker");
            Save(new PetView(store), 1, folder, $"{key}-pet");
            foreach (var scale in new[] { 1, 1.25, 1.5, 2 })
            {
                dashboard.Show(Lane.Answers);
                Save(dashboard, scale, folder, $"{key}-answers@{scale * 100}");
                Save(picker, scale, folder, $"{key}-picker@{scale * 100}");
                Save(new PetView(store), scale, folder, $"{key}-pet@{scale * 100}");
                Check(IsTidy(dashboard, theme) && IsTidy(picker, theme), $"{theme.Name} at {scale:0%}: nothing covers a title and nothing is cut off");
            }
        }
    }

    /// <summary>The title keeps clear of the tape or clasp, and every text got the room it asked for.</summary>
    static bool IsTidy(FrameworkElement view, Theme theme)
    {
        var labels = Parts(view).OfType<Label>().ToList();
        Rect Place(FrameworkElement part) => part.TransformToAncestor(view).TransformBounds(new Rect(part.RenderSize));
        var title = labels.OrderByDescending(label => label.ActualHeight).First(label => label.Text == "Agent Pet" || theme.Pets.Any(pet => pet.Name == label.Text));
        var frame = Parts(view).OfType<WindowFrame>().Single();
        var ornament = Shapes.Ornament(theme, Paint.Inset(new Rect(0, 0, frame.ActualWidth - 6, frame.ActualHeight - 6), 4));
        var covered = !ornament.IsEmpty && ornament.IntersectsWith(Place(title));
        var cut = labels.Where(label => label.ActualWidth > 0 && label.ActualWidth < label.DesiredSize.Width - label.Margin.Left - label.Margin.Right - 0.5).Select(label => label.Text).ToList();
        if (covered) Console.WriteLine($"     title {Place(title)} under {ornament}");
        if (cut.Count > 0) Console.WriteLine("     cut off: " + string.Join(", ", cut));
        return !covered && cut.Count == 0;
    }

    static IEnumerable<DependencyObject> Parts(DependencyObject root)
    {
        yield return root;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            foreach (var part in Parts(VisualTreeHelper.GetChild(root, index))) yield return part;
    }

    static void Save(FrameworkElement view, double scale, string folder, string name)
    {
        VisualTreeHelper.SetRootDpi(view, new DpiScale(scale, scale));
        view.InvalidateMeasure();
        view.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        view.Arrange(new Rect(view.DesiredSize));
        view.UpdateLayout();
        view.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        var picture = new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth * scale), (int)Math.Ceiling(view.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(view);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }
}
