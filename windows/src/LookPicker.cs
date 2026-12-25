using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace AgentPet;

/// <summary>Themes along the top, the chosen theme's pets below.</summary>
sealed class LookPicker : UserControl
{
    const double Gap = 8;
    readonly Look look;

    public LookPicker(Look look)
    {
        this.look = look;
        Width = 536;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        look.Changed += Build;
        Build();
    }

    public Action? QuitWanted { get; init; }

    void Build()
    {
        var kit = new Kit(look.PanelTheme);
        var colors = kit.Colors;
        var pets = look.Theme.Pets;
        var name = new Border { Background = Paint.Brush(colors.Desk), Padding = new Thickness(10, 0, 10, 0), Child = kit.Title(look.Pet.Name) };
        if (look.Theme.Id.StartsWith("pictures/", StringComparison.Ordinal)) name.MaxWidth = 228;
        ((FrameworkElement)name.Child).VerticalAlignment = VerticalAlignment.Center;
        var quit = kit.IconButton(Icon.Power, "退出 Agent Pet", 26, () => QuitWanted?.Invoke());
        quit.VerticalAlignment = VerticalAlignment.Center;
        var title = Kit.Columns((name, false), (new Border(), true), (quit, false));
        title.Margin = new Thickness(12, kit.TitleInset, 14, 0);
        var line = kit.Rule();
        line.VerticalAlignment = VerticalAlignment.Bottom;
        var titleBar = new Grid { Height = 46, Children = { new TitleStripes(kit.Theme), title, line } };

        var tabs = Kit.Columns([.. look.Themes.Select((theme, index) =>
        {
            var selected = theme == look.Theme;
            var label = kit.Text(theme.Name, colors.Ink, true, limit: 1);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var tab = kit.Tab(label, theme.Name, selected, selected ? 38 : 30, () => look.Choose(theme));
            tab.Margin = new Thickness(index == 0 ? 0 : 6, 0, 0, tab.Margin.Bottom);
            return ((UIElement)tab, true);
        })]);
        // Keep all four characters readable in the bitmap font when personal tabs are present.
        var pencil = look.Themes.FindIndex(theme => theme.Id == "pencil");
        if (pencil >= 0 && look.Themes.Count > 5) tabs.ColumnDefinitions[pencil].Width = new GridLength(94);
        (tabs.Height, tabs.Margin) = (46, new Thickness(14, 0, 14, 0));
        Panel.SetZIndex(tabs, 1);

        // The task galleries share a compact, single-row layout.
        var icons = pets.Count == 1 ? pets[0] as StatusPet : null;
        Height = icons != null ? double.NaN : 432;
        var cells = icons == null ? PetGrid(kit) : StatusGallery(kit, icons);
        var top = kit.Rule();
        top.VerticalAlignment = VerticalAlignment.Top;
        var page = new Grid { Background = Paint.Brush(colors.Paper), Children = { cells, top } };
        DockPanel.SetDock(titleBar, Dock.Top);
        DockPanel.SetDock(tabs, Dock.Top);
        Content = new WindowFrame(kit.Theme, new DockPanel { Children = { titleBar, tabs, page } });
    }

    FrameworkElement StatusGallery(Kit kit, StatusPet icons)
    {
        var row = new UniformGrid { Columns = icons.Choices.Count, Height = 126, Margin = new Thickness(9, 14, 9, 14) };
        if (kit.Theme.Id == "nai")
        {
            var reset = new MenuItem { Header = "恢复自动切换", IsEnabled = icons.HasExplicitDefault };
            reset.Click += (_, _) => look.ResetNaiDefault();
            row.ContextMenu = new ContextMenu { Items = { reset } };
        }
        foreach (var state in icons.Choices)
        {
            var name = state switch
            {
                TaskIcon.Active => "奶龙敲键盘",
                TaskIcon.Attention => icons.IsOtto ? "滚木" : "奶龙举双爪",
                TaskIcon.Answers => icons.IsOtto ? "吹唢呐" : "捧腹奶蛙",
                TaskIcon.Chestnut => "栗子头",
                _ => icons.IsOtto ? "说的道理" : "绿眼奶蛋"
            };
            var selected = state == icons.DefaultIcon;
            var button = new PressButton(kit.Theme, null, false)
            {
                Content = new StatusImage(icons, state, 90), Named = name, IsChosenPet = selected,
                Action = () => look.Choose(state), Margin = new Thickness(Gap / 2),
                Height = kit.Theme.Id is "nai" or "otto" ? 110 : 96
            };
            AutomationProperties.SetItemStatus(button, selected ? "已设为常态" : "设为常态");
            row.Children.Add(button);
        }
        return row;
    }

    FrameworkElement PetGrid(Kit kit)
    {
        var pets = look.Theme.Pets;
        // Nine pets stand three by three; the pixel theme's 24 fit six by four at half the size.
        var isCrowd = pets.Count > 9;
        var (columns, scale, height) = isCrowd ? (6, 0.5714, 66) : (3, 0.96, 94);
        var cells = new UniformGrid
        {
            Columns = columns, Margin = new Thickness(14 - Gap / 2), VerticalAlignment = VerticalAlignment.Center
        };
        foreach (var pet in pets)
        {
            var portrait = new PetPortrait(pet, scale) { HorizontalAlignment = HorizontalAlignment.Center };
            cells.Children.Add(new PressButton(kit.Theme, null, false)
            {
                Content = portrait, Named = pet.Name, ToolTip = pet.Name,
                Action = () => look.Choose(pet), IsChosenPet = pet == look.Pet,
                Height = height, Margin = new Thickness(Gap / 2)
            });
        }
        return cells;
    }
}
