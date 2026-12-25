using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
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
    readonly AnswerCue cue = new();
    readonly DispatcherTimer reactionEnd = new(DispatcherPriority.Render);
    readonly DateTimeOffset launched = DateTimeOffset.Now;
    /// <summary>The answers and requests already announced. Null until the first look.</summary>
    HashSet<string>? announced;
    DateTime outsideSince = DateTime.MaxValue;

    public PetApp()
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        store.Tasks.Reload();
        store.Library.Reload();
        void PrepareCue()
        {
            if (store.Look.Pet is StatusPet { AnswerSound: { } path }) cue.Prepare(path);
        }
        PrepareCue();
        store.Look.Changed += PrepareCue;
        store.PlayAnswer += cue.Play;
        store.StopAnswer += cue.Stop;

        dashboard = new Dashboard(store)
        {
            Closed = HidePanel, LookWanted = () => TogglePicker(), QuitWanted = Shutdown, Launch = Launch,
            Changed = RefreshPet, ReloadWanted = Reload
        };
        view = new PetView(store) { Pointed = dashboard.Show };
        pet = new Floating(view, false);
        panel = new Floating(dashboard, false);
        picker = new Floating(new LookPicker(store.Look) { QuitWanted = Shutdown }, true);
        tray = new Tray(TogglePicker, Open);

        store.Look.Changed += dashboard.Dress;
        store.Look.Changed += RefreshPet;
        store.Look.Changed += KeepPickerOnScreen;
        reactionEnd.Tick += (_, _) => RefreshPet();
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
        SystemEvents.DisplaySettingsChanged += OnScreensChanged;
        DispatcherUnhandledException += (_, e) =>
        {
            // One picture or file that fails is no reason for the pet to disappear.
            try { File.WriteAllText(Storage.PathOf("app-error.log"), $"{DateTime.Now:s}\n{e.Exception}\n"); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            e.Handled = true;
        };
        Exit += (_, _) =>
        {
            SystemEvents.DisplaySettingsChanged -= OnScreensChanged;
            reactionEnd.Stop();
            cue.Dispose();
            tray.Dispose();
            collector.Dispose();
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        collector.Start();
        // The window only knows its size once it is shown, so it stays invisible until it stands in its corner.
        pet.Opacity = 0;
        pet.Show();
        pet.UpdateLayout();
        var area = Forms.Screen.PrimaryScreen.WorkingArea;
        var box = pet.Box;
        var margin = (int)(28 * Paint.Dpi(view));
        Native.Move(pet.Handle, area.Right - box.Width - margin, area.Bottom - box.Height - margin);
        pet.Opacity = 1;
        Reload();
    }

    /// <summary>Fetches the pet back when the screen it stood on got smaller or went away.</summary>
    void OnScreensChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        var box = pet.Box;
        var area = Forms.Screen.FromHandle(pet.Handle).WorkingArea;
        Native.Move(pet.Handle, Clamp(box.Left, area.Left, area.Right - box.Width), Clamp(box.Top, area.Top, area.Bottom - box.Height));
    }, DispatcherPriority.ApplicationIdle);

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
        RefreshPet();
        if (panel.IsVisible) dashboard.Refresh();
    }

    /// <summary>Use the original deadline even if a poll or a click refreshes the windows.</summary>
    void RefreshPet()
    {
        store.UpdateReaction();
        reactionEnd.Stop();
        var remaining = store.Reaction.Remaining;
        if (remaining > TimeSpan.Zero)
        {
            reactionEnd.Interval = TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds));
            reactionEnd.Start();
        }
        view.Refresh();
    }

    /// <summary>Tells the user once about every new answer and request.</summary>
    void Announce()
    {
        static string Key(AgentTask task) => $"{task.Id} {task.AnswerRevision} {task.Reason}";
        var waiting = store.Tasks.Tasks.Where(task => task.Lane is "answers" or "attention" && Sources.IsKnown(task.Source)).ToList();
        var ready = announced != null;
        if (announced == null)
        {
            // Whatever is already there when the pet starts is not news, nor is what an old snapshot left out.
            if (store.Tasks.GeneratedAt > launched) announced = [.. waiting.Select(Key)];
        }
        else foreach (var task in waiting.Where(task => announced.Add(Key(task)) && store.Unread(task))) tray.Announce(task);
        // This comes last: showing a notification can take a moment, and the three seconds start here.
        store.ObserveAnswers(waiting, launched, ready);
    }

    /// <summary>Opens a conversation the user picked from a notification.</summary>
    void Open(AgentTask task)
    {
        if (Links.ForTask(task.Id, task.Source, task.Url) is { } link && Launch(link))
        {
            if (task.Lane == Lanes.Key(Lane.Answers)) store.Finish([task]);
            RefreshPet();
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
        dashboard.Reopen();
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
        var area = Forms.Screen.FromHandle(pet.Handle).WorkingArea;
        var gap = (int)(8 * Paint.Dpi(view));
        dashboard.Height = Math.Min(Dashboard.PanelSize.Height, (area.Height - 2 * gap) / Paint.Dpi(view));
        var size = panel.Box;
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

    /// <summary>A taller page grows downward, so the tabs stay where they are while there is room below.</summary>
    void KeepPickerOnScreen()
    {
        if (!picker.IsVisible) return;
        picker.UpdateLayout();
        var box = picker.Box;
        var lowest = Forms.Screen.FromHandle(picker.Handle).WorkingArea.Bottom - (int)(8 * Paint.Dpi(view)) - box.Height;
        if (box.Top > lowest) Native.Move(picker.Handle, box.Left, lowest);
    }

    static int Clamp(int value, int low, int high) => Math.Max(low, Math.Min(value, high));
}
