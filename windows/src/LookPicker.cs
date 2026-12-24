using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AgentPet;

/// <summary>Themes along the top, the chosen theme's pets below.</summary>
sealed class LookPicker : UserControl
{
    readonly Look look;

    public LookPicker(Look look)
    {
        this.look = look;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        look.Changed += Build;
        Build();
    }

    public Action? QuitWanted { get; init; }

    void Build()
    {
        var kit = new Kit(look.Theme);
        var colors = kit.Colors;
        var pets = look.Theme.Pets;
        // Nine pets make a square; a bigger family gets smaller cells and more columns.
        var (columns, scale) = pets.Count <= 9 ? (3, 0.857) : (6, 0.571);

        var name = new Border { Background = Paint.Brush(colors.Desk), Padding = new Thickness(10, 0, 10, 0), Child = kit.Text(look.Pet.Name, colors.Ink, true, 2, 1) };
        ((FrameworkElement)name.Child).VerticalAlignment = VerticalAlignment.Center;
        var quit = kit.IconButton(Icon.Power, "退出 Agent Pet", 26, () => QuitWanted?.Invoke());
        quit.VerticalAlignment = VerticalAlignment.Center;
        var title = Kit.Columns((name, false), (new Border(), true), (quit, false));
        title.Margin = new Thickness(12, 0, 14, 0);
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
        (tabs.Height, tabs.Margin) = (46, new Thickness(14, 0, 14, 0));
        Panel.SetZIndex(tabs, 1);

        var cells = new WrapPanel { Margin = new Thickness(9, 9, 9, 9), Width = columns * (120 * scale + 10) };
        foreach (var pet in pets)
        {
            var selected = pet == look.Pet;
            var portrait = new PetPortrait(pet, scale) { HorizontalAlignment = HorizontalAlignment.Center };
            var cell = kit.Button(portrait, pet.Name, () => look.Choose(pet), selected ? colors.Running : null, selected);
            (cell.Width, cell.Height, cell.Margin, cell.ToolTip) = (120 * scale, 98 * scale, new Thickness(5), pet.Name);
            cells.Children.Add(cell);
        }
        var top = kit.Rule();
        top.VerticalAlignment = VerticalAlignment.Top;
        var page = new Grid { Background = Paint.Brush(colors.Paper), Children = { cells, top } };

        Content = new WindowFrame(kit.Theme, new StackPanel { Children = { titleBar, tabs, page } });
    }
}
