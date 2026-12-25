using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace AgentPet;

/// <summary>
/// Draws a pet of any theme, standing on the same ground. At scale 1 the frame is 120 x 90.
/// <c>density</c> is how many device pixels one unit covers.
/// </summary>
static class PetArt
{
    /// <summary>A change of pixel pet spreads over this many steps, a few scattered pixels at a time.</summary>
    public const int MorphSteps = 9;
    public static readonly Color Edge = Paint.Hex(0xF6F1E3);
    static readonly Color Ink = Paint.Hex(0x1C1B17);
    static readonly int[] MorphOrder = MakeOrder();
    static readonly (double X, double Y, double Unit)[] DreamSpots = [(1, 28, 1), (6, 16, 1.5), (12, 1, 2)];

    /// <summary>The size of one pixel of a pixel pet: always whole device pixels, so no row looks thicker than another.</summary>
    public static double Cell(double scale, double density) => Math.Max(1, Math.Round(3.5 * scale * density, MidpointRounding.AwayFromZero)) / density;

    public static Size Frame(Pet pet, double scale, double density) => pet is PixelPet
        ? new Size(PixelPet.Columns * Cell(scale, density) + 6 * scale, PixelPet.Rows * Cell(scale, density) + 9.5 * scale)
        : new Size(120 * scale, 90 * scale);

    public static void Draw(DrawingContext dc, Pet pet, Pose pose, double scale, double density, bool hasRim = false, (PixelPet From, int Step)? morph = null)
    {
        if (pet is PixelPet pixels) Blocks(dc, Posed(pixels, pose, morph), scale, density);
        else if (pet is PicturePet pictures && (hasRim ? pictures.RimmedFor(pose) : pictures.For(pose)) is { } picture)
        {
            var rim = hasRim ? PicturePet.Rim : 0;
            double width = picture.PixelWidth - 2 * rim, height = picture.PixelHeight - 2 * rim;
            double fit = Math.Min(114 / width, 82 / height) * scale, squeeze = pose.Bent ? fit * 0.97 : fit;
            dc.DrawImage(picture, new Rect(56 * scale - (width / 2 + rim) * fit, 85 * scale - (height + rim) * squeeze,
                                           picture.PixelWidth * fit, picture.PixelHeight * squeeze));
        }
    }

    static void Blocks(DrawingContext dc, IReadOnlyList<PixelPet.Block> blocks, double scale, double density)
    {
        double cell = Cell(scale, density), rim = Paint.Snap(Math.Max(scale, 0.5), density);
        double left = Paint.Snap(3 * scale, density) + rim, top = Paint.Snap(3.5 * scale, density) + rim;
        Rect Place(PixelPet.Block block) => new(left + block.Start * cell, top + block.Row * cell, (block.End - block.Start) * cell, cell);
        // A thin light edge keeps the black outline readable over dark windows.
        foreach (var block in blocks) dc.DrawRectangle(Paint.Brush(Edge), null, Paint.Inset(Place(block), -rim));
        foreach (var block in blocks) dc.DrawRectangle(Paint.Brush(block.Color), null, Place(block));
    }

    static IReadOnlyList<PixelPet.Block> Posed(PixelPet pet, Pose pose, (PixelPet From, int Step)? morph)
    {
        if (morph is { Step: < MorphSteps } change) return Changing(change.From.Cells, pet.Cells, change.Step).ToList();
        var blocks = pose.EyesClosed || pose.Asleep ? pet.Asleep : pet.Awake;
        return !pose.Bent ? blocks : blocks.Where(block => block.Row != pet.Bend)
            .Select(block => block.Row > pet.Bend ? block : block with { Row = block.Row + 1 }).ToList();
    }

    static IEnumerable<PixelPet.Block> Changing(Color?[] from, Color?[] to, int step)
    {
        for (var index = 0; index < to.Length; index++)
        {
            var color = MorphOrder[index] < step ? to[index] : from[index];
            if (MorphOrder[index] == step && (color ?? to[index]) != null) color = Colors.White;
            var column = index % PixelPet.Columns;
            if (color is { } shown) yield return new(index / PixelPet.Columns, column, column + 1, shown);
        }
    }

    static int[] MakeOrder()
    {
        var seed = 7u;
        return Enumerable.Range(0, PixelPet.Columns * PixelPet.Rows).Select(_ =>
        {
            seed = unchecked(seed * 1_664_525 + 1_013_904_223);
            return (int)((seed >> 16) % (MorphSteps - 1));
        }).ToArray();
    }

    /// <summary>The count shown inside a dashboard lane button.</summary>
    public static void Badge(DrawingContext dc, Theme theme, Lane lane, int count, Point center, double diameter, double density)
    {
        var ink = theme.Colors.LaneInk;
        var edge = theme.Id == "otto" ? Colors.White : Edge;
        var radius = diameter / 2;
        var shadow = theme.IsPixel ? new Vector(1, 1.5) : default;
        var line = theme.IsPixel ? 1.25 : 1.6;
        void Circle(Color color, double size, Vector offset) => dc.DrawEllipse(Paint.Brush(color), null, center + offset, size, size);
        Circle(edge, radius + 1, shadow);
        Circle(edge, radius + 1, default);
        Circle(ink, radius, shadow);
        dc.DrawEllipse(Paint.Brush(theme.Of(lane)), Paint.Pen(ink, line), center, radius - line / 2, radius - line / 2);
        var text = Lettering.Format(count > 99 ? "99+" : count.ToString(CultureInfo.InvariantCulture), ink, true, diameter * (count > 99 ? 0.34 : 0.46), density);
        dc.DrawText(text, new Point(center.X - text.Width / 2, center.Y - text.Height / 2));
    }

    public const double CounterRadius = 12;
    static readonly LinearGradientBrush Sheen = MakeSheen();
    static readonly Geometry?[] Digits = new Geometry?[101];

    static LinearGradientBrush MakeSheen()
    {
        var brush = new LinearGradientBrush(Paint.Brush(Colors.White, 0.36).Color, Paint.Brush(Colors.White, 0.04).Color,
            new Point(0, 0), new Point(0, 1));
        brush.Freeze();
        return brush;
    }

    // Center the visible digits, not the font's line height. The 101 possible labels
    // are vector outlines, so jumping, changing DPI and GIF redraws reuse them.
    static Geometry CounterLabel(int count)
    {
        int index = Math.Min(count, 100);
        if (Digits[index] is { } cached) return cached;
        var text = new FormattedText(index == 100 ? "99+" : index.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
            index == 100 ? 9.5 : index >= 10 ? 12 : 13, Brushes.Black, null, TextFormattingMode.Ideal, 1);
        var glyph = text.BuildGeometry(new Point());
        glyph.Freeze();
        return Digits[index] = glyph;
    }

    /// <summary>One of the three small counters floating above the pet.</summary>
    public static void Counter(DrawingContext dc, Theme theme, Lane lane, int count, Point center)
    {
        const double r = CounterRadius;
        var ink = theme.Colors.LaneInk;
        var mono = theme.Id == "otto";
        var inverse = mono && lane == Lane.Answers && count > 0;
        var fill = mono ? (inverse ? ink : Colors.White) : theme.Of(lane);
        if (count == 0 && !mono) fill = Paint.Mix(fill, Colors.White, 0.52);
        var shadow = center + new Vector(0, 1);
        if (theme.IsPixel)
        {
            dc.DrawEllipse(Paint.Brush(Edge), null, shadow, r + 1, r + 1);
            dc.DrawEllipse(Paint.Brush(Edge), null, center, r + 1, r + 1);
            dc.DrawEllipse(Paint.Brush(ink), null, shadow, r, r);
            dc.DrawEllipse(Paint.Brush(fill), Paint.Pen(ink, 1), center, r - 0.5, r - 0.5);
        }
        else
        {
            dc.DrawEllipse(Paint.Brush(Colors.Black, 0.15), null, shadow, r + 1.25, r + 1.25);
            dc.DrawEllipse(Brushes.White, null, center, r + 1, r + 1);
            dc.DrawEllipse(Paint.Brush(fill), null, center, r, r);
            dc.DrawEllipse(mono ? null : Sheen, Paint.Pen(ink, 0.8, mono ? 0.48 : 0.36), center, r - 0.4, r - 0.4);
        }
        var label = CounterLabel(count);
        var bounds = label.Bounds;
        var color = inverse ? Colors.White : mono && count == 0 ? Paint.Hex(0x646464) : ink;
        dc.PushTransform(new TranslateTransform(center.X - bounds.X - bounds.Width / 2, center.Y - bounds.Y - bounds.Height / 2));
        dc.DrawGeometry(Paint.Brush(color), null, label);
        dc.Pop();
    }

    /// <summary>The little "z z z" of a sleeping pet, one more letter per frame.</summary>
    public static void Dream(DrawingContext dc, Theme theme, int letters, double density)
    {
        if (!theme.IsPixel)
        {
            foreach (var spot in DreamSpots.Take(letters))
            {
                void Letter(Color color, double dx, double dy)
                {
                    var text = Lettering.Format("z", color, true, spot.Unit * 8.5, density);
                    dc.DrawText(text, new Point(spot.X + 4 + dx - text.Width / 2, spot.Y + 4 + dy - text.Height / 2));
                }
                foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) }) Letter(Edge, dx, dy);
                Letter(theme.Colors.Ink, 0, 0);
            }
            return;
        }
        string[] glyph = ["#####", "...#.", "..#..", ".#...", "#####"];
        foreach (var color in new[] { Edge, Ink })
            foreach (var spot in DreamSpots.Take(letters))
            {
                var unit = Paint.Snap(spot.Unit, density);
                double left = Paint.Snap(spot.X + 1, density), top = Paint.Snap(spot.Y + 1, density);
                for (var y = 0; y < glyph.Length; y++)
                    for (var x = 0; x < glyph[y].Length; x++)
                        if (glyph[y][x] == '#')
                            dc.DrawRectangle(Paint.Brush(color), null, Paint.Inset(new Rect(left + x * unit, top + y * unit, unit, unit), color == Edge ? -1 : 0));
            }
    }
}

/// <summary>Smooth lettering for everything that is not drawn in pixels.</summary>
static class Lettering
{
    static readonly FontFamily Family = new("Microsoft YaHei UI, Segoe UI");

    public static FormattedText Format(string text, Color color, bool bold, double size, double density) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(Family, FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal),
            size, Paint.Brush(color), null, TextFormattingMode.Display, density);
}

/// <summary>A pet in a frame of its own for the picker and empty lists.</summary>
sealed class PetPortrait : FrameworkElement
{
    readonly Pet pet;
    readonly double scale;
    readonly Pose pose;

    public PetPortrait(Pet pet, double scale, Pose pose = default)
    {
        (this.pet, this.scale, this.pose) = (pet, scale, pose);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    protected override Size MeasureOverride(Size available) => PetArt.Frame(pet, scale, Paint.Dpi(this));

    protected override void OnRender(DrawingContext dc)
    {
        PetArt.Draw(dc, pet, pose, scale, Paint.Dpi(this));
    }
}
