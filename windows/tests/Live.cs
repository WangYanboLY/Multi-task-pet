using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace AgentPet;

/// <summary>Runs the finished app on a real desktop and uses it with the mouse, taking pictures on the way.</summary>
static class Live
{
    delegate bool EachWindow(IntPtr window, IntPtr extra);

    [DllImport("user32.dll")] static extern bool EnumWindows(EachWindow each, IntPtr extra);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wide, IntPtr extra);
    [DllImport("user32.dll")] static extern void DisableProcessWindowsGhosting();
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int x, int y, int data, UIntPtr extra);

    static string folder = "";
    static Process app = null!;
    static int failures;

    /// <param name="installed">The finished app's folder.</param>
    /// <param name="demo">demo.py, which can also finish one of the made-up conversations.</param>
    /// <param name="pictures">Where the pictures go.</param>
    public static int Run(string installed, string demo, string pictures)
    {
        folder = pictures;
        Directory.CreateDirectory(folder);
        // Windows 11 opens the Start menu for a new user. It lies above every window and takes the first click.
        SetCursorPos(300, 300);
        Wait(() =>
        {
            if (!Foreground().Contains("StartMenu") && !Foreground().Contains("SearchHost")) return true;
            Forms.SendKeys.SendWait("{ESC}");
            Thread.Sleep(500);
            return false;
        }, 10);
        Console.WriteLine($"     in front: {Foreground()}");
        app = Process.Start(Path.Combine(installed, "AgentPet.exe"))!;
        try { Use(installed, demo); }
        catch (Exception error) { Check(false, error.ToString()); }
        finally
        {
            Picture("last");
            if (!app.HasExited) app.Kill();
        }
        Console.WriteLine(failures == 0 ? "All live checks passed" : $"{failures} live checks failed");
        return failures;
    }

    static void Use(string installed, string demo)
    {
        var python = Path.Combine(installed, "python", "python.exe");
        Check(Wait(() => Boxes().Count == 1 && Settled(), 20), "the pet appears and takes its place");
        var pet = Boxes()[0];
        var area = Forms.Screen.PrimaryScreen.WorkingArea;
        Console.WriteLine($"     pet at {pet.Left},{pet.Top}, {pet.Width}x{pet.Height}, on {area}");
        Check(pet.Right > area.Right - 60 && pet.Bottom > area.Bottom - 60 && pet.Right <= area.Right && pet.Bottom <= area.Bottom, "it stands in the bottom right corner");
        var tasks = Storage.PathOf("tasks.json");
        Check(Wait(() => File.Exists(tasks), 20), "the bundled collector writes its first snapshot");
        Thread.Sleep(3500);
        Picture("1-pet");
        app.Refresh();
        var busy = app.TotalProcessorTime;
        Thread.Sleep(10_000);
        app.Refresh();
        Console.WriteLine($"     left alone it uses {(app.TotalProcessorTime - busy).TotalSeconds * 10:0.0}% of one core");

        // Pointing.
        var before = GetForegroundWindow();
        void PointAtPet() => Move(pet.Left + pet.Width * 2 / 5, pet.Top + pet.Height * 3 / 4);
        PointAtPet();
        Check(Wait(() => Boxes().Count == 2, 5), "pointing at the pet opens the panel");
        Thread.Sleep(700);
        Picture("2-panel");
        var panel = Boxes().Last();
        Check(panel.Right <= area.Right && panel.Bottom <= area.Bottom && panel.Left >= 0 && panel.Top >= 0, "the panel stays on the screen");
        Check(GetForegroundWindow() == before, "the panel leaves the keyboard where it was");
        // The red circle sits at the top right of the pet.
        Move(pet.Left + pet.Width * 83 / 124, pet.Top + pet.Height * 52 / 158);
        Check(Wait(() => Part("升级构建脚本") != null, 3), "pointing at the red circle shows what waits for the user");
        Thread.Sleep(500);
        Picture("3-red-circle");
        Move(panel.Left + 150, panel.Top + 300);
        Thread.Sleep(900);
        Check(Boxes().Count == 2, "the panel stays open under the pointer");
        Move(60, 60);
        Check(Wait(() => Boxes().Count == 1, 5), "and closes after the pointer has left");

        // Opening a conversation. A stand-in for the ChatGPT app writes down the link it is given.
        var opened = Path.Combine(Path.GetTempPath(), "agent-pet-link.txt");
        using (var link = Registry.CurrentUser.CreateSubKey(@"Software\Classes\codex"))
        {
            link.SetValue("URL Protocol", "");
            using var command = link.CreateSubKey(@"shell\open\command");
            command.SetValue("", $"cmd.exe /c echo %1>\"{opened}\"");
        }
        PointAtPet();
        Wait(() => Boxes().Count == 2, 5);
        Press("进行中 3");
        Press("GPT 1");
        Press("把登录页改成两栏布局");
        Check(Wait(() => ReadWhenReady(opened).StartsWith("codex://threads/"), 8), "clicking a conversation opens it by its link");

        // Ticking and writing.
        PointAtPet();
        Wait(() => Boxes().Count == 2, 5);
        Press("新回答 5");
        Press("Claude 4");
        Press("标为已读");
        Check(Wait(() => Part("新回答 4") != null, 3), "ticking an answer lowers the yellow number");
        Press("随手记下一个想法…");
        Forms.Clipboard.SetText("在 Windows 上记一笔");
        Forms.SendKeys.SendWait("^v");
        Thread.Sleep(300);
        Picture("4-note");
        Forms.SendKeys.SendWait("{ENTER}");
        var thoughts = Storage.PathOf("thoughts.jsonl");
        Check(Wait(() => ReadWhenReady(thoughts).Contains("在 Windows 上记一笔"), 3), "a note is typed and saved");
        Move(60, 60);
        Wait(() => Boxes().Count == 1, 5);

        // A conversation finishes.
        void Answer() => Process.Start(new ProcessStartInfo(python, $"\"{demo}\" \"{Storage.UserFolder}\" finish") { UseShellExecute = false })!.WaitForExit();
        Answer();
        Check(Wait(() => PetName().Contains("进行中 2，新回答 5"), 12), "a finished conversation moves from green to yellow");
        Thread.Sleep(1200);
        Picture("5-finished");
        // "Do not disturb" is on here, so the notification waits in the notification center, which Windows+N opens.
        const byte windowsKey = 0x5B, n = 0x4E;
        foreach (var (key, up) in new[] { (windowsKey, 0u), (n, 0u), (n, 2u), (windowsKey, 2u) }) keybd_event(key, 0, up, UIntPtr.Zero);
        Thread.Sleep(2500);
        Picture("5-notification");
        Forms.SendKeys.SendWait("{ESC}");
        Thread.Sleep(1000);

        // Check each visible built-in theme in the installed app, finishing on pixel.
        var bundled = Themes.Bundled(Path.Combine(installed, "skins")).ToList();
        Check(bundled.Select(theme => theme.Id).SequenceEqual(new[] { "pixel", "line", "pencil", "nai", "otto" })
            && bundled.Select(theme => theme.Pets.Count).SequenceEqual(new[] { 24, 9, 9, 1, 1 }),
            "the installed picker has five groups and all 44 pets");
        Check(bundled.Where(theme => theme.Id is "nai" or "otto")
                .All(theme => theme.Pets.Single() is StatusPet { Id: "family" } icons && icons.IsOtto == (theme.Id == "otto")),
            "the installed app includes both status pets");
        foreach (var option in bundled.OrderBy(theme => theme.IsPixel))
        {
            var theme = option.Name;
            var key = option.Id;
            using var sheet = key is "nai" or "otto" ? SheetBehind(pet) : null;
            int[]? chosen = null;
            PointAtPet();
            Thread.Sleep(300);
            Click(0x0008, 0x0010);
            Check(Wait(() => Boxes().Count == 2 && Part(theme) != null, 5), $"a right click opens the picker ({theme})");
            Press(theme);
            // Both status pets have a saved default. Exercise the initial settings first.
            if (key is "nai" or "otto")
            {
                var gallery = WaitForGallery(key == "otto");
                chosen = Figure(pet);
                CheckPreview(gallery, key == "otto");
                Check(Boxes().Count == 2 && Boxes().Last().Equals(gallery), $"{theme} stayed open throughout sampling");
            }
            else Press(option.Pets[Math.Min(1, option.Pets.Count - 1)].Name);
            Thread.Sleep(700);
            Picture($"6-{key}-picker");
            var shown = Boxes().Last();
            Check(shown.Top >= area.Top && shown.Bottom <= area.Bottom, $"the whole picker is on the screen ({theme}, {shown.Height} high)");
            Check(File.ReadAllText(Storage.PathOf("look.json")).Contains($"\"{key}\""), $"{theme} is remembered");
            Move(60, 60);
            Click(0x0002, 0x0004);
            Check(Wait(() => Boxes().Count == 1, 5), "clicking elsewhere closes the picker");
            PointAtPet();
            Wait(() => Boxes().Count == 2, 5);
            Thread.Sleep(900);
            Picture($"6-{key}-panel");
            Move(60, 60);
            Wait(() => Boxes().Count == 1, 5);
            if (chosen != null && key == "nai") Laughs(pet, chosen, Answer, PointAtPet);
            if (chosen != null && key == "otto") OttoReply(pet, chosen, Answer, PointAtPet);
        }

        // A screen that shrinks. The pet is pushed out of view first, as if that part of the screen had gone.
        Native.Move(Windows()[0].Window, area.Right + 500, area.Bottom + 500);
        PostMessage(new IntPtr(0xFFFF), 0x007E, new IntPtr(32), new IntPtr(area.Width | area.Height << 16));
        Check(Wait(() => Boxes()[0].Right <= area.Right && Boxes()[0].Bottom <= area.Bottom, 5), "the pet comes back when its part of the screen goes away");
        Native.Move(Windows()[0].Window, pet.Left, pet.Top);
        Thread.Sleep(300);

        // Dragging.
        PointAtPet();
        Thread.Sleep(400);
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
        for (var step = 1; step <= 20; step++)
        {
            Move(pet.Left + pet.Width * 2 / 5 - 25 * step, pet.Top + pet.Height * 3 / 4 - 12 * step);
            Thread.Sleep(20);
        }
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(900);
        var moved = Boxes()[0];
        Check(Math.Abs(moved.Left - pet.Left + 500) < 40 && Math.Abs(moved.Top - pet.Top + 240) < 40, $"the pet can be dragged, now at {moved.Left},{moved.Top}");
        Picture("7-dragged");

        var collectors = Process.GetProcessesByName("python").Where(process => process.StartTime > app.StartTime).ToList();
        app.Refresh();
        Console.WriteLine($"     app uses {app.WorkingSet64 >> 20} MB and {app.TotalProcessorTime.TotalSeconds:0.0} s of CPU in {(DateTime.Now - app.StartTime).TotalSeconds:0} s");
        app.Kill();
        Check(collectors.Count == 1 && Wait(() => collectors.All(process => process.HasExited), 8), "the collector ends with the app");
    }

    // The first click starts GIF decoding and can resize the previous 432-DIP grid.
    // A fixed delay can leave us measuring the old grid (or even the desktop pet).
    static Native.Box WaitForGallery(bool otto)
    {
        string[] names = otto ? ["说的道理", "吹唢呐", "滚木", "栗子头"]
                              : ["奶龙敲键盘", "奶龙举双爪", "捧腹奶蛙", "绿眼奶蛋"];
        Native.Box previous = default;
        bool Ready()
        {
            var boxes = Boxes();
            if (boxes.Count != 2) return false;
            var box = boxes.Last();
            if (Math.Abs(box.Height - box.Width * 260.0 / 536) > 3) return false;
            var left = box.Left;
            foreach (var name in names)
            {
                var cell = BoundsOf(name);
                if (cell.IsEmpty || cell.Left < left || cell.Right > box.Right || cell.Bottom > box.Bottom
                    || cell.Top > box.Top + box.Height * 0.6 || cell.Bottom < box.Top + box.Height * 0.8) return false;
                left = (int)cell.Right;
            }
            var stable = previous.Equals(box);
            previous = box;
            return stable;
        }
        // Take the initial desktop sample well before a mistaken 3-second reply could finish.
        if (!Wait(Ready, 1.5)) throw new InvalidOperationException("The four-picture picker did not settle: " + Foreground());
        return previous;
    }

    /// <summary>Sample the GIFs and OTTO stills twice, separated by more than the short answer reaction.</summary>
    static void CheckPreview(Native.Box picker, bool otto)
    {
        const int columns = 4;
        var cells = Enumerable.Range(0, otto ? 4 : 3).Select(index => new Rectangle(
            picker.Left + picker.Width * (2 * index + 1) / (2 * columns) - picker.Width * 3 / 40, picker.Top + picker.Height / 2,
            picker.Width * 3 / 20, picker.Height * 3 / 8)).ToArray();
        int[] Frames()
        {
            var pictures = cells.Select(_ => new List<int[]>()).ToArray();
            var watch = Stopwatch.StartNew();
            do
            {
                for (var i = 0; i < cells.Length; i++) AddFrame(pictures[i], ScreenPixels(cells[i]));
                Thread.Sleep(45);
            } while (watch.ElapsedMilliseconds < 2300);
            return pictures.Select(group => group.Count).ToArray();
        }
        var first = Frames();
        Thread.Sleep(950);
        var later = Frames();
        var animated = System.Windows.SystemParameters.ClientAreaAnimation;
        bool Valid(int[] counts) => counts.Select((count, index) =>
            animated && (!otto || index == 0) ? count >= 3 : count == 1).All(value => value);
        Check(Valid(first) && Valid(later),
            $"{(otto ? "OTTO" : "奶龙")} preview frames before/after 3 s: {string.Join("/", first)}, {string.Join("/", later)}");
    }

    static void OttoReply(Native.Box pet, int[] chosen, Action answer, Action pointAtPet)
    {
        var attention = new List<int[]> { chosen };
        Check(Matches(attention, Figure(pet)), "OTTO keeps the same attention picture after leaving the picker");
        answer();
        var (seconds, pictures) = Watch(() => Figure(pet), attention, 15);
        Check(seconds is > 2.5 and < 3.8 && pictures == 1,
            $"OTTO displays a single still for a new answer for {seconds:0.00} s");
        Check(PetName().Contains("新回答 1") && Matches(attention, Figure(pet)) && Watch(() => Figure(pet), attention, 7).Seconds == 0,
            "the unread answer stays counted without replacing attention or repeating the OTTO reaction");

        // Clear just the demo requests, leaving running tasks and the old unread answer untouched.
        FinishLane(Lane.Attention, pointAtPet);
        Check(Wait(() => PetName().Contains("进行中 2，新回答 1，需要处理 0"), 3), "clearing the requests leaves only work and an old answer");
        var idle = Baseline(() => Figure(pet));
        Check(!Matches(idle, chosen) && (System.Windows.SystemParameters.ClientAreaAnimation ? idle.Count >= 3 : idle.Count == 1),
            $"OTTO resumes its normal desktop picture with Windows motion preferences, {idle.Count} distinct pictures");
        Picture("9-otto-quiet");

        // With work still running, OTTO uses whichever normal picture is chosen.
        pointAtPet();
        Thread.Sleep(300);
        Click(0x0008, 0x0010);
        Press("吹唢呐");
        var suona = Figure(pet);
        Press("栗子头");
        var chestnut = Figure(pet);
        Check(!Matches(idle, suona) && Differ(suona, chestnut), "choosing either OTTO still changes the running pet");
        Picture("9-otto-chestnut");
        Press("奶龙");
        var typing = Figure(pet);
        Press("绿眼奶蛋");
        var egg = Figure(pet);
        Press("捧腹奶蛙");
        Check(PetName().Contains("进行中 2，新回答 1，需要处理 0") && Differ(typing, egg) && Differ(egg, Figure(pet)),
            "choosing the highlighted egg, then the laugh, changes the desktop immediately with work still running");
        var saved = File.ReadAllText(Storage.PathOf("look.json"));
        Check(saved.Contains("\"answers\"") && saved.Contains("\"chestnut\""), "both status defaults are saved independently");
        Picture("9-nai-laugh-default");
        Move(60, 60);
        Click(0x0002, 0x0004);
        Check(Wait(() => Boxes().Count == 1, 5), "the picker closes after changing both defaults");
        FinishLane(Lane.Running, pointAtPet);
        Check(Wait(() => PetName().Contains("进行中 0，新回答 1，需要处理 0"), 3),
            "the chosen laugh is now the idle picture, with no new notification");
        Thread.Sleep(3300);
        var laughing = Baseline(() => Figure(pet));
        Check(System.Windows.SystemParameters.ClientAreaAnimation ? laughing.Count >= 3 : laughing.Count == 1,
            $"the chosen laugh still respects Windows motion preferences after 3 s, {laughing.Count} distinct pictures");
        Picture("9-nai-idle");
    }

    static void FinishLane(Lane lane, Action pointAtPet)
    {
        var tasks = new TaskStore();
        tasks.Reload();
        var overview = new Overview(tasks.Tasks, new Handled(), new ReadAnswers());
        pointAtPet();
        Press($"{Lanes.Title(lane)} {overview.Count(lane)}");
        foreach (var category in Sources.All)
        {
            var count = overview.Count(lane, category);
            if (count == 0) continue;
            Press($"{Sources.Title(category)} {count}");
            for (var i = 0; i < count; i++) Press("标为已处理");
        }
        Move(60, 60);
        Check(Wait(() => Boxes().Count == 1, 5), "the task panel closes");
    }

    /// <summary>With the original quiet picture, the pet laughs for three seconds at a new answer.</summary>
    static void Laughs(Native.Box pet, int[] chosen, Action answer, Action pointAtPet)
    {
        // Only read here. Where Windows has its animation effects off, the still picture stands in for the GIF.
        var animated = System.Windows.SystemParameters.ClientAreaAnimation;
        Console.WriteLine($"     Windows animation effects are {(animated ? "on" : "off")}");
        var attention = Baseline(() => Figure(pet));
        var name = PetName();
        var samePose = Matches(attention, chosen);
        Check(name.Contains("新回答 5") && samePose && (animated ? attention.Count >= 3 : attention.Count == 1),
            $"choosing 奶龙 with five old answers shows attention without replaying them, {attention.Count} distinct pictures, initial match {samePose}, {name}");

        answer();
        var (seconds, pictures) = Watch(() => Figure(pet), attention, 15);
        Check(seconds is > 2.5 and < 3.8, $"a newer answer in the same conversation makes it laugh for {seconds:0.00} s");
        Check(animated ? pictures >= 3 : pictures == 1, $"the desktop respects animation preferences, {pictures} distinct reaction pictures");
        Check(PetName().Contains("新回答 5") && Wait(() => Matches(attention, Figure(pet)), 1),
            "attention resumes by itself with five answers still unread");
        Check(Watch(() => Figure(pet), attention, 7).Seconds == 0, "and the next polls do not repeat the laugh");

        pointAtPet();
        Check(Wait(() => Part("换皮肤和主题") != null, 5), "the cleared header still provides an accessible picker action");
        // Read everything, and wait for one more answer with the panel open on its lane.
        Press("新回答 5");
        Press("Claude 4");
        Press("全部已读");
        Press("GPT 1");
        Press("标为已读");
        Press("Claude 0");
        Check(Wait(() => Part("新回答 0") != null, 3), "every answer can be read from the panel");
        var watch = Task.Run(() => Watch(() => Figure(pet), attention, 20));
        answer();
        Check(Wait(() => Part("标为已读") != null, 15), "the next answer appears in the open panel");
        Picture("8-laugh");
        Press("标为已读");
        var cut = watch.Result.Seconds;
        Check(cut is > 0 and < 2.5 && Part("新回答 0") != null, $"reading it ends the laugh early, after {cut:0.00} s");
        Check(Wait(() => Matches(attention, Figure(pet)), 1), "and the attention pose is back again");
        Picture("8-read");
        Move(60, 60);
        Wait(() => Boxes().Count == 1, 5);
    }

    /// <summary>A plain sheet right behind the pet and in front of everything else, because other windows come and go on this desktop.</summary>
    static Forms.Form SheetBehind(Native.Box pet)
    {
        DisableProcessWindowsGhosting();
        var sheet = new Forms.Form
        {
            FormBorderStyle = Forms.FormBorderStyle.None, StartPosition = Forms.FormStartPosition.Manual, ShowInTaskbar = false,
            TopMost = true, Enabled = false, BackColor = Color.White, Bounds = new Rectangle(pet.Left, pet.Top, pet.Width, pet.Height)
        };
        sheet.Show();
        // Both are always on top, and the one raised last is in front. This moves nothing and leaves the keyboard alone.
        SetWindowPos(Windows()[0].Window, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        Forms.Application.DoEvents();
        Thread.Sleep(500);
        Check((Figure(pet)[0] & 0xFFFFFF) == 0xFFFFFF, "a plain sheet lies behind the pet");
        return sheet;
    }

    // Attention is itself a 2.16-second loop. Learn more than two cycles of the
    // actual scaled screen pixels so returning at any point in the loop counts.
    static List<int[]> Baseline(Func<int[]> sample)
    {
        var frames = new List<int[]>();
        var clock = Stopwatch.StartNew();
        do
        {
            AddFrame(frames, sample());
            Thread.Sleep(19);
        } while (clock.ElapsedMilliseconds < 5200);
        return frames;
    }

    static bool Matches(List<int[]> frames, int[] picture) => frames.Any(other => !Differ(other, picture));

    static void AddFrame(List<int[]> frames, int[] picture)
    {
        if (!Matches(frames, picture)) frames.Add(picture);
    }

    static (double Seconds, int Pictures) Watch(Func<int[]> sample, List<int[]> baseline, double patience)
    {
        var clock = Stopwatch.StartNew();
        var pictures = new List<int[]>();
        double start = 0;
        while (true)
        {
            var shown = sample();
            var now = clock.Elapsed.TotalSeconds;
            if (Matches(baseline, shown))
            {
                // Ignore an isolated missed 80 ms frame in the reference loop.
                if (pictures.Count > 0 && now - start >= 0.15) return (now - start, pictures.Count);
                pictures.Clear();
                if (now > patience) return (0, 0);
            }
            else
            {
                if (pictures.Count == 0) start = now;
                AddFrame(pictures, shown);
                if (now - start >= 6) return (now - start, pictures.Count);
            }
            Thread.Sleep(20);
        }
    }

    /// <summary>What the screen shows of the pet below its circles.</summary>
    static int[] Figure(Native.Box pet)
    {
        var circles = pet.Height * 60 / 158;
        return ScreenPixels(new Rectangle(pet.Left, pet.Top + circles, pet.Width, pet.Height - circles));
    }

    static int[] ScreenPixels(Rectangle region)
    {
        using var picture = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppRgb);
        using (var canvas = Graphics.FromImage(picture)) canvas.CopyFromScreen(region.Location, System.Drawing.Point.Empty, picture.Size);
        var data = picture.LockBits(new Rectangle(System.Drawing.Point.Empty, picture.Size), ImageLockMode.ReadOnly, picture.PixelFormat);
        var pixels = new int[data.Stride / 4 * data.Height];
        Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        picture.UnlockBits(data);
        return pixels;
    }

    // Stop comparing as soon as more than two percent of pixels differ.
    static bool Differ(int[] one, int[] other)
    {
        var left = one.Length / 50;
        for (var i = 0; i < one.Length; i++)
            if (((one[i] ^ other[i]) & 0xF0F0F0) != 0 && --left < 0) return true;
        return false;
    }

    /// <summary>The app's visible windows, the pet first.</summary>
    static List<(IntPtr Window, Native.Box Box)> Windows()
    {
        var found = new List<(IntPtr, Native.Box)>();
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out var owner);
            if (owner == app.Id && IsWindowVisible(window) && Native.GetWindowRect(window, out var box) && box.Width > 50 && box.Height > 50) found.Add((window, box));
            return true;
        }, IntPtr.Zero);
        return found.OrderBy(window => window.Item2.Width).ToList();
    }

    /// <summary>The program whose window has the keyboard.</summary>
    static string Foreground()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var owner);
        return owner == 0 ? "" : Process.GetProcessById(owner).ProcessName;
    }

    static List<Native.Box> Boxes() => Windows().Select(window => window.Box).ToList();

    /// <summary>The window has stopped moving.</summary>
    static bool Settled()
    {
        var first = Boxes()[0];
        Thread.Sleep(400);
        return Boxes().FirstOrDefault().Equals(first);
    }

    static string PetName() => AutomationElement.FromHandle(Windows()[0].Window).FindFirst(TreeScope.Descendants,
        new PropertyCondition(AutomationElement.AutomationIdProperty, "pet"))?.Current.Name ?? "";

    /// <summary>A part of the panel or picker by the name a screen reader gives it.</summary>
    static AutomationElement? Part(string name)
    {
        var windows = Windows();
        return windows.Count < 2 ? null : AutomationElement.FromHandle(windows.Last().Window).FindFirst(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.NameProperty, name));
    }

    // Reloading a lane may replace its buttons during a UI Automation query.
    // Resolve the target and its coordinates together, while it is still on screen.
    static System.Windows.Rect BoundsOf(string name)
    {
        try { return Part(name)?.Current.BoundingRectangle ?? System.Windows.Rect.Empty; }
        catch (ElementNotAvailableException) { return System.Windows.Rect.Empty; }
    }

    static void Press(string name)
    {
        var place = System.Windows.Rect.Empty;
        if (!Wait(() =>
        {
            place = BoundsOf(name);
            return !place.IsEmpty && place.Width > 0 && place.Height > 0;
        }, 3))
        {
            Check(false, $"there is something called {name}");
            Picture("missing-" + failures);
            return;
        }
        Move((int)(place.Left + place.Width / 2), (int)(place.Top + place.Height / 2));
        Click(0x0002, 0x0004);
        Thread.Sleep(350);
    }

    static void Check(bool passed, string what)
    {
        Console.WriteLine($"{(passed ? "ok  " : "FAIL")} {what}");
        if (!passed) failures++;
    }

    // A newly created file can still be locked by the process writing it.
    // Let Wait poll again until the expected text is readable.
    static string ReadWhenReady(string path)
    {
        try { return File.ReadAllText(path); }
        catch (FileNotFoundException) { return ""; }
        catch (IOException error) when ((error.HResult & 0xffff) == 32) { return ""; }
    }

    static bool Wait(Func<bool> condition, double seconds)
    {
        for (var end = DateTime.Now.AddSeconds(seconds); DateTime.Now < end; Thread.Sleep(100))
            if (condition()) return true;
        return condition();
    }

    static void Move(int x, int y)
    {
        SetCursorPos(x, y);
        // A tiny real movement, so windows notice the pointer.
        mouse_event(0x0001, 1, 0, 0, UIntPtr.Zero);
    }

    static void Click(uint down, uint up)
    {
        Thread.Sleep(150);
        mouse_event(down, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(60);
        mouse_event(up, 0, 0, 0, UIntPtr.Zero);
    }

    static void Picture(string name)
    {
        var bounds = Forms.Screen.PrimaryScreen.Bounds;
        using var picture = new Bitmap(bounds.Width, bounds.Height);
        using (var canvas = Graphics.FromImage(picture)) canvas.CopyFromScreen(bounds.Location, System.Drawing.Point.Empty, bounds.Size);
        picture.Save(Path.Combine(folder, name + ".png"));
    }
}
