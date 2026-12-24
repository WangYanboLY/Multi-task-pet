using System;
using System.Drawing;
using System.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace AgentPet;

/// <summary>The icon by the clock.</summary>
sealed class Tray : IDisposable
{
    static readonly string[] Cat =
    [
        "##..........##", "###........###", "####......####", "##############", "##############", "###..####..###",
        "###..####..###", "###..####..###", "##############", "######..######", ".############.", "..##########.."
    ];

    readonly Forms.NotifyIcon icon;

    public Tray(Action<System.Drawing.Point?> clicked)
    {
        icon = new Forms.NotifyIcon { Text = "Agent Pet", Icon = Draw(), Visible = true };
        icon.MouseUp += (_, _) => clicked(Forms.Cursor.Position);
        SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
    }

    /// <summary>Names the source and the reason. Falls back to a balloon on a Windows without proper notifications.</summary>
    public void Announce(AgentTask task)
    {
        var title = $"{Sources.Label(task.Source, task.Id)} · {task.Reason ?? "有新回答"}";
        if (!Notifications.Show(title, task.DisplayTitle, Links.ForTask(task.Id, task.Source, task.Url)))
            icon.ShowBalloonTip(5000, title, task.DisplayTitle, Forms.ToolTipIcon.None);
    }

    void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General) icon.Icon = Draw();
    }

    /// <summary>A cat face that follows the taskbar's light or dark color.</summary>
    static System.Drawing.Icon Draw()
    {
        var isLight = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 1) is 1;
        var size = Forms.SystemInformation.SmallIconSize.Width;
        var unit = Math.Max(1, size / 14);
        using var picture = new Bitmap(size, size);
        using (var canvas = Graphics.FromImage(picture))
        using (var ink = new SolidBrush(isLight ? Color.Black : Color.White))
            for (var y = 0; y < Cat.Length; y++)
                for (var x = 0; x < Cat[y].Length; x++)
                    if (Cat[y][x] == '#') canvas.FillRectangle(ink, (size - 14 * unit) / 2 + x * unit, (size - 12 * unit) / 2 + y * unit, unit, unit);
        return System.Drawing.Icon.FromHandle(picture.GetHicon());
    }

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
        icon.Dispose();
    }
}
