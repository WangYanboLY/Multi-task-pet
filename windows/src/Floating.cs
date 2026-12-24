using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace AgentPet;

/// <summary>A borderless window above the others that leaves the keyboard where it is.</summary>
sealed class Floating : Window
{
    readonly bool takesFocus;

    public Floating(UIElement content, bool takesFocus)
    {
        this.takesFocus = takesFocus;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowInTaskbar = false;
        ShowActivated = takesFocus;
        Topmost = true;
        Title = "Agent Pet";
        Content = content;
        new WindowInteropHelper(this).EnsureHandle();
    }

    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    /// <summary>Where the window is, in device pixels.</summary>
    public Native.Box Box
    {
        get
        {
            Native.GetWindowRect(Handle, out var box);
            return box;
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Native.MakeFloating(Handle, false);
        HwndSource.FromHwnd(Handle)!.AddHook(OnMessage);
    }

    /// <summary>Only a click into a text field may bring the keyboard here.</summary>
    IntPtr OnMessage(IntPtr window, int message, IntPtr wide, IntPtr extra, ref bool handled)
    {
        if (message != Native.MouseActivate || takesFocus || IsOverText()) return IntPtr.Zero;
        handled = true;
        return new IntPtr(Native.NoActivate);
    }

    bool IsOverText()
    {
        for (var part = InputHitTest(Mouse.GetPosition(this)) as DependencyObject; part != null; part = VisualTreeHelper.GetParent(part))
            if (part is TextBox) return true;
        return false;
    }
}
