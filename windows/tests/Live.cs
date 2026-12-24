using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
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
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, int x, int y, int data, UIntPtr extra);

    static string folder = "";
    static int failures;

    public static int Run(string app, string pictures)
    {
        folder = pictures;
        Directory.CreateDirectory(folder);
        SetCursorPos(300, 300);
        using var process = Process.Start(Path.Combine(app, "AgentPet.exe"))!;
        try { Use(process); }
        finally
        {
            Picture("last");
            if (!process.HasExited) process.Kill();
        }
        Console.WriteLine(failures == 0 ? "All live checks passed" : $"{failures} live checks failed");
        return failures;
    }

    static void Use(Process process)
    {
        List<Native.Box> Windows()
        {
            var boxes = new List<Native.Box>();
            EnumWindows((window, _) =>
            {
                GetWindowThreadProcessId(window, out var owner);
                if (owner == process.Id && IsWindowVisible(window) && Native.GetWindowRect(window, out var box) && box.Width > 50) boxes.Add(box);
                return true;
            }, IntPtr.Zero);
            return boxes.OrderBy(box => box.Width).ToList();
        }

        Check(Wait(() => Windows().Count == 1, 20), "the pet appears");
        var pet = Windows()[0];
        var area = Forms.Screen.PrimaryScreen.WorkingArea;
        Console.WriteLine($"     pet {pet.Left},{pet.Top} {pet.Width}x{pet.Height} on {area}");
        Check(pet.Right <= area.Right && pet.Bottom <= area.Bottom, "it stands inside the screen");
        var tasks = Storage.PathOf("tasks.json");
        Check(Wait(() => File.Exists(tasks), 20), "the bundled collector writes its first snapshot");
        Thread.Sleep(3500);
        Picture("1-pet");

        var before = GetForegroundWindow();
        Move(pet.Left + pet.Width * 2 / 5, pet.Top + pet.Height * 2 / 3);
        Check(Wait(() => Windows().Count == 2, 5), "pointing at the pet opens the panel");
        Thread.Sleep(700);
        Picture("2-panel");
        var panel = Windows().Last();
        Check(panel.Right <= area.Right && panel.Bottom <= area.Bottom && panel.Left >= 0 && panel.Top >= 0, "the panel stays on the screen");
        Check(GetForegroundWindow() == before, "the panel leaves the keyboard where it was");

        // The red circle sits at the top right of the pet.
        Move(pet.Left + pet.Width * 79 / 124, pet.Top + pet.Height * 30 / 142);
        Thread.Sleep(900);
        Picture("3-red-circle");

        Move(panel.Left + 150, panel.Top + 300);
        Thread.Sleep(900);
        Check(Windows().Count == 2, "the panel stays open under the pointer");
        Move(60, 60);
        Check(Wait(() => Windows().Count == 1, 5), "and closes after the pointer has left");

        Move(pet.Left + pet.Width * 2 / 5, pet.Top + pet.Height * 2 / 3);
        Wait(() => Windows().Count == 2, 5);
        Click(0x0008, 0x0010);
        Thread.Sleep(900);
        Picture("4-picker");
        Check(Windows().Count == 2 && Windows().Last().Width != panel.Width, "a right click swaps the panel for the picker");
        Move(60, 60);
        Click(0x0002, 0x0004);
        Check(Wait(() => Windows().Count == 1, 5), "clicking elsewhere closes the picker");

        Move(pet.Left + pet.Width * 2 / 5, pet.Top + pet.Height * 2 / 3);
        Thread.Sleep(400);
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
        for (var step = 1; step <= 20; step++)
        {
            Move(pet.Left + pet.Width * 2 / 5 - 25 * step, pet.Top + pet.Height * 2 / 3 - 12 * step);
            Thread.Sleep(20);
        }
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
        Thread.Sleep(900);
        var moved = Windows()[0];
        Console.WriteLine($"     pet moved to {moved.Left},{moved.Top}");
        Check(Math.Abs(moved.Left - pet.Left + 500) < 40 && Math.Abs(moved.Top - pet.Top + 240) < 40, "the pet can be dragged");
        Picture("5-dragged");

        var collectors = Process.GetProcessesByName("python").Where(python => python.StartTime > process.StartTime).ToList();
        Console.WriteLine($"     {collectors.Count} collector, app uses {process.WorkingSet64 >> 20} MB and {process.TotalProcessorTime.TotalSeconds:0.0} s of CPU in {(DateTime.Now - process.StartTime).TotalSeconds:0} s");
        process.Kill();
        Check(Wait(() => collectors.All(python => python.HasExited), 8), "the collector ends with the app");
    }

    static void Check(bool passed, string what)
    {
        Console.WriteLine($"{(passed ? "ok  " : "FAIL")} {what}");
        if (!passed) failures++;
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
