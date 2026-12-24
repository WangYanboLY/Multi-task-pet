using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgentPet;

enum Icon { Refresh, Close, Power, Right, Down, Up, Open, Check, Alert, Search }

/// <summary>
/// The parts every window is built from. Each part draws itself in the current theme,
/// so the windows only say what a part is for.
/// </summary>
sealed class Kit(Theme theme)
{
    public Theme Theme => theme;
    public Palette Colors => theme.Colors;

    public FrameworkElement Text(string text, Color color, bool bold = false, double scale = 1, int limit = 0) =>
        new Label(theme, text, color, bold, scale, limit);

    public FrameworkElement Icon(Icon icon, Color color) => new IconArt(theme, icon, color);

    public PressButton Button(UIElement content, string name, Action action, Color? fill = null, bool sunken = false) =>
        new(theme, fill ?? Colors.Card, sunken) { Content = content, ToolTip = null, Action = action, Named = name };

    /// <summary>A small square button with only an icon, which its tooltip explains.</summary>
    public PressButton IconButton(Icon icon, string name, double size, Action action, Color? fill = null)
    {
        var button = Button(Icon(icon, fill == null ? Colors.Ink : Colors.LaneInk), name, action, fill);
        (button.Width, button.Height, button.ToolTip) = (size, size, name);
        return button;
    }

    public PressButton Checkbox(bool isOn, string name, Action action)
    {
        var mark = Icon(AgentPet.Icon.Check, isOn ? Colors.LaneInk : System.Windows.Media.Colors.Transparent);
        return new PressButton(theme, isOn ? Colors.Running : Colors.Card, false)
        {
            Content = mark, Action = action, Named = name, ToolTip = name, Width = 18, Height = 18, Radius = 6, Depth = 0,
            Margin = new Thickness(0, 3, 0, 3), VerticalAlignment = VerticalAlignment.Top
        };
    }

    /// <summary>Text or rows that react to a click without looking like a button.</summary>
    public PressButton Plain(UIElement content, string name, Action? action) =>
        new(theme, null, false) { Content = content, Action = action, Named = name, HorizontalContentAlignment = HorizontalAlignment.Stretch };

    public FrameworkElement Boxed(UIElement content, Color fill, Thickness padding, bool lifted = false, double radius = 12) =>
        new Box(theme, fill, lifted ? 3 : 0, radius) { Child = new Border { Padding = padding, Child = content } };

    public FrameworkElement Badge(Lane lane, int count, double diameter) => new BadgeArt(theme, lane, count, diameter);

    /// <summary>A plain count next to a label, filled with the color of its lane.</summary>
    public FrameworkElement Chip(int count, Lane? lane) =>
        Boxed(Text(count.ToString(), lane == null ? Colors.Card : Colors.LaneInk), lane is { } counted ? theme.Of(counted) : Colors.Ink,
              new Thickness(6, theme.IsPixel ? 2 : 1, 6, theme.IsPixel ? 2 : 1), radius: 9);

    public PressButton Tab(UIElement content, string name, bool selected, double height, Action action) =>
        new(theme, null, false)
        {
            Content = content, Action = action, Named = name, Height = height, TabFill = selected ? Colors.Paper : Colors.Desk,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, selected ? -2 : 0)
        };

    public FrameworkElement Rule(bool faint = false) => new RuleArt(theme, faint);

    public static StackPanel Row(double spacing, params UIElement[] children) => Stack(Orientation.Horizontal, spacing, children);
    public static StackPanel Column(double spacing, params UIElement[] children) => Stack(Orientation.Vertical, spacing, children);

    static StackPanel Stack(Orientation orientation, double spacing, UIElement[] children)
    {
        var stack = new StackPanel { Orientation = orientation };
        foreach (var child in children)
        {
            if (stack.Children.Count > 0 && child is FrameworkElement element)
            {
                var margin = element.Margin;
                if (orientation == Orientation.Horizontal) margin.Left += spacing; else margin.Top += spacing;
                element.Margin = margin;
            }
            if (orientation == Orientation.Horizontal && child is FrameworkElement { VerticalAlignment: VerticalAlignment.Stretch } item)
                item.VerticalAlignment = VerticalAlignment.Center;
            stack.Children.Add(child);
        }
        return stack;
    }

    /// <summary>Cells next to each other: "auto" sized ones and, for every star, one that takes the rest.</summary>
    public static Grid Columns(params (UIElement Child, bool Fills)[] cells)
    {
        var grid = new Grid();
        foreach (var (child, fills) in cells)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = fills ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            Grid.SetColumn(child, grid.Children.Count);
            grid.Children.Add(child);
        }
        return grid;
    }
}

/// <summary>Text in the theme's lettering. Breaks lines and shortens itself to <c>limit</c> lines.</summary>
sealed class Label : FrameworkElement
{
    readonly Theme theme;
    readonly string text;
    readonly Color color;
    readonly bool bold;
    readonly double scale;
    readonly int limit;
    FormattedText? smooth;
    PixelFont? font;
    List<List<string>> lines = [];

    public Label(Theme theme, string text, Color color, bool bold, double scale, int limit)
    {
        (this.theme, this.text, this.color, this.bold, this.scale, this.limit) = (theme, text, color, bold, scale, limit);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        HorizontalAlignment = HorizontalAlignment.Left;
    }

    protected override Size MeasureOverride(Size available)
    {
        var dpi = Paint.Dpi(this);
        if (!theme.IsPixel)
        {
            smooth = Lettering.Format(text, color, bold, 13.5 * scale, dpi);
            if (limit > 0) (smooth.MaxLineCount, smooth.Trimming) = (limit, TextTrimming.CharacterEllipsis);
            if (!double.IsInfinity(available.Width)) smooth.MaxTextWidth = Math.Max(1, available.Width);
            return new Size(Math.Min(Math.Ceiling(smooth.Width), available.Width), Math.Ceiling(smooth.Height));
        }
        font = PixelFont.For(dpi * scale);
        var unit = font.Zoom / dpi;
        lines = font.Lines(text, bold, double.IsInfinity(available.Width) ? int.MaxValue : (int)(available.Width / unit), limit);
        var width = lines.Max(line => font.Width(line, bold)) * unit;
        return new Size(Math.Min(width, available.Width), (lines.Count * font.Height + (lines.Count - 1) * font.Leading) * unit);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (smooth != null) dc.DrawText(smooth, default);
        if (font == null) return;
        var unit = font.Zoom / Paint.Dpi(this);
        int width = lines.Max(line => font.Width(line, bold)) + font.Height, height = lines.Count * (font.Height + font.Leading);
        var pixels = new int[width * height];
        var ink = color.A << 24 | color.R << 16 | color.G << 8 | color.B;
        for (var row = 0; row < lines.Count; row++)
        {
            var x = 0;
            foreach (var element in lines[row])
            {
                var glyph = font[element];
                foreach (var run in glyph.Runs)
                {
                    var y = row * (font.Height + font.Leading) + run.Y;
                    if (y < 0 || y >= height) continue;
                    for (var dot = Math.Max(0, x + run.X); dot < Math.Min(width, x + run.X + run.Length + (bold ? font.Weight : 0)); dot++)
                        pixels[y * width + dot] = ink;
                }
                x += glyph.Advance + (bold ? font.Weight : 0);
            }
        }
        var picture = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        dc.DrawImage(picture, new Rect(0, 0, width * unit, height * unit));
    }
}

/// <summary>A themed box around one child.</summary>
sealed class Box(Theme theme, Color fill, double depth, double radius) : Decorator
{
    protected override void OnRender(DrawingContext dc) =>
        Shapes.Box(dc, theme, new Rect(RenderSize), fill, depth, radius, Paint.Dpi(this));
}

/// <summary>Lifts off its shadow and sinks into it while pressed.</summary>
sealed class PressButton : Button
{
    static readonly ControlTemplate Bare = MakeTemplate();

    readonly Theme theme;
    readonly Color? fill;
    readonly bool sunken;

    public PressButton(Theme theme, Color? fill, bool sunken)
    {
        (this.theme, this.fill, this.sunken) = (theme, fill, sunken);
        Template = Bare;
        // Taking focus would pull the keyboard away from the window the user is typing in.
        Focusable = false;
        Click += (_, _) => Action?.Invoke();
        Sink();
    }

    public Action? Action { get; init; }
    public double Depth { get; init; } = 2;
    public double Radius { get; init; } = 12;
    /// <summary>Draws a tab that opens into the page below it.</summary>
    public Color? TabFill { get; init; }
    public string Named { init => AutomationProperties.SetName(this, value); }

    bool IsDown => sunken || (IsPressed && fill != null);

    protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsPressedChanged(e);
        Sink();
        InvalidateVisual();
    }

    void Sink() => RenderTransform = IsDown ? new TranslateTransform(theme.IsPixel ? 2 : 0, 2) : Transform.Identity;

    protected override void OnRender(DrawingContext dc)
    {
        var rect = new Rect(RenderSize);
        var dpi = Paint.Dpi(this);
        if (TabFill is { } tab)
        {
            dc.PushClip(new RectangleGeometry(rect));
            Shapes.Box(dc, theme, new Rect(0, 0, rect.Width, rect.Height + (theme.IsPixel ? 6 : 14)), tab, 0, Radius, dpi);
            dc.Pop();
        }
        else if (fill is { } color) Shapes.Box(dc, theme, rect, color, IsDown ? 0 : Depth, Radius, dpi);
        // Transparent, but still there to be clicked.
        else dc.DrawRectangle(Brushes.Transparent, null, rect);
    }

    static ControlTemplate MakeTemplate()
    {
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetBinding(HorizontalAlignmentProperty, new System.Windows.Data.Binding(nameof(HorizontalContentAlignment)) { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = content };
        template.Seal();
        return template;
    }
}

sealed class RuleArt : FrameworkElement
{
    readonly Theme theme;
    readonly bool faint;

    public RuleArt(Theme theme, bool faint)
    {
        (this.theme, this.faint) = (theme, faint);
        Height = theme.IsPixel ? 2 : Shapes.Line;
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext dc) =>
        dc.DrawRectangle(Paint.Brush(theme.Colors.Ink, faint ? 0.16 : 1), null, new Rect(RenderSize));
}

sealed class BadgeArt : FrameworkElement
{
    readonly Theme theme;
    readonly Lane lane;
    readonly int count;

    public BadgeArt(Theme theme, Lane lane, int count, double diameter)
    {
        (this.theme, this.lane, this.count) = (theme, lane, count);
        Width = Height = diameter;
    }

    protected override void OnRender(DrawingContext dc) =>
        PetArt.Badge(dc, theme, lane, count, new Point(Width / 2, Height / 2), Width, Paint.Dpi(this));
}

sealed class IconArt : FrameworkElement
{
    static readonly Dictionary<Icon, string[]> Pixels = new()
    {
        [Icon.Refresh] = ["..####.#", ".#....##", "#....###", "#.......", "#......#", "#......#", ".#....#.", "..####.."],
        [Icon.Close] = ["#.....#", "##...##", ".##.##.", "..###..", ".##.##.", "##...##", "#.....#"],
        [Icon.Power] = ["...##...", ".#.##.#.", "#..##..#", "#..##..#", "#......#", "#......#", ".#....#.", "..####.."],
        [Icon.Right] = ["#...", "##..", "###.", "####", "###.", "##..", "#..."],
        [Icon.Down] = ["#######", ".#####.", "..###..", "...#..."],
        [Icon.Up] = ["...#...", "..###..", ".#####.", "#######", "..###..", "..###..", "..###.."],
        [Icon.Open] = [".#####", "....##", "...#.#", "..#..#", ".#....", "#....."],
        [Icon.Check] = ["......#", ".....##", "#...##.", "##.##..", ".###...", "..#...."],
        [Icon.Alert] = ["##", "##", "##", "##", "..", "##"],
        [Icon.Search] = [".####...", "#....#..", "#....#..", "#....#..", "#....#..", ".#####..", ".....##.", "......##"]
    };

    /// <summary>The same icons as strokes in a square of side 1. "A" segments are arcs.</summary>
    static readonly Dictionary<Icon, string> Strokes = new()
    {
        [Icon.Refresh] = "M0.895,0.356 A0.42,0.42 0 1 1 0.573,0.086 M0.38,-0.06 L0.62,0.09 L0.46,0.32",
        [Icon.Close] = "M0.1,0.1 L0.9,0.9 M0.9,0.1 L0.1,0.9",
        [Icon.Power] = "M0.77,0.178 A0.42,0.42 0 1 1 0.23,0.178 M0.5,0 L0.5,0.5",
        [Icon.Right] = "M0.1,0.05 L0.9,0.5 L0.1,0.95",
        [Icon.Down] = "M0.05,0.1 L0.5,0.9 L0.95,0.1",
        [Icon.Up] = "M0.5,1 L0.5,0.08 M0.1,0.48 L0.5,0.08 L0.9,0.48",
        [Icon.Open] = "M0.12,0.88 L0.86,0.14 M0.3,0.1 L0.9,0.1 L0.9,0.7",
        [Icon.Check] = "M0.05,0.55 L0.38,0.88 L0.98,0.12",
        [Icon.Alert] = "M0.5,0 L0.5,0.62 M0.5,0.96 L0.5,1",
        [Icon.Search] = "M0.76,0.4 A0.36,0.36 0 1 1 0.04,0.4 A0.36,0.36 0 1 1 0.76,0.4 M0.66,0.66 L0.98,0.98"
    };

    readonly Theme theme;
    readonly Icon icon;
    readonly Color color;

    public IconArt(Theme theme, Icon icon, Color color)
    {
        (this.theme, this.icon, this.color) = (theme, icon, color);
        var rows = Pixels[icon];
        (Width, Height) = theme.IsPixel ? (rows[0].Length * 2, rows.Length * 2)
            : (icon == Icon.Right ? 6 : icon == Icon.Alert ? 4 : 12, icon == Icon.Down ? 6 : 12);
        HorizontalAlignment = HorizontalAlignment.Center;
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!theme.IsPixel)
        {
            var strokes = Geometry.Parse(Strokes[icon]).Clone();
            strokes.Transform = new ScaleTransform(Width, Height);
            dc.DrawGeometry(null, Paint.Pen(color, 1.9), strokes);
            return;
        }
        var unit = Paint.Snap(2, Paint.Dpi(this));
        var rows = Pixels[icon];
        for (var y = 0; y < rows.Length; y++)
            for (var x = 0; x < rows[y].Length; x++)
                if (rows[y][x] == '#') dc.DrawRectangle(Paint.Brush(color), null, new Rect(x * unit, y * unit, unit, unit));
    }
}

/// <summary>The outer frame shared by every window: backdrop, content cut to its outline, and a rim on top.</summary>
sealed class WindowFrame : Grid
{
    /// <summary>Room for the shadow to the right and below.</summary>
    const double Shadow = 6, Border = 4;

    public WindowFrame(Theme theme, UIElement content)
    {
        var holder = new Border { Margin = new Thickness(Border, Border, Border + Shadow, Border + Shadow), Child = content };
        holder.SizeChanged += (_, _) =>
        {
            var inside = new Rect(holder.RenderSize);
            holder.Clip = theme.IsPixel ? Shapes.StairsClip(inside, 2, Paint.Snap(2, Paint.Dpi(this))) : Shapes.Outline(theme.Shape, inside, 20);
        };
        Children.Add(new Layer(theme, false));
        Children.Add(holder);
        Children.Add(new Layer(theme, true));
    }

    sealed class Layer : FrameworkElement
    {
        readonly Theme theme;
        readonly bool isRim;

        public Layer(Theme theme, bool isRim)
        {
            (this.theme, this.isRim) = (theme, isRim);
            IsHitTestVisible = !isRim;
        }

        protected override void OnRender(DrawingContext dc)
        {
            var dpi = Paint.Dpi(this);
            var colors = theme.Colors;
            var outer = new Rect(0, 0, ActualWidth - Shadow, ActualHeight - Shadow);
            var inner = Paint.Inset(outer, Border);
            if (theme.IsPixel)
            {
                if (isRim) return;
                double step = Paint.Snap(2, dpi), drop = Paint.Snap(Shadow, dpi);
                Shapes.Stairs(dc, Rect.Offset(outer, drop, drop), 4, step, colors.Ink);
                Shapes.Stairs(dc, outer, 4, step, colors.Ink);
                Shapes.Stairs(dc, inner, 2, step, colors.Desk);
                return;
            }
            if (isRim)
            {
                dc.DrawGeometry(null, Paint.Pen(colors.Ink, 2), Shapes.Outline(theme.Shape, Paint.Inset(inner, 1), 19));
                return;
            }
            // A white edge, like a cut-out sticker, keeps the outline readable over dark windows.
            var edge = Shapes.Outline(theme.Shape, inner, 20);
            dc.DrawGeometry(Brushes.White, Paint.Pen(System.Windows.Media.Colors.White, 2 * Border), edge);
            dc.DrawGeometry(Paint.Brush(colors.Desk), null, edge);
        }
    }
}

/// <summary>The strip behind a window title.</summary>
sealed class TitleStripes(Theme theme) : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Paint.Brush(theme.Colors.Desk), null, new Rect(RenderSize));
        if (!theme.IsPixel) return;
        var dpi = Paint.Dpi(this);
        for (var y = 10; y < ActualHeight - 10; y += 4)
            dc.DrawRectangle(Paint.Brush(theme.Colors.Ink), null, new Rect(0, Paint.Snap(y, dpi), ActualWidth, Paint.Snap(2, dpi)));
    }
}
