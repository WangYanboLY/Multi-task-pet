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

    public static Color Hex(int color) => Color.FromRgb((byte)(color >> 16), (byte)(color >> 8), (byte)color);

    public static SolidColorBrush Brush(Color color, double opacity = 1)
    {
        color.A = (byte)Math.Round(color.A * opacity);
        if (Brushes.TryGetValue(color, out var brush)) return brush;
        brush = new SolidColorBrush(color);
        brush.Freeze();
        return Brushes[color] = brush;
    }

    public static Pen Pen(Color color, double width, double opacity = 1) => Pen(Brush(color, opacity), width);

    public static Pen Pen(Brush brush, double width)
    {
        var pen = new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    public static double Dpi(Visual visual) => VisualTreeHelper.GetDpi(visual).DpiScaleX;

    /// <summary>The nearest length that is a whole number of device pixels.</summary>
    public static double Snap(double length, double dpi) => Math.Round(length * dpi, MidpointRounding.AwayFromZero) / dpi;

    public static Rect Inset(Rect rect, double by) =>
        new(rect.X + by, rect.Y + by, Math.Max(0, rect.Width - 2 * by), Math.Max(0, rect.Height - 2 * by));

    public static Geometry Path(Action<StreamGeometryContext> draw)
    {
        var path = new StreamGeometry();
        using (var pen = path.Open()) draw(pen);
        path.Freeze();
        return path;
    }
}

enum Role { Window, Card, Control, Blob }

/// <summary>
/// The outline of a box, drawn the way each theme draws: an unsteady hand, a page torn from a
/// notebook, a cloud collar or cut corners. The same shapes as native/PanelBox.swift.
/// </summary>
static class Shapes
{
    public static readonly Color Gold = Paint.Hex(0xD9BE7A), Celadon = Paint.Hex(0x8DB394);

    /// <summary>A card, field or button: a shadow if it is lifted, the fill and an outline.</summary>
    public static void Box(DrawingContext dc, Theme theme, Rect rect, Color fill, double depth, Role role, double dpi)
    {
        if (theme.IsPixel)
        {
            double line = Paint.Snap(2, dpi), drop = Paint.Snap(depth, dpi);
            if (depth > 0) Stairs(dc, Rect.Offset(rect, drop, drop), 1, line, theme.Colors.Ink);
            Stairs(dc, rect, 1, line, theme.Colors.Ink);
            Stairs(dc, Paint.Inset(rect, line), 1, line, fill);
            return;
        }
        var shape = Outline(theme.Shape, role, rect);
        if (depth > 0)
        {
            dc.PushTransform(new TranslateTransform(0, depth));
            dc.DrawGeometry(Paint.Brush(theme.Colors.Ink, 0.1), null, shape);
            dc.Pop();
        }
        dc.DrawGeometry(Paint.Brush(fill), null, shape);
        dc.DrawGeometry(null, Border(theme, role, out var width), Outline(theme.Shape, role, rect, width / 2));
    }

    public static Pen Border(Theme theme, Role role, out double width)
    {
        var ink = theme.Colors.Ink;
        var isWindow = role == Role.Window;
        (var color, var opacity, width) = theme.Shape switch
        {
            Shape.Pencil => (ink, isWindow ? 0.7 : 0.4, isWindow ? 1.5 : 1.2),
            Shape.Jade => isWindow ? (ink, 0.7, 1.5) : (Celadon, 1, 1.1),
            Shape.Tech => (ink, isWindow ? 1 : 0.32, isWindow ? 1.6 : 1.1),
            _ => (ink, 1, isWindow ? 2.4 : 1.6)
        };
        return Paint.Pen(color, width, opacity);
    }

    /// <summary>A rectangle whose corners are cut into stair steps.</summary>
    public static void Stairs(DrawingContext dc, Rect rect, int steps, double step, Color color)
    {
        foreach (var part in StairParts(rect, steps, step)) dc.DrawRectangle(Paint.Brush(color), null, part);
    }

    public static Geometry StairsClip(Rect rect, int steps, double step) =>
        new GeometryGroup { FillRule = FillRule.Nonzero, Children = new GeometryCollection(StairParts(rect, steps, step).Select(part => new RectangleGeometry(part))) };

    static IEnumerable<Rect> StairParts(Rect rect, int steps, double step) =>
        from index in Enumerable.Range(0, steps + 1)
        let dx = index * step
        let dy = (steps - index) * step
        where rect.Width > 2 * dx && rect.Height > 2 * dy
        select new Rect(rect.X + dx, rect.Y + dy, rect.Width - 2 * dx, rect.Height - 2 * dy);

    public static Geometry Outline(Shape shape, Role role, Rect whole, double inset = 0)
    {
        var rect = Paint.Inset(whole, inset);
        if (rect.Width <= 0 || rect.Height <= 0) return Geometry.Empty;
        double Size(double window, double card, double control) => Math.Min(
            Math.Max((role == Role.Window ? window : role == Role.Control ? control : card) - inset, 2), Math.Min(rect.Width, rect.Height) / 2);
        return shape switch
        {
            Shape.Ink => role switch
            {
                Role.Window => HandDrawn(whole, 30, 1.8, 3, 8, inset),
                Role.Control => HandDrawn(whole, 13, 0.7, 3, 8, inset),
                Role.Blob => HandDrawn(whole, 60, 4, 2, 5, inset),
                _ => HandDrawn(whole, 17, 1.1, 3, 8, inset)
            },
            Shape.Pencil when role == Role.Window => TornPage(rect),
            Shape.Pencil => Rounded(rect, Size(0, 9, 8)),
            Shape.Jade when role == Role.Window => Corners(rect, Size(13, 0, 0), true, Size(12, 0, 0)),
            Shape.Jade when role == Role.Card => Corners(rect, Size(0, 7, 0), false, Size(0, 7, 0)),
            Shape.Jade => Rounded(rect, Math.Min(rect.Width, rect.Height) / 2),
            Shape.Tech => Cut(rect, Size(22, 11, 8), Size(7, 3, 2)),
            _ => new RectangleGeometry(rect)
        };
    }

    static Geometry Rounded(Rect rect, double radius) => new RectangleGeometry(rect, radius, radius);

    /// <summary>A rounded box whose edge drifts a little in and out. An inset one follows the same line.</summary>
    static Geometry HandDrawn(Rect rect, double radius, double sway, double slow, double fast, double inset)
    {
        var box = Paint.Inset(rect, sway);
        radius = Math.Min(radius, Math.Min(box.Width, box.Height) / 2);
        Point[] centers = [new(box.Right - radius, box.Top + radius), new(box.Right - radius, box.Bottom - radius),
                           new(box.Left + radius, box.Bottom - radius), new(box.Left + radius, box.Top + radius)];
        var spots = new List<(Point Point, Vector Out)>();
        (Point Point, Vector Out) OnCorner(int corner, double part)
        {
            var angle = (corner - 1 + part) * Math.PI / 2;
            var direction = new Vector(Math.Cos(angle), Math.Sin(angle));
            return (centers[corner % 4] + direction * radius, direction);
        }
        for (var corner = 0; corner < 4; corner++)
        {
            var bends = Math.Max(3, (int)(radius / 5));
            for (var bend = 0; bend <= bends; bend++) spots.Add(OnCorner(corner, (double)bend / bends));
            var from = spots[spots.Count - 1];
            var side = OnCorner(corner + 1, 0).Point - from.Point;
            var steps = (int)(side.Length / 24);
            for (var step = 1; step < steps; step++) spots.Add((from.Point + side * step / steps, from.Out));
        }
        var start = rect.Width * 0.37 + rect.Height * 0.11;
        var points = spots.Select((spot, index) =>
        {
            var turn = (double)index / spots.Count * 2 * Math.PI;
            return spot.Point + spot.Out * ((Math.Sin(turn * slow + start) * 0.6 + Math.Sin(turn * fast + start * 1.7) * 0.4) * sway - inset);
        }).ToList();
        return Paint.Path(pen =>
        {
            static Point Between(Point a, Point b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            pen.BeginFigure(Between(points[points.Count - 1], points[0]), true, true);
            for (var index = 0; index < points.Count; index++)
                pen.QuadraticBezierTo(points[index], Between(points[index], points[(index + 1) % points.Count]), true, true);
        });
    }

    /// <summary>Half holes along the top where the wire was, an uneven tear along the bottom.</summary>
    static Geometry TornPage(Rect rect)
    {
        const double hole = 3.6, gap = 19, corner = 9;
        return Paint.Path(pen =>
        {
            pen.BeginFigure(new Point(rect.Left, rect.Top + corner), true, true);
            pen.QuadraticBezierTo(rect.TopLeft, new Point(rect.Left + corner, rect.Top), true, true);
            var count = (int)((rect.Width - 2 * corner - gap) / gap);
            var first = (rect.Left + rect.Right) / 2 - (count - 1) * gap / 2;
            var tilt = 15 * Math.PI / 180;
            for (var index = 0; index < count; index++)
            {
                var center = new Point(first + index * gap, rect.Top + 1);
                pen.LineTo(new Point(center.X - hole * Math.Cos(tilt), center.Y - hole * Math.Sin(tilt)), true, true);
                pen.ArcTo(new Point(center.X + hole * Math.Cos(tilt), center.Y - hole * Math.Sin(tilt)), new Size(hole, hole), 0, true, SweepDirection.Counterclockwise, true, true);
            }
            pen.LineTo(new Point(rect.Right - corner, rect.Top), true, true);
            pen.QuadraticBezierTo(rect.TopRight, new Point(rect.Right, rect.Top + corner), true, true);
            pen.LineTo(new Point(rect.Right, rect.Bottom - 4), true, true);
            var x = rect.Right;
            for (var step = 0; x > rect.Left + 12; step++)
            {
                double wide = 7 + step * 7 % 6, deep = step * 5 % 7 * 0.55;
                pen.QuadraticBezierTo(new Point(x - wide / 2, rect.Bottom - deep - (step % 2 == 0 ? 1.4 : -0.4)), new Point(x - wide, rect.Bottom - deep), true, true);
                x -= wide;
            }
            pen.LineTo(new Point(rect.Left, rect.Bottom - 3), true, true);
        });
    }

    /// <summary>
    /// Corners like an old plaque, each with a small bite. The top ones can instead be two scallops,
    /// like the shoulder of a cloud collar.
    /// </summary>
    static Geometry Corners(Rect rect, double top, bool isCloud, double bottom) => Paint.Path(pen =>
    {
        Point[] origins = [rect.TopLeft, rect.TopRight, rect.BottomRight, rect.BottomLeft];
        for (var index = 0; index < 4; index++)
        {
            // Each corner is drawn as if it were the top left one, then turned into place.
            var turn = Matrix.Identity;
            turn.Rotate(index * 90);
            turn.Translate(origins[index].X, origins[index].Y);
            Point Spot(double x, double y) => turn.Transform(new Point(x, y));
            void Start(Point point)
            {
                if (index == 0) pen.BeginFigure(point, true, true); else pen.LineTo(point, true, true);
            }
            var r = index < 2 ? top : bottom;
            var size = new Size(r, r);
            if (index < 2 && isCloud)
            {
                Start(Spot(0, 2 * r));
                pen.ArcTo(Spot(r, r), size, 0, false, SweepDirection.Clockwise, true, true);
                pen.ArcTo(Spot(2 * r, 0), size, 0, false, SweepDirection.Clockwise, true, true);
            }
            else
            {
                Start(Spot(0, r));
                pen.ArcTo(Spot(r, 0), size, 0, false, SweepDirection.Counterclockwise, true, true);
            }
        }
    });

    static Geometry Cut(Rect rect, double longer, double shorter) => Paint.Path(pen =>
    {
        pen.BeginFigure(new Point(rect.Left + longer, rect.Top), true, true);
        pen.PolyLineTo(new[]
        {
            new Point(rect.Right - shorter, rect.Top), new Point(rect.Right, rect.Top + shorter), new Point(rect.Right, rect.Bottom - longer),
            new Point(rect.Right - longer, rect.Bottom), new Point(rect.Left + shorter, rect.Bottom), new Point(rect.Left, rect.Bottom - shorter),
            new Point(rect.Left, rect.Top + longer)
        }, true, true);
    });

    /// <summary>What hangs from the top of a window: the pencil theme's tape or the jade theme's clasp. Titles keep clear of it.</summary>
    public static Rect Ornament(Shape shape, Rect window) => shape switch
    {
        Shape.Pencil => new Rect(window.Left + window.Width * 0.58 - 31, window.Top + 3, 62, 16),
        Shape.Jade => new Rect(window.Left + window.Width / 2 - 35, window.Top + 5, 70, 21),
        _ => Rect.Empty
    };

    /// <summary>The small things that make a window belong to its theme.</summary>
    public static void Trim(DrawingContext dc, Theme theme, Rect window)
    {
        var ornament = Ornament(theme.Shape, window);
        double left = window.Left, top = window.Top, right = window.Right, bottom = window.Bottom;
        switch (theme.Shape)
        {
            case Shape.Pencil:
                // A strip of paper tape over the wire holes.
                dc.PushTransform(new RotateTransform(-3, ornament.Left + ornament.Width / 2, ornament.Top + ornament.Height / 2));
                dc.DrawRectangle(Paint.Brush(theme.Colors.Answers, 0.75), null, ornament);
                for (var x = ornament.Left + 6; x < ornament.Right; x += 12) dc.DrawRectangle(Paint.Brush(Colors.White, 0.45), null, new Rect(x, ornament.Top, 5, ornament.Height));
                dc.Pop();
                break;
            case Shape.Jade:
                dc.DrawGeometry(null, Paint.Pen(Gold, 0.9), Outline(Shape.Jade, Role.Window, window, 4.5));
                Clasp(dc, new Point(ornament.Left + ornament.Width / 2, ornament.Bottom - 10));
                break;
            case Shape.Tech:
                var (running, attention) = (theme.Colors.Running, theme.Colors.Attention);
                void Light(Point[] points)
                {
                    var glow = new LinearGradientBrush(new GradientStopCollection { new(running, 0), new(Paint.Hex(0x8FB8FF), 0.5), new(attention, 1) }, points[0], points[3])
                        { MappingMode = BrushMappingMode.Absolute, Opacity = 0.95 };
                    glow.Freeze();
                    dc.DrawGeometry(null, Paint.Pen(glow, 2.4), Paint.Path(pen =>
                    {
                        pen.BeginFigure(points[0], false, false);
                        pen.PolyLineTo(points.Skip(1).ToArray(), true, true);
                    }));
                }
                Light([new(left + 4, top + 58), new(left + 4, top + 24), new(left + 24, top + 4), new(left + window.Width * 0.42, top + 4)]);
                Light([new(right - 4, bottom - 64), new(right - 4, bottom - 24), new(right - 24, bottom - 4), new(left + window.Width * 0.72, bottom - 4)]);
                break;
        }
    }

    /// <summary>A jade ring on a gold cord, closing the collar.</summary>
    static void Clasp(DrawingContext dc, Point middle)
    {
        foreach (var side in new[] { -1, 1 })
        {
            Point Spot(double x, double y) => new(middle.X + side * x, middle.Y + y);
            dc.DrawGeometry(null, Paint.Pen(Gold, 1.6), Paint.Path(pen =>
            {
                pen.BeginFigure(Spot(10, 0), false, false);
                pen.BezierTo(Spot(20, 1), Spot(22, -11), Spot(34, -11), true, true);
            }));
            dc.DrawEllipse(Paint.Brush(Gold), null, Spot(12, -0.2), 2.2, 2.2);
        }
        var jade = new LinearGradientBrush(Paint.Hex(0xD2EDD3), Paint.Hex(0x86BE94), 90);
        jade.Freeze();
        dc.DrawGeometry(jade, Paint.Pen(Paint.Hex(0x5E9270), 1),
            new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(middle, 10, 10), new EllipseGeometry(middle, 3.6, 3.6)));
    }

    /// <summary>What the chosen pet stands on in the picker: a blob of paint, a crayon scribble, a full moon or a lit platform.</summary>
    public static void Spot(DrawingContext dc, Theme theme, Rect cell, Color color, bool isHint, double dpi)
    {
        var center = new Point(cell.Left + cell.Width / 2, cell.Top + cell.Height / 2);
        Rect Around(double width, double height) => new(center.X - width / 2, center.Y - height / 2, width, height);
        switch (theme.Shape)
        {
            case Shape.Pixel:
                Box(dc, theme, cell, color, 0, Role.Card, dpi);
                break;
            case Shape.Ink:
                dc.DrawGeometry(Paint.Brush(color), isHint ? null : Paint.Pen(theme.Colors.Ink, 1.7), Outline(Shape.Ink, Role.Blob, Around(122, 96)));
                break;
            case Shape.Pencil:
                dc.DrawGeometry(null, Paint.Pen(color, 7, 0.85), Scribble(Around(118, 78)));
                break;
            case Shape.Jade:
                dc.DrawEllipse(Paint.Brush(color, isHint ? 1 : 0.6), null, center, 50, 50);
                if (!isHint) dc.DrawEllipse(null, Paint.Pen(Gold, 1), center, 46, 46);
                break;
            case Shape.Tech:
                var platform = Around(126, 96);
                dc.DrawGeometry(Paint.Brush(color, isHint ? 1 : 0.45), null, Outline(Shape.Tech, Role.Card, platform));
                if (isHint) break;
                var light = new LinearGradientBrush(new GradientStopCollection { new(theme.Colors.Running, 0), new(theme.Colors.Answers, 0.5), new(theme.Colors.Attention, 1) }, 0);
                light.Freeze();
                dc.DrawRoundedRectangle(light, null, new Rect(center.X - 37, platform.Bottom - 3, 74, 3), 1.5, 1.5);
                break;
        }
    }

    /// <summary>Back and forth inside an oval, the way a crayon fills one in.</summary>
    static Geometry Scribble(Rect rect) => Paint.Path(pen =>
    {
        const int strokes = 19;
        var middle = new Point(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2);
        for (var index = 0; index <= strokes; index++)
        {
            var part = (double)index / strokes * 2 - 1;
            var isUp = index % 2 == 0;
            var reach = Math.Sqrt(Math.Max(0, 1 - part * part)) * rect.Height / 2 + index * 5 % 4;
            var point = new Point(middle.X + part * rect.Width / 2 + (isUp ? 5 : -5), middle.Y + (isUp ? -reach : reach));
            if (index == 0) pen.BeginFigure(point, false, false); else pen.LineTo(point, true, true);
        }
    });
}
