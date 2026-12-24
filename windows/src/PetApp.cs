using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace AgentPet;

/// <summary>Puts the pet on the desktop and decides when its windows open and close.</summary>
sealed class PetApp : Application
{
    readonly Store store = new();
    readonly Collector collector = new();
    readonly PetView view;
    readonly Dashboard dashboard;
    readonly Floating pet, panel, picker;
    readonly Tray tray;
    /// <summary>The answers and requests already announced. Null until the first look.</summary>
    HashSet<string>? announced;
    DateTime outsideSince = DateTime.MaxValue;

    public PetApp()
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        store.Tasks.Reload();
        store.Library.Reload();

        dashboard = new Dashboard(store)
        {
            Closed = HidePanel, LookWanted = () => TogglePicker(), QuitWanted = Shutdown, Launch = Launch,
            Changed = () => view!.Refresh()
        };
        view = new PetView(store) { Pointed = dashboard.Show };
        pet = new Floating(view, false);
        panel = new Floating(dashboard, false);
        picker = new Floating(new LookPicker(store.Look) { QuitWanted = Shutdown }, true);
        tray = new Tray(TogglePicker, Open);

        store.Look.Changed += dashboard.Dress;
        view.MouseLeftButtonDown += (_, _) => { if (Mouse.LeftButton == MouseButtonState.Pressed) pet.DragMove(); };
        view.MouseRightButtonUp += (_, _) => TogglePicker();
        view.MouseEnter += (_, _) => view.Notice();
        pet.LocationChanged += (_, _) => PlacePanel();
        pet.DpiChanged += (_, _) => Dispatcher.BeginInvoke(PlacePanel, DispatcherPriority.Loaded);
        panel.DpiChanged += (_, _) => Dispatcher.BeginInvoke(PlacePanel, DispatcherPriority.Loaded);
        picker.Deactivated += (_, _) => picker.Hide();
        picker.KeyDown += (_, e) => { if (e.Key == Key.Escape) picker.Hide(); };

        Every(TimeSpan.FromSeconds(3), Reload);
        Every(TimeSpan.FromMilliseconds(150), CheckPointer);
        Exit += (_, _) =>
        {
            tray.Dispose();
            collector.Dispose();
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        collector.Start();
        pet.Show();
        var area = Forms.Screen.PrimaryScreen.WorkingArea;
        var box = pet.Box;
        var margin = (int)(28 * Paint.Dpi(view));
        Native.Move(pet.Handle, area.Right - box.Width - margin, area.Bottom - box.Height - margin);
        Reload();
    }

    static void Every(TimeSpan interval, Action action)
    {
        var timer = new DispatcherTimer { Interval = interval };
        timer.Tick += (_, _) => action();
        timer.Start();
    }

    void Reload()
    {
        store.Tasks.Reload();
        store.Library.Reload();
        if (store.Tasks.HasSnapshot)
        {
            store.Handled.Reconcile(store.Tasks.Tasks);
            Announce();
        }
        view.Refresh();
        if (panel.IsVisible) dashboard.Refresh();
    }

    /// <summary>Tells the user once about every new answer and request. What was there at launch is not news.</summary>
    void Announce()
    {
        static string Key(AgentTask task) => $"{task.Id}|{task.Lane}|{task.AnswerRevision}";
        var waiting = store.Tasks.Tasks.Where(task => task.Lane is "answers" or "attention" && Sources.IsKnown(task.Source)).ToList();
        if (announced != null)
            foreach (var task in waiting.Where(task => !announced.Contains(Key(task)) && !store.Handled.Contains(task.Id))) tray.Announce(task);
        announced = [.. announced ?? [], .. waiting.Select(Key)];
    }

    /// <summary>Opens a conversation the user picked from a notification.</summary>
    void Open(AgentTask task)
    {
        if (Links.ForTask(task.Id, task.Source, task.Url) is { } link && Launch(link))
        {
            if (task.Lane == Lanes.Key(Lane.Answers)) store.Handled.Add([task]);
            view.Refresh();
            return;
        }
        dashboard.Show(task.Lane == Lanes.Key(Lane.Answers) ? Lane.Answers : Lane.Attention);
        ShowPanel();
    }

    static bool Launch(string link)
    {
        if (!Native.CanOpen(new Uri(link).Scheme)) return false;
        try
        {
            Process.Start(new ProcessStartInfo(link) { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch (Win32Exception) { return false; }
    }

    void ShowPanel()
    {
        if (picker.IsVisible) return;
        outsideSince = DateTime.MaxValue;
        if (panel.IsVisible) return;
        dashboard.Refresh();
        PlacePanel();
        panel.Show();
        PlacePanel();
    }

    void HidePanel() => panel.Hide();

    /// <summary>Opens the panel while the pointer is over the pet and closes it a moment after it has left both.</summary>
    void CheckPointer()
    {
        Native.GetCursorPos(out var pointer);
        const int margin = 5;
        if (pet.Box.Contains(pointer, margin) && Mouse.LeftButton == MouseButtonState.Released)
        {
            ShowPanel();
            return;
        }
        if (!panel.IsVisible) return;
        if (panel.Box.Contains(pointer, margin) || pet.Box.Contains(pointer, margin)) outsideSince = DateTime.MaxValue;
        else if (outsideSince == DateTime.MaxValue) outsideSince = DateTime.Now;
        else if (DateTime.Now - outsideSince > TimeSpan.FromSeconds(0.4)) HidePanel();
    }

    /// <summary>Beside the pet, on whichever side has room.</summary>
    void PlacePanel()
    {
        var home = pet.Box;
        var size = panel.Box;
        var area = Forms.Screen.FromHandle(pet.Handle).WorkingArea;
        var gap = (int)(8 * Paint.Dpi(view));
        int right = home.Right + gap, left = home.Left - gap - size.Width;
        var x = right + size.Width <= area.Right - gap ? right : left >= area.Left + gap ? left : Clamp(right, area.Left + gap, area.Right - gap - size.Width);
        var y = Clamp((home.Top + home.Bottom - size.Height) / 2, area.Top + gap, area.Bottom - gap - size.Height);
        if (x != size.Left || y != size.Top) Native.Move(panel.Handle, x, y);
    }

    void TogglePicker() => TogglePicker(null);

    /// <summary>Opens next to the pet, or above the taskbar when asked for from there.</summary>
    void TogglePicker(System.Drawing.Point? near)
    {
        if (picker.IsVisible)
        {
            picker.Hide();
            return;
        }
        HidePanel();
        store.Look.Refresh();
        picker.Show();
        picker.UpdateLayout();
        var size = picker.Box;
        var home = pet.Box;
        var gap = (int)(8 * Paint.Dpi(view));
        var area = near is { } point ? Forms.Screen.FromPoint(point).WorkingArea : Forms.Screen.FromHandle(pet.Handle).WorkingArea;
        var (x, y) = near is { } from ? (from.X - size.Width / 2, area.Bottom)
            : (home.Right + gap + size.Width <= area.Right ? home.Right + gap : home.Left - gap - size.Width, home.Bottom - size.Height);
        Native.Move(picker.Handle, Clamp(x, area.Left + gap, area.Right - gap - size.Width), Clamp(y, area.Top + gap, area.Bottom - gap - size.Height));
        picker.Activate();
    }

    static int Clamp(int value, int low, int high) => Math.Max(low, Math.Min(value, high));
}
