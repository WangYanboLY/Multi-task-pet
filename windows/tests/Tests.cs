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
using Image = System.Windows.Controls.Image;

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
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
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
        AgentTask Unmarked(string finished) => new() { Id = "codex:" + id, Source = "Codex", Lane = "answers", UpdatedAt = finished };
        read.Add([Unmarked("2026-12-24T00:01:00Z")]);
        read = new ReadAnswers(readPath);
        Check(read.Contains(Unmarked("2026-12-24T00:01:00Z")) && !read.Contains(Unmarked("2026-12-24T00:02:00Z")),
            "without a revision the time an answer was finished tells it from the next one");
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

        NewAnswers();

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
        Check(all.Select(theme => theme.Id).SequenceEqual(new[] { "pixel", "line", "pencil", "nai", "otto" })
            && all.Select(theme => theme.Pets.Count).SequenceEqual(new[] { 24, 9, 9, 1, 4 }),
            "the five bundled tabs appear in order, with all 47 pets");
        foreach (var theme in all.Where(theme => theme.Id is "pixel" or "line" or "pencil"))
        {
            var isComplete = theme.Pets.All(pet => pet is PixelPet { Awake.Count: > 0 }
                || pet is PicturePet pictures && new[] { new Pose(), new Pose { Asleep = true }, new Pose { Happy = true } }.Select(pictures.For).Distinct().Count(picture => picture != null) == 3);
            Check(isComplete && theme.Pets.Count >= 9, $"{theme.Name}: all {theme.Pets.Count} pets have their pictures");
        }
        StatusIcons(all);
        SavedPencil();
        OttoFiles(all.Single(theme => theme.Id == "otto"));
        Directory.Delete(folder, true);
    }

    static void SavedPencil()
    {
        var path = Storage.PathOf("look.json");
        try
        {
            File.WriteAllText(path, """{"theme":"pencil","pets":{"pencil":"shiba","line":"bunny"}}""");
            var look = new Look();
            Check(look.Theme.Id == "pencil" && look.Pet.Id == "shiba", "a saved pencil theme reopens the user's pencil pet");
            look.Refresh();
            Check(look.Theme.Id == "pencil" && look.PanelTheme.Frame?.Motif == "shiba", "refresh preserves that pet and its frame");
        }
        finally { File.Delete(path); }
    }

    static void OttoFiles(Theme theme)
    {
        Check(theme is { Name: "OTTO", Shape: Shape.Honey }
            && theme.Pets.Select(pet => pet.Id).SequenceEqual(new[] { "otto", "log", "daoli", "chestnut" })
            && theme.Pets.All(pet => pet is MediaPet), "OTTO has four separately selectable pets in order");
        var root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "skins", "otto");
        var sources = File.ReadAllText(Path.Combine(root, "sources.json"));
        using var sha = SHA256.Create();
        bool Matches(string path) => sources.Contains(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant());
        foreach (var pet in theme.Pets.OfType<MediaPet>())
        {
            var folder = Path.Combine(root, pet.Id);
            using var file = File.OpenRead(Path.Combine(folder, "idle.png"));
            var original = BitmapFrame.Create(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Check(Matches(file.Name) && pet.Still.IsFrozen && pet.Still.PixelWidth == original.PixelWidth && pet.Still.PixelHeight == original.PixelHeight
                && Pixels(pet.Still).SequenceEqual(Pixels(original)), $"{pet.Name} keeps all original PNG pixels");
            var gif = pet.Animation(true);
            Check((gif != null) == (pet.Id == "daoli") && pet.Animation(false) == null
                && (pet.Clock() != null) == (pet.Id == "daoli" && SystemParameters.ClientAreaAnimation),
                $"{pet.Name} respects the bundled media and Windows motion preference");
            if (pet.Id != "daoli" || gif == null) continue;
            using var source = File.OpenRead(Path.Combine(folder, "idle.gif"));
            var decoder = new GifBitmapDecoder(source, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnDemand);
            var keys = gif.KeyFrames.Cast<ObjectKeyFrame>().ToArray();
            var duration = TimeSpan.Zero;
            var timing = keys.Length == decoder.Frames.Count;
            for (var i = 0; timing && i < keys.Length; i++)
            {
                timing = keys[i] is DiscreteObjectKeyFrame && keys[i].KeyTime.TimeSpan == duration;
                var data = (BitmapMetadata)decoder.Frames[i].Metadata;
                duration += TimeSpan.FromMilliseconds(10 * Convert.ToInt32(data.GetQuery("/grctlext/Delay")));
            }
            Check(Matches(source.Name) && timing && gif.Duration == duration && gif.IsFrozen && gif.RepeatBehavior == RepeatBehavior.Forever,
                "the bundled daoli GIF matches the recorded source and keeps each frame delay");
            var first = Pixels((BitmapSource)keys[0].Value);
            Check(keys.Skip(1).Any(key => !Pixels((BitmapSource)key.Value).SequenceEqual(first)), "daoli decodes into distinct frames");
            var missing = new MediaPet(pet.Still, Storage.PathOf("missing.gif"));
            Check(missing.Animation(true) == null && missing.Still == pet.Still, "an unavailable loop keeps the original still");
        }

        static byte[] Pixels(BitmapSource image)
        {
            var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
            new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0).CopyPixels(pixels, image.PixelWidth * 4, 0);
            return pixels;
        }
    }

    /// <summary>What counts as a new answer and how long it shows, on a clock that only moves when told to.</summary>
    static void NewAnswers()
    {
        var clock = TimeSpan.FromSeconds(100);
        var launched = DateTimeOffset.Parse("2026-12-24T12:00:00Z");
        var reaction = new AnswerReaction(() => clock);
        bool ready = false, selected = true, unread = true;
        AgentTask Answer(string id, string? revision, string finished = "2026-12-24T12:05:00Z", string reason = "回答好了", string lane = "answers") =>
            new() { Id = id, Source = "Codex", Lane = lane, AnswerRevision = revision, UpdatedAt = finished, Reason = reason };
        bool See(params AgentTask[] waiting)
        {
            reaction.Observe(waiting, launched, ready, selected, _ => unread);
            return reaction.Active;
        }
        bool After(double seconds)
        {
            clock += TimeSpan.FromSeconds(seconds);
            return reaction.Active;
        }

        Check(!See(Answer("a", "1"), Answer("b", "1")), "answers that are there at launch are not new");
        ready = true;
        Check(!See(Answer("b", "1"), Answer("a", "1", "2026-12-24T12:06:00Z", "跑了 2 分钟，做完了")), "nor are they in another order, with another time or reason");
        Check(!See(Answer("web", "7", "2026-12-24T11:59:00Z")), "nor is one from before the launch that a browser tab reports late");
        Check(!See(Answer("c", "1", lane: "attention")), "a request is not an answer");

        Check(See(Answer("a", "2"), Answer("b", "1")) && reaction.Remaining == TimeSpan.FromSeconds(3),
            "the next answer in a conversation shows for three seconds, with as many unread as before");
        Check(After(2) && See(Answer("a", "2"), Answer("b", "1")) && reaction.Remaining == TimeSpan.FromSeconds(1), "polling does not prolong it");
        Check(See(Answer("a", "2"), Answer("d", "1")) && reaction.Remaining == TimeSpan.FromSeconds(3)
            && reaction.Elapsed == TimeSpan.FromSeconds(2), "another new answer extends the deadline without restarting the GIF");
        Check(After(2.99) && !After(0.01), "then it is over, although both are still unread");
        Check(!See(Answer("a", "1"), Answer("b", "1"), Answer("a", "2"), Answer("d", "1")), "answers that come back do not repeat it");

        selected = false;
        Check(!See(Answer("e", "1")), "other pets do not react");
        selected = true;
        Check(!See(Answer("e", "1")), "switching to this one does not catch up on it");
        unread = false;
        Check(!See(Answer("f", "1")), "an answer that was already read is left alone");
        unread = true;
        Check(!See(Answer("f", "1")), "also when it is unread again");

        Check(See(Answer("g", null)) && !After(3) && !See(Answer("g", null)) && See(Answer("g", null, "2026-12-24T12:09:00Z")),
            "without a revision the time an answer was finished tells it from the next one");
        reaction.Cancel();
        Check(!reaction.Active && !See(Answer("g", null, "2026-12-24T12:09:00Z")) && See(Answer("a", "3")), "ending it early leaves the next answer its three seconds");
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
        var icons = new[] { pet.Active, pet.Attention, pet.Answers, pet.Quiet };
        Check(icons.Distinct().Count() == 4 && icons.All(icon => icon.IsFrozen && icon.PixelWidth > 0 && icon.PixelHeight > 0)
            && new[] { pet.ActiveFallback, pet.Answers, pet.Quiet }.All(icon => icon is CroppedBitmap),
            "four distinct stills load with their own viewports");
        var shipped = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "skins", "nai");
        var sources = File.ReadAllText(Path.Combine(shipped, "sources.json"));
        using var sha = SHA256.Create();
        foreach (var name in new[] { "active.png", "answers.png", "quiet.png", "active.gif", "attention.gif", "answers.gif" })
        {
            var path = Path.Combine(shipped, "family", name);
            Check(File.Exists(path) && sources.Contains(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant()),
                $"{name} ships with the app and matches its recorded source");
        }
        // The same 54 situations as on the Mac.
        var nowhere = Storage.PathOf("missing.json");
        var wrong = new List<string>();
        foreach (var running in new[] { 0, 1, 4 })
            foreach (var answers in new[] { 0, 1, 18 })
                foreach (var attention in new[] { 0, 1, 2 })
                    foreach (var reacting in new[] { false, true })
                    {
                        var tasks = new[] { (Lane: Lane.Running, Count: running), (Lane: Lane.Answers, Count: answers), (Lane: Lane.Attention, Count: attention) }
                            .SelectMany(part => Enumerable.Range(0, part.Count).Select(number =>
                                new AgentTask { Id = $"{part.Lane} {number}", Source = "Codex", Lane = Lanes.Key(part.Lane) })).ToList();
                        var expected = reacting && answers > 0 ? pet.Answers : attention > 0 ? pet.Attention : running > 0 ? pet.Active : pet.Quiet;
                        if (pet.Select(new Overview(tasks, new Handled(nowhere), new ReadAnswers(nowhere)), reacting) != expected)
                            wrong.Add($"{running} running, {answers} unread, {attention} waiting, new: {reacting}");
                    }
        Check(wrong.Count == 0, "a fresh answer wins over attention, then running, then quiet, regardless of older unread answers"
            + string.Concat(wrong.Select(one => "\n     " + one)));
        LoopPlayback(pet, TaskIcon.Active, 25);
        LoopPlayback(pet, TaskIcon.Attention, 27);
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

    static void LoopPlayback(StatusPet pet, TaskIcon state, int count)
    {
        if (pet.Animation(state, true) is not { } animation)
        {
            Check(false, $"the {state} GIF decodes");
            return;
        }
        var keys = animation.KeyFrames.Cast<ObjectKeyFrame>().ToArray();
        Check(animation.IsFrozen && animation == pet.Animation(state, true) && animation.RepeatBehavior == RepeatBehavior.Forever
            && animation.Duration == TimeSpan.FromMilliseconds(80 * count) && keys.Length == count
            && keys.Select((key, i) => key is DiscreteObjectKeyFrame && key.KeyTime.TimeSpan == TimeSpan.FromMilliseconds(i * 80)).All(ok => ok),
            $"{state} keeps its {count} frames at 80 ms each");
        var frames = keys.Select(key => (BitmapSource)key.Value).ToArray();
        Check(frames.All(frame => frame.IsFrozen && frame.PixelWidth == 240 && frame.PixelHeight == 240)
            && pet.Still(state) == frames.FirstOrDefault(), $"{state} uses a full canvas and its own first frame with motion off");
        using var sha = SHA256.Create();
        string Pixels(BitmapSource frame)
        {
            var pixels = new byte[frame.PixelWidth * frame.PixelHeight * 4];
            frame.CopyPixels(pixels, frame.PixelWidth * 4, 0);
            return Convert.ToBase64String(sha.ComputeHash(pixels));
        }
        Check(frames.Select(Pixels).Distinct().Count() >= 3, $"{state} shows different pictures across the loop");
    }

    static void AnswerPlayback(StatusPet pet)
    {
        var path = Storage.PathOf("missing.gif");
        var missing = new StatusPet(pet.ActiveFallback, pet.Answers, pet.Quiet, path, path, path);
        var states = new[] { TaskIcon.Active, TaskIcon.Attention, TaskIcon.Answers, TaskIcon.Quiet };
        Check(states.All(state => missing.Animation(state, true) == null)
            && missing.Select(0, 0, true) == pet.Answers && missing.Select(1, 1, false) == pet.ActiveFallback
            && missing.Select(1, 0, false) == pet.ActiveFallback && missing.Select(0, 0, false) == pet.Quiet,
            "missing GIFs keep every state drawable");
        Check(states.All(state => pet.Animation(state, false) == null) && pet.Animation(TaskIcon.Quiet, true) == null
            && pet.AnswerAnimation(false, true) == null && pet.Select(0, 0, true) == pet.Answers,
            "quiet uses a still image, and Windows animation preferences apply to every state");
        if (pet.AnswerAnimation(true, true) is not { } animation)
        {
            Check(false, "the bundled answer GIF decodes");
            return;
        }
        var keys = animation.KeyFrames.Cast<ObjectKeyFrame>().ToArray();
        Check(animation.IsFrozen && animation == pet.AnswerAnimation(true, true) && animation.RepeatBehavior == RepeatBehavior.Forever
            && animation.Duration == TimeSpan.FromMilliseconds(1140) && keys.All(key => key is DiscreteObjectKeyFrame)
            && keys.Select(key => (int)key.KeyTime.TimeSpan.TotalMilliseconds).SequenceEqual(new[] { 0, 140, 290, 430, 570, 710, 860, 1000 }),
            "a new answer keeps the original eight frame delays on one repeating timeline");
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
        var clock = TimeSpan.Zero;
        var store = new Store(() => clock);
        store.Tasks.Reload();
        store.Library.Reload();
        var reloads = 0;
        var dashboard = new Dashboard(store) { ReloadWanted = () => reloads++ };
        store.Look.Changed += dashboard.Dress;
        var picker = new LookPicker(store.Look);
        foreach (var theme in store.Look.Themes) Render(theme, theme.Id);
        OttoChoices(store, dashboard, picker, folder);

        // Below the tabs, only the four pictures are visible.
        var tasks = store.Look.Themes.Single(theme => theme.Id == "nai");
        store.Look.Choose(tasks);
        Save(picker, 1, folder, "nai-picker");
        var words = Parts(picker).OfType<Label>().Select(label => label.Text).ToList();
        Check(words.OrderBy(word => word, StringComparer.Ordinal).SequenceEqual(store.Look.Themes.Select(theme => theme.Name)
            .Concat(new[] { tasks.Pets[0].Name }).OrderBy(word => word, StringComparer.Ordinal)),
            "only the picker title and theme tabs have visible labels");
        var images = Parts(picker).OfType<Image>().ToList();
        Check(images.Count == 4 && images.All(image => image.Source != null && image.Visibility == Visibility.Visible
            && image.ActualHeight > 0 && image.ToolTip == null && !string.IsNullOrEmpty(AutomationProperties.GetName(image))),
            "four task pictures have accessible names without captions or tooltips");
        var icons = (StatusPet)tasks.Pets[0];
        Check(images.Select(image => image.GetAnimationBaseValue(Image.SourceProperty))
            .SequenceEqual(new object[] { icons.Active, icons.Attention, icons.Answers, icons.Quiet }),
            "the picker shows running, attention, answers and quiet in order");
        Check(picker.ActualHeight is > 250 and < 270, $"the task page is only as tall as its row, {picker.ActualHeight:0}");

        BitmapSource Current() => icons.Select(store.Overview, store.Reaction.Active);
        dashboard.Show(Lane.Answers);
        Save(dashboard, 1, folder, "nai-unread");
        Save(new PetView(store), 1, folder, "nai-unread-pet");
        Check(store.Overview.Count(Lane.Answers) > 0 && Current() == icons.Attention, "attention wins over work and older unread answers");
        store.Reaction.Observe([new AgentTask { Id = "codex:new", Source = "Codex", Lane = "answers", AnswerRevision = "1" }], DateTimeOffset.Now, true, true, _ => true);
        Check(Current() == icons.Answers, "the desktop reacts to a new answer at once");
        Save(dashboard, 1, folder, "nai-new-answer");
        Save(new PetView(store), 1, folder, "nai-new-answer-pet");
        clock = TimeSpan.FromMilliseconds(2999);
        Check(Current() == icons.Answers, "the desktop still shows the answer at 2,999 ms");
        clock = TimeSpan.FromSeconds(3);
        Check(Current() == icons.Attention && store.Overview.Count(Lane.Answers) > 0, "the desktop returns to attention at 3,000 ms with unread answers left");
        Parts(dashboard).OfType<PressButton>().Single(button => AutomationProperties.GetName(button) == "立即刷新")
            .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Check(reloads == 1, "the refresh button reads everything the way a poll does");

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
                && honey.FillContains(new Point(panel.Width / 2, 4)) && nai.FillContains(new Point(panel.Width / 2, 4))
                && Shapes.Ornament(tasks, panel).Width > Shapes.Ornament(custom, panel).Width,
                "the 奶龙 frame and ornament are distinct from a custom picture theme");
            Render(custom, "custom");
        }
        FrameChoices(folder);
        // Only after the screenshots, exercise the remaining transitions with the private demo tasks.
        store.Look.Choose(store.Look.Themes.Single(theme => theme.Id == "nai"));
        StatusWindows(store, (StatusPet)store.Look.Pet, milliseconds => clock = TimeSpan.FromMilliseconds(milliseconds));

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
                var panel = store.Look.PanelTheme;
                Check(IsTidy(dashboard, panel) && IsTidy(picker, panel), $"{theme.Name} at {scale:0%}: nothing covers a title and nothing is cut off");
                var tabs = Parts(picker).OfType<PressButton>().Where(button => button.IsOpenTab != null).ToArray();
                var bounds = tabs.Select(tab => tab.TransformToAncestor(picker).TransformBounds(new Rect(tab.RenderSize))).ToArray();
                Check(tabs.Select(tab => AutomationProperties.GetName(tab)).SequenceEqual(store.Look.Themes.Select(item => item.Name))
                    && tabs.Select((tab, i) => tab.IsOpenTab == (store.Look.Themes[i] == theme)
                        && tab.Content is Label label && label.Text == store.Look.Themes[i].Name && label.ActualWidth > 0
                        && tab.IsEnabled && tab.Visibility == Visibility.Visible && new Rect(picker.RenderSize).Contains(bounds[i])
                        && (i == 0 || bounds[i - 1].Right <= bounds[i].Left)).All(valid => valid)
                    && bounds.Max(rect => rect.Top) < bounds.Min(rect => rect.Bottom),
                    $"{theme.Name} at {scale:0%}: all {tabs.Length} theme tabs share one row in order");
            }
        }
    }

    static void OttoChoices(Store store, Dashboard panel, LookPicker picker, string folder)
    {
        var look = store.Look;
        var theme = look.Themes.Single(item => item.Id == "otto");
        look.Choose(theme);
        var original = look.Pet;
        PressButton[] Choices() => Parts(picker).OfType<PressButton>().Where(item => item.IsChosenPet != null).ToArray();
        bool OneRow(MediaPet selected)
        {
            var choices = Choices();
            var bounds = choices.Select(item => item.TransformToAncestor(picker).TransformBounds(new Rect(item.RenderSize))).ToArray();
            return choices.Length == 4 && picker.ActualHeight is > 250 and < 270
                && Parts(picker).OfType<Label>().Count() == look.Themes.Count + 1
                && choices.Select((button, i) => theme.Pets[i] is MediaPet pet
                    && button.IsChosenPet == (pet == selected) && AutomationProperties.GetName(button) == pet.Name
                    && button.ToolTip == null && button.IsEnabled && button.Visibility == Visibility.Visible
                    && button.Content is MediaImage image && image.Stretch == Stretch.Uniform && image.ActualHeight > 0
                    && image.GetAnimationBaseValue(Image.SourceProperty) == pet.Still
                    && new Rect(picker.RenderSize).Contains(bounds[i]) && Math.Abs(bounds[i].Top - bounds[0].Top) < 1
                    && (i == 0 || bounds[i - 1].Right <= bounds[i].Left)).All(valid => valid);
        }
        Layout(picker, 1);
        foreach (var pet in theme.Pets.Cast<MediaPet>())
        {
            var button = Choices().Single(item => AutomationProperties.GetName(item) == pet.Name);
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            foreach (var scale in new[] { 1, 1.25, 1.5, 2 })
            {
                Layout(picker, scale);
                Layout(panel, scale);
                var style = look.PanelTheme;
                Check(look.Pet == pet && style.Frame == pet.Frame && OneRow(pet)
                    && HasDesk(panel, style.Colors.Desk) && HasDesk(picker, style.Colors.Desk)
                    && IsTidy(panel, style) && IsTidy(picker, style),
                    $"OTTO {pet.Id} at {scale:0%} selects one of four visible pictures and updates both frames");
            }
            Save(picker, 1, folder, $"otto-{pet.Id}-picker");
            Save(panel, 1, folder, $"otto-{pet.Id}-panel");
            Save(new PetView(store), 1, folder, $"otto-{pet.Id}-pet");
        }
        var saved = new Look();
        Check(saved.Theme.Id == "otto" && saved.Pet.Id == look.Pet.Id, "the selected OTTO pet survives a restart");
        OttoPlayback(store, theme);
        look.Choose(original);
    }

    static void OttoPlayback(Store store, Theme theme)
    {
        var daoli = (MediaPet)theme.Pets.Single(pet => pet.Id == "daoli");
        store.Look.Choose(daoli);
        var picker = new LookPicker(store.Look);
        var desktop = new PetView(store);
        var placeholder = new MediaImage(daoli, 66, play: false);
        var host = new Window
        {
            ShowActivated = false, ShowInTaskbar = false, Opacity = 0, WindowStyle = WindowStyle.None,
            Content = new System.Windows.Controls.StackPanel { Children = { picker, desktop, placeholder } }
        };
        void SetVisible(bool visible)
        {
            if (visible) host.Show(); else host.Hide();
            host.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }
        var animated = SystemParameters.ClientAreaAnimation;
        bool Preview(bool playing)
        {
            var images = Parts(picker).OfType<MediaImage>().ToList();
            return images.Count == 4 && images.All(image =>
                image.HasAnimatedProperties == (playing && image.GetAnimationBaseValue(Image.SourceProperty) == daoli.Still));
        }
        try
        {
            SetVisible(true);
            Check(desktop.HasAnimatedProperties == animated && Preview(animated) && !placeholder.HasAnimatedProperties,
                "daoli respects Windows effects on the desktop and in the picker, leaving the empty list still");
            SetVisible(false);
            Check(!desktop.HasAnimatedProperties && Preview(false), "hidden OTTO views release their clocks");
            SetVisible(true);
            Check(desktop.HasAnimatedProperties == animated && Preview(animated), "reopening restores OTTO playback when enabled");
            store.Look.Choose(theme.Pets.First(pet => pet.Id != "daoli"));
            desktop.Refresh();
            host.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Check(!desktop.HasAnimatedProperties && Preview(animated), "switching to a still leaves only the independent picker loop");
        }
        finally { host.Close(); }
    }

    /// <summary>Switch pets through the real picker, keeping the other tests' saved choices intact.</summary>
    static void FrameChoices(string folder)
    {
        var path = Storage.PathOf("look.json");
        var saved = File.ReadAllBytes(path); // Draw runs exclusively in the isolated demo home.
        try
        {
            var store = new Store();
            store.Tasks.Reload();
            var look = store.Look;
            var panel = new Dashboard(store);
            look.Changed += panel.Dress;
            var picker = new LookPicker(look);
            panel.Show(Lane.Answers);
            var samples = new HashSet<string>
            {
                "pixel-black", "pixel-frog", "pixel-mushroom", "line-cat", "line-bunny", "line-jellyfish",
                "pencil-cat", "pencil-shiba", "pencil-hedgehog"
            };
            var core = look.Themes.Where(theme => theme.Id is "pixel" or "line" or "pencil").ToArray();
            Check(core.Select(theme => theme.Pets.Count).SequenceEqual(new[] { 24, 9, 9 }),
                "the shared frames cover all 42 pixel, line and pencil pets");
            foreach (var theme in core)
            {
                var original = theme.Colors with { };
                var desks = new HashSet<Color>();
                var accents = new HashSet<Color>();
                look.Choose(theme);
                Layout(picker, 1);
                foreach (var pet in theme.Pets)
                {
                    var key = $"{theme.Id}-{pet.Id}";
                    var button = Parts(picker).OfType<PressButton>().Single(part => part.IsChosenPet != null
                        && AutomationProperties.GetName(part) == pet.Name);
                    button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    Layout(panel, 1);
                    Layout(picker, 1);
                    var current = look.PanelTheme;
                    var frame = current.Frame;
                    Check(look.Theme == theme && look.Pet == pet && frame != null && frame == pet.Frame
                        && frame.Desk == current.Colors.Desk && frame.Accent.A == 255 && frame.Desk.A == 255
                        && (theme.IsPixel ? IsStamp(frame.Glyph) : frame.Motif == pet.Id)
                        && HasDesk(panel, frame.Desk) && HasDesk(picker, frame.Desk),
                        $"{key} selects its own frame and colors in both windows");
                    if (frame != null) { desks.Add(frame.Desk); accents.Add(frame.Accent); }
                    var badges = Parts(panel).OfType<BadgeArt>().ToList();
                    Check(theme.Frame == null && theme.Colors == original && current.Colors.LaneInk == original.LaneInk
                        && Lanes.All.All(lane => current.Of(lane) == theme.Of(lane))
                        && badges.Count == 3 && badges.All(badge => badge.RenderSize == new Size(24, 24))
                        && panel.RenderSize == Dashboard.PanelSize && picker.RenderSize == new Size(536, 432)
                        && IsTidy(panel, current) && IsTidy(picker, current),
                        $"{key} keeps the lane colors, badge sizes, window dimensions and title clearance");
                    if (!samples.Remove(key)) continue;
                    Save(panel, 1, folder, $"frames-{key}-panel");
                    Save(picker, 1, folder, $"frames-{key}-picker");
                }
                Check(desks.Count > 1 && accents.Count > 1, $"{theme.Name} changes both paper and accent across pets");
            }
            Check(samples.Count == 0, "all sample frames were drawn");
            foreach (var theme in look.Themes.Where(theme => theme.Id == "nai" || theme.Id.StartsWith("pictures/", StringComparison.Ordinal)))
            {
                look.Choose(theme);
                Check(look.PanelTheme == theme && theme.Pets.All(pet => theme.For(pet) == theme && pet.Frame == null),
                    $"{theme.Name} keeps its original frame even when a pet ID is shared");
            }
            FrameShapes(core.Single(theme => theme.Id == "line"));
        }
        finally { File.WriteAllBytes(path, saved); }

        static bool IsStamp(string[]? rows) => rows is { Length: 9 }
            && rows.All(row => row.Length == 9 && row.All(c => c is '#' or '+' or '.')) && rows.Any(row => row.Contains('#'));
    }

    static bool HasDesk(FrameworkElement view, Color expected) =>
        Parts(view).OfType<WindowFrame>().Single().Children.OfType<System.Windows.Controls.Border>()
            .Any(border => border.Background is SolidColorBrush brush && brush.Color == expected);

    static void FrameShapes(Theme line)
    {
        var panel = new Rect(0, 0, 404, 552);
        bool AtTop(string id, double offset = 0)
        {
            var selected = line.For(line.Pets.Single(pet => pet.Id == id));
            var ornament = Shapes.Ornament(selected, panel);
            return Shapes.Window(selected, panel).FillContains(new Point(ornament.Left + ornament.Width / 2 + offset, 2));
        }
        Check(new[] { "penguin", "duck", "jellyfish" }.All(id => AtTop(id))
            && new[] { "dog", "cat", "bunny", "bear", "mouse" }.All(id => !AtTop(id)),
            "rounded heads and pairs of ears have different outlines");
        Check(AtTop("bunny", 21) && !AtTop("cat", 21), "rabbit ears and cat ears have different spacing");
    }

    /// <summary>Exercise real WPF visibility changes without activating a window or changing Windows preferences.</summary>
    static void StatusWindows(Store store, StatusPet icons, Action<int> setTime)
    {
        var picker = new LookPicker(store.Look);
        var desktop = new PetView(store);
        var placeholder = new StatusImage(icons, TaskIcon.Quiet, 66, isPlaceholder: true);
        var host = new Window
        {
            ShowActivated = false, ShowInTaskbar = false, Opacity = 0, WindowStyle = WindowStyle.None,
            Content = new System.Windows.Controls.StackPanel { Children = { picker, desktop, placeholder } }
        };
        void Show(bool visible)
        {
            if (visible) host.Show(); else host.Hide();
            host.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }
        static bool Playing(Image image) => DependencyPropertyHelper.GetValueSource(image, Image.SourceProperty).IsAnimated;
        static bool Hint(Image image) => image.RenderTransform is TranslateTransform { HasAnimatedProperties: true };
        void Refresh()
        {
            desktop.Refresh();
            host.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }
        void Finish(Lane lane)
        {
            var overview = store.Overview;
            store.Finish(Sources.All.SelectMany(category => overview.Items(lane, category)).ToList());
            Refresh();
        }
        var animated = SystemParameters.ClientAreaAnimation;
        try
        {
            Show(true);
            var row = Parts(picker).OfType<StatusImage>().ToArray();
            bool Previews() => row.Length == 4 && row.Take(3).All(image => Playing(image) == animated && !Hint(image))
                && !Playing(row[3]) && Hint(row[3]) == animated;
            bool Shows(BitmapSource still) => icons.Select(store.Overview, store.Reaction.Active) == still
                && desktop.HasAnimatedProperties == (animated && still != icons.Quiet);
            Check(Previews() && !store.Reaction.Active && Shows(icons.Attention) && !Hint(placeholder),
                "three GIF previews and the idle hint are independent of the desktop and empty-list placeholder");
            setTime(5000);
            store.Reaction.Observe([new AgentTask { Id = "codex:visible", Source = "Codex", Lane = "answers", AnswerRevision = "1" }],
                DateTimeOffset.Now, true, true, _ => true);
            Refresh();
            Check(Shows(icons.Answers), "a new answer replaces attention on the desktop, respecting animation settings");
            Show(false);
            Check(row.All(image => !Playing(image) && !Hint(image)) && !desktop.HasAnimatedProperties,
                "hiding the two views detaches all animation clocks");
            setTime(7000);
            Show(true);
            Check(Previews() && Shows(icons.Answers) && store.Reaction.Remaining == TimeSpan.FromSeconds(1),
                "reopening resumes the previews and preserves the original answer deadline");
            setTime(8000);
            Refresh();
            Check(Previews() && Shows(icons.Attention), "the desktop returns to attention while previews continue");
            Finish(Lane.Attention);
            Check(Shows(icons.Active), "clearing attention restores the running loop");
            Finish(Lane.Running);
            Check(store.Overview.Count(Lane.Answers) > 0 && Shows(icons.Quiet), "only older answers remain, so the desktop shows idle");
            Show(false);
            Check(!Hint(row[3]) && !desktop.HasAnimatedProperties, "hiding also stops the idle preview hint");
            Show(true);
            Check(Shows(icons.Quiet) && Previews(), "reopening restores idle and the separate previews");
        }
        finally { host.Close(); }
    }

    /// <summary>The title keeps clear of the tape or clasp, and every text got the room it asked for.</summary>
    static bool IsTidy(FrameworkElement view, Theme theme)
    {
        var labels = Parts(view).OfType<Label>().ToList();
        Rect Place(FrameworkElement part) => part.TransformToAncestor(view).TransformBounds(new Rect(part.RenderSize));
        var frame = Parts(view).OfType<WindowFrame>().Single();
        var ornament = Shapes.Ornament(theme, Paint.Inset(new Rect(0, 0, frame.ActualWidth - 6, frame.ActualHeight - 6), 4));
        var bar = VisualTreeHelper.GetParent(Parts(view).OfType<TitleStripes>().Single());
        var header = Parts(bar).ToList();
        if (view is Dashboard)
        {
            if (header.Any(part => part is Image or PetPortrait or Label { Text: "Agent Pet" })
                || !header.OfType<PressButton>().Any(button => AutomationProperties.GetName(button) == "换皮肤和主题"
                    && button.ActualWidth > 0 && button.ActualHeight > 0 && button.Action != null))
            {
                Console.WriteLine("     the panel should have a clear header and an accessible picker action");
                return false;
            }
        }
        else if (!header.OfType<Label>().Any(label => theme.Pets.Any(pet => pet.Name == label.Text))) return false;
        var covered = !ornament.IsEmpty && header.OfType<FrameworkElement>()
            .Where(part => part is Label or IconArt).Any(part => ornament.IntersectsWith(Place(part)));
        var cut = labels.Where(label => label.ActualWidth > 0 && label.ActualWidth < label.DesiredSize.Width - label.Margin.Left - label.Margin.Right - 0.5).Select(label => label.Text).ToList();
        if (covered) Console.WriteLine($"     header content under {ornament}");
        if (cut.Count > 0) Console.WriteLine("     cut off: " + string.Join(", ", cut));
        return !covered && cut.Count == 0;
    }

    static IEnumerable<DependencyObject> Parts(DependencyObject root)
    {
        yield return root;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            foreach (var part in Parts(VisualTreeHelper.GetChild(root, index))) yield return part;
    }

    static void Layout(FrameworkElement view, double scale)
    {
        VisualTreeHelper.SetRootDpi(view, new DpiScale(scale, scale));
        view.InvalidateMeasure();
        view.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        view.Arrange(new Rect(view.DesiredSize));
        view.UpdateLayout();
        view.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    static void Save(FrameworkElement view, double scale, string folder, string name)
    {
        Layout(view, scale);
        var picture = new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth * scale), (int)Math.Ceiling(view.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(view);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }
}
