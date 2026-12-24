using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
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
        _ = new Application();
        Rules();
        Draw(arguments[1]);
        Console.WriteLine(failures == 0 ? "All checks passed" : $"{failures} checks failed");
        return failures;
    }

    static void Check(bool passed, string what)
    {
        Console.WriteLine($"{(passed ? "ok  " : "FAIL")} {what}");
        if (!passed) failures++;
    }

    static void Rules()
    {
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

        foreach (var theme in Themes.All())
        {
            var isComplete = theme.Pets.All(pet => pet is PixelPet { Awake.Count: > 0 }
                || pet is PicturePet pictures && new[] { new Pose(), new Pose { Asleep = true }, new Pose { Happy = true } }.Select(pictures.For).Distinct().Count(picture => picture != null) == 3);
            Check(isComplete && theme.Pets.Count >= 9, $"{theme.Name}: all {theme.Pets.Count} pets have their pictures");
        }
        Directory.Delete(folder, true);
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
        foreach (var theme in store.Look.Themes)
        {
            store.Look.Choose(theme);
            foreach (var lane in Lanes.All)
            {
                dashboard.Show(lane);
                Save(dashboard, 1, folder, $"{theme.Id}-{Lanes.Key(lane)}");
            }
            dashboard.ShowAll();
            Save(dashboard, 1, folder, $"{theme.Id}-all");
            Save(picker, 1, folder, $"{theme.Id}-picker");
            Save(new PetView(store), 1, folder, $"{theme.Id}-pet");
            foreach (var scale in new[] { 1.25, 1.5, 2 })
            {
                dashboard.Show(Lane.Answers);
                Save(dashboard, scale, folder, $"{theme.Id}-answers@{scale * 100}");
                Save(new PetView(store), scale, folder, $"{theme.Id}-pet@{scale * 100}");
            }
        }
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
