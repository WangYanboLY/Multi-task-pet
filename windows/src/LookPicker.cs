using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace AgentPet;

/// <summary>Themes along the top, the chosen theme's pets below.</summary>
sealed class LookPicker : UserControl
{
    const double Gap = 8;
    readonly Look look;

    public LookPicker(Look look)
    {
        this.look = look;
        (Width, Height) = (536, 432);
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
        var name = new Border { Background = Paint.Brush(colors.Desk), Padding = new Thickness(10, 0, 10, 0), Child = kit.Title(look.Pet.Name) };
        if (look.Theme.Id.StartsWith("pictures/", StringComparison.Ordinal)) name.MaxWidth = 228;
        ((FrameworkElement)name.Child).VerticalAlignment = VerticalAlignment.Center;
        var quit = kit.IconButton(Icon.Power, "退出 Agent Pet", 26, () => QuitWanted?.Invoke());
        quit.VerticalAlignment = VerticalAlignment.Center;
        var title = Kit.Columns((name, false), (new Border(), true), (quit, false));
        title.Margin = new Thickness(12, kit.Theme.Shape is Shape.Ink or Shape.Honey ? 6 : 0, 14, 0);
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

        FrameworkElement cells = pets.Count == 1 && pets[0] is StatusPet icons
            ? StatusGallery(kit, icons) : PetGrid(kit);
        var top = kit.Rule();
        top.VerticalAlignment = VerticalAlignment.Top;
        var page = new Grid { Background = Paint.Brush(colors.Paper), Children = { cells, top } };
        DockPanel.SetDock(titleBar, Dock.Top);
        DockPanel.SetDock(tabs, Dock.Top);
        Content = new WindowFrame(kit.Theme, new DockPanel { Children = { titleBar, tabs, page } });
    }

    UIElement StatusCard(Kit kit, ImageSource image, string name, string caption, Color color)
    {
        var title = kit.Text(name, kit.Colors.Ink, true, 1.15);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        var label = new Border
        {
            Background = Paint.Brush(color), CornerRadius = new CornerRadius(16), Padding = new Thickness(12, 4, 12, 4),
            HorizontalAlignment = HorizontalAlignment.Center, Child = kit.Text(caption, kit.Colors.Ink, true)
        };
        return new Border
        {
            Background = Paint.Brush(kit.Colors.Card), Margin = new Thickness(5, 0, 5, 0),
            CornerRadius = new CornerRadius(20), Padding = new Thickness(0, 16, 0, 16),
            Child = Kit.Column(8, PetArt.StatusIcon(image, 92), title, label)
        };
    }

    FrameworkElement StatusGallery(Kit kit, StatusPet icons)
    {
        var header = kit.Text("同一只桌宠，随任务状态切换", kit.Colors.Ink, true, 1.25);
        var note = kit.Text("有未读回答时，优先显示奶蛙。", kit.Colors.Muted);
        header.HorizontalAlignment = note.HorizontalAlignment = HorizontalAlignment.Center;
        var cards = new UniformGrid { Columns = 3, Margin = new Thickness(9, 0, 9, 0) };
        cards.Children.Add(StatusCard(kit, icons.Active, "原版奶龙", "有任务", kit.Colors.Running));
        cards.Children.Add(StatusCard(kit, icons.Answers, "捧腹奶蛙", "有新回答", kit.Colors.Answers));
        cards.Children.Add(StatusCard(kit, icons.Quiet, "绿眼奶蛋", "空闲", kit.Colors.Desk));
        var gallery = Kit.Column(22, header, cards, note);
        gallery.VerticalAlignment = VerticalAlignment.Center;
        return gallery;
    }

    FrameworkElement PetGrid(Kit kit)
    {
        var pets = look.Theme.Pets;
        // Nine pets stand three by three; the pixel theme's 24 fit six by four at half the size.
        var isCrowd = pets.Count > 9;
        var (columns, scale, height) = isCrowd ? (6, 0.5714, 66) : (3, 0.96, 94);
        var cells = new UniformGrid { Columns = columns, Margin = new Thickness(14 - Gap / 2), VerticalAlignment = VerticalAlignment.Center };
        foreach (var pet in pets)
        {
            var portrait = new PetPortrait(pet, scale) { HorizontalAlignment = HorizontalAlignment.Center };
            cells.Children.Add(new PressButton(kit.Theme, null, false)
            {
                Content = portrait, Named = pet.Name, ToolTip = pet.Name, Action = () => look.Choose(pet), IsChosenPet = pet == look.Pet,
                Height = height, Margin = new Thickness(Gap / 2)
            });
        }
        return cells;
    }
}
