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
    static readonly Color Edge = Color.FromRgb(0xF6, 0xF1, 0xE3), Ink = Color.FromRgb(0x1C, 0x1B, 0x17);
    static readonly int[] MorphOrder = MakeOrder();

    /// <summary>The size of one pixel of a pixel pet: always whole device pixels, so no row looks thicker than another.</summary>
    public static double Cell(double scale, double density) => Math.Max(1, Math.Round(3.5 * scale * density, MidpointRounding.AwayFromZero)) / density;

    public static Size Frame(Pet pet, double scale, double density) => pet is PixelPet
        ? new Size(PixelPet.Columns * Cell(scale, density) + 6 * scale, PixelPet.Rows * Cell(scale, density) + 9.5 * scale)
        : new Size(120 * scale, 90 * scale);

    public static void Draw(DrawingContext dc, Pet pet, Pose pose, double scale, double density, (PixelPet From, int Step)? morph = null)
    {
        if (pet is PixelPet pixels) Blocks(dc, Posed(pixels, pose, morph), scale, density);
        else if (pet is PicturePet pictures && pictures.For(pose) is { } picture)
        {
            var fit = Math.Min(114 / picture.Width, 82 / picture.Height) * scale;
            var size = new Size(picture.Width * fit, picture.Height * fit * (pose.Bent ? 0.97 : 1));
            dc.DrawImage(picture, new Rect(new Point(56 * scale - size.Width / 2, 85 * scale - size.Height), size));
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

    /// <summary>The circle that stands for a lane, both above the pet and in the panel.</summary>
    public static void Badge(DrawingContext dc, Theme theme, Lane lane, int count, Point center, double diameter, double density)
    {
        var ink = theme.Colors.LaneInk;
        var radius = diameter / 2;
        var shadow = theme.IsPixel ? new Vector(1, 1.5) : default;
        var line = theme.IsPixel ? 1.25 : 1.6;
        void Circle(Color color, double size, Vector offset) => dc.DrawEllipse(Paint.Brush(color), null, center + offset, size, size);
        Circle(Edge, radius + 1, shadow);
        Circle(Edge, radius + 1, default);
        Circle(ink, radius, shadow);
        dc.DrawEllipse(Paint.Brush(theme.Of(lane)), Paint.Pen(ink, line), center, radius - line / 2, radius - line / 2);
        var text = Lettering.Format(count > 99 ? "99+" : count.ToString(CultureInfo.InvariantCulture), ink, true, diameter * (count > 99 ? 0.34 : 0.46), density);
        dc.DrawText(text, new Point(center.X - text.Width / 2, center.Y - text.Height / 2));
    }

    /// <summary>The little "z z z" of a sleeping pet, one more letter per frame.</summary>
    public static void Dream(DrawingContext dc, int letters, double density)
    {
        string[] glyph = ["#####", "...#.", "..#..", ".#...", "#####"];
        (double X, double Y, double Unit)[] spots = [(1, 28, 1), (6, 16, 1.5), (12, 1, 2)];
        foreach (var color in new[] { Edge, Ink })
            foreach (var spot in spots.Take(letters))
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

/// <summary>A pet in a frame of its own, for the title bar, the picker and empty lists.</summary>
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

    protected override void OnRender(DrawingContext dc) => PetArt.Draw(dc, pet, pose, scale, Paint.Dpi(this));
}
