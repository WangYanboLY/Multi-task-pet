using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace AgentPet;

/// <summary>Brushes, and lengths that land on whole device pixels.</summary>
static class Paint
{
    static readonly Dictionary<Color, SolidColorBrush> Brushes = [];

    public static SolidColorBrush Brush(Color color, double opacity = 1)
    {
        color.A = (byte)Math.Round(255 * opacity);
        if (Brushes.TryGetValue(color, out var brush)) return brush;
        brush = new SolidColorBrush(color);
        brush.Freeze();
        return Brushes[color] = brush;
    }

    public static Pen Pen(Color color, double width, double opacity = 1)
    {
        var pen = new Pen(Brush(color, opacity), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    public static double Dpi(Visual visual) => VisualTreeHelper.GetDpi(visual).DpiScaleX;

    /// <summary>The nearest length that is a whole number of device pixels.</summary>
    public static double Snap(double length, double dpi) => Math.Round(length * dpi, MidpointRounding.AwayFromZero) / dpi;

    public static Rect Inset(Rect rect, double by) =>
        new(rect.X + by, rect.Y + by, Math.Max(0, rect.Width - 2 * by), Math.Max(0, rect.Height - 2 * by));
}

/// <summary>The outlines that give each theme its character.</summary>
static class Shapes
{
    public const double Line = 1.7;

    /// <summary>A card, field or button: a shadow if it is lifted, the fill and an outline.</summary>
    public static void Box(DrawingContext dc, Theme theme, Rect rect, Color fill, double depth, double radius, double dpi)
    {
        var ink = theme.Colors.Ink;
        if (theme.IsPixel)
        {
            double line = Paint.Snap(2, dpi), drop = Paint.Snap(depth, dpi);
            if (depth > 0) Stairs(dc, Rect.Offset(rect, drop, drop), 1, line, ink);
            Stairs(dc, rect, 1, line, ink);
            Stairs(dc, Paint.Inset(rect, line), 1, line, fill);
            return;
        }
        var outline = Outline(theme.Shape, Paint.Inset(rect, Line / 2), radius);
        if (depth > 0)
        {
            dc.PushTransform(new TranslateTransform(0, depth));
            dc.DrawGeometry(Paint.Brush(ink, 0.16), null, outline);
            dc.Pop();
        }
        dc.DrawGeometry(Paint.Brush(fill), Paint.Pen(ink, Line), outline);
    }

    /// <summary>A rectangle whose corners are cut into stair steps.</summary>
    public static void Stairs(DrawingContext dc, Rect rect, int steps, double step, Color color)
    {
        for (var index = 0; index <= steps; index++)
        {
            double dx = index * step, dy = (steps - index) * step;
            if (rect.Width > 2 * dx && rect.Height > 2 * dy)
                dc.DrawRectangle(Paint.Brush(color), null, new Rect(rect.X + dx, rect.Y + dy, rect.Width - 2 * dx, rect.Height - 2 * dy));
        }
    }

    public static Geometry StairsClip(Rect rect, int steps, double step)
    {
        var shape = new GeometryGroup { FillRule = FillRule.Nonzero };
        for (var index = 0; index <= steps; index++)
            shape.Children.Add(new RectangleGeometry(new Rect(rect.X + index * step, rect.Y + (steps - index) * step,
                rect.Width - 2 * index * step, rect.Height - 2 * (steps - index) * step)));
        return shape;
    }

    public static Geometry Outline(Shape shape, Rect rect, double radius)
    {
        radius = Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2);
        Geometry outline = shape switch
        {
            Shape.Ink => HandDrawn(rect, radius, Math.Min(1.1, radius / 9)),
            Shape.Pencil => HandDrawn(rect, radius * 0.7, Math.Min(0.8, radius / 12)),
            Shape.Jade => Plaque(rect, Math.Min(radius * 0.62, 9)),
            Shape.Tech => CutCorners(rect, Math.Min(radius * 0.7, 12)),
            _ => new RectangleGeometry(rect)
        };
        outline.Freeze();
        return outline;
    }

    /// <summary>Repeatable noise in -1...1.</summary>
    static double Noise(double seed)
    {
        var wave = Math.Sin(seed * 12.9898) * 43758.5453;
        return (wave - Math.Floor(wave)) * 2 - 1;
    }

    /// <summary>A rounded box drawn by hand: no two corners alike and no side quite straight.</summary>
    static Geometry HandDrawn(Rect rect, double radius, double wobble)
    {
        var seed = Math.Round(rect.Width) * 3 + Math.Round(rect.Height) * 7;
        double Bend(int index) => Noise(seed + index) * wobble;
        double Corner(int index) => radius * (1 + Noise(seed + 20 + index) * 0.22);
        double left = rect.Left, top = rect.Top, right = rect.Right, bottom = rect.Bottom;
        double a = Corner(0), b = Corner(1), c = Corner(2), d = Corner(3);
        const double pull = 0.45;
        var figure = new StreamGeometry();
        using (var pen = figure.Open())
        {
            pen.BeginFigure(new Point(left + a, top + Bend(0)), true, true);
            pen.QuadraticBezierTo(new Point((left + right) / 2, top + Bend(1)), new Point(right - b, top + Bend(2)), true, true);
            pen.BezierTo(new Point(right - b * pull, top), new Point(right, top + b * pull), new Point(right + Bend(3), top + b), true, true);
            pen.QuadraticBezierTo(new Point(right + Bend(4), (top + bottom) / 2), new Point(right + Bend(5), bottom - c), true, true);
            pen.BezierTo(new Point(right, bottom - c * pull), new Point(right - c * pull, bottom), new Point(right - c, bottom + Bend(6)), true, true);
            pen.QuadraticBezierTo(new Point((left + right) / 2, bottom + Bend(7)), new Point(left + d, bottom + Bend(8)), true, true);
            pen.BezierTo(new Point(left + d * pull, bottom), new Point(left, bottom - d * pull), new Point(left + Bend(9), bottom - d), true, true);
            pen.QuadraticBezierTo(new Point(left + Bend(10), (top + bottom) / 2), new Point(left + Bend(11), top + a), true, true);
            pen.BezierTo(new Point(left, top + a * pull), new Point(left + a * pull, top), new Point(left + a, top + Bend(0)), true, true);
        }
        return figure;
    }

    /// <summary>A plaque whose corners curl inwards, as on old Chinese window frames.</summary>
    static Geometry Plaque(Rect rect, double notch)
    {
        var bead = notch * 0.45;
        var figure = new StreamGeometry();
        using (var pen = figure.Open())
        {
            void Turn(Point corner, int dx, int dy, bool startsVertical)
            {
                // Into the corner: a small outward bead, the inward curl, and a second bead.
                Point Along(double x, double y) => new(corner.X + dx * x, corner.Y + dy * y);
                var bump = new Size(bead / 2, bead / 2);
                var curl = new Size(notch, notch);
                if (startsVertical)
                {
                    pen.LineTo(Along(0, notch + bead), true, true);
                    pen.ArcTo(Along(bead, notch), bump, 0, false, SweepDirection.Clockwise, true, true);
                    pen.ArcTo(Along(notch, bead), curl, 0, false, SweepDirection.Counterclockwise, true, true);
                    pen.ArcTo(Along(notch + bead, 0), bump, 0, false, SweepDirection.Clockwise, true, true);
                }
                else
                {
                    pen.LineTo(Along(notch + bead, 0), true, true);
                    pen.ArcTo(Along(notch, bead), bump, 0, false, SweepDirection.Clockwise, true, true);
                    pen.ArcTo(Along(bead, notch), curl, 0, false, SweepDirection.Counterclockwise, true, true);
                    pen.ArcTo(Along(0, notch + bead), bump, 0, false, SweepDirection.Clockwise, true, true);
                }
            }
            pen.BeginFigure(new Point(rect.Left + notch + bead, rect.Top), true, true);
            Turn(rect.TopRight, -1, 1, false);
            Turn(rect.BottomRight, -1, -1, true);
            Turn(rect.BottomLeft, 1, -1, false);
            Turn(rect.TopLeft, 1, 1, true);
        }
        return figure;
    }

    /// <summary>Two opposite corners cut off, the other two barely rounded.</summary>
    static Geometry CutCorners(Rect rect, double cut)
    {
        const double soft = 3;
        var figure = new StreamGeometry();
        using (var pen = figure.Open())
        {
            pen.BeginFigure(new Point(rect.Left + soft, rect.Top), true, true);
            pen.PolyLineTo(new[] { new Point(rect.Right - cut, rect.Top), new Point(rect.Right, rect.Top + cut), new Point(rect.Right, rect.Bottom - soft) }, true, true);
            pen.QuadraticBezierTo(rect.BottomRight, new Point(rect.Right - soft, rect.Bottom), true, true);
            pen.PolyLineTo(new[] { new Point(rect.Left + cut, rect.Bottom), new Point(rect.Left, rect.Bottom - cut), new Point(rect.Left, rect.Top + soft) }, true, true);
            pen.QuadraticBezierTo(rect.TopLeft, new Point(rect.Left + soft, rect.Top), true, true);
        }
        return figure;
    }
}
