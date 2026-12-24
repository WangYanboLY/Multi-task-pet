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
/// Each window's outline, its clip and the outlines of the smaller boxes inside it.
/// The same shapes as native/PanelBox.swift.
/// </summary>
static class Shapes
{
    public static readonly Color Gold = Paint.Hex(0xD9BE7A), Celadon = Paint.Hex(0x8DB394);
    static readonly Color Mint = Paint.Hex(0x557F73), Caramel = Paint.Hex(0xE7AC55);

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
            Shape.Ink => (ink, 1, isWindow ? 2.2 : 1.35),
            Shape.Pencil => (Mint, isWindow ? 1 : 0.56, isWindow ? 1.6 : 1.15),
            Shape.Honey => (isWindow ? ink : Paint.Hex(0xBC8248), 1, isWindow ? 2.0 : 1.2),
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

    // Local picture collections also use Honey. Only the bundled nai theme has the domed window.
    public static Geometry Window(Theme theme, Rect whole, double inset = 0) =>
        theme.Id == "nai" ? Dome(Paint.Inset(whole, inset)) : Outline(theme.Shape, Role.Window, whole, inset);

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
                Role.Window => rect.Width >= 180 && rect.Height >= 100 ? Ears(rect) : Rounded(rect, Size(12, 0, 0)),
                Role.Control => HandDrawn(whole, 13, 0.7, 3, 8, inset),
                Role.Blob => HandDrawn(whole, 60, 4, 2, 5, inset),
                _ => HandDrawn(whole, 17, 1.1, 3, 8, inset)
            },
            Shape.Pencil when role == Role.Window => Sketchbook(rect, inset),
            Shape.Pencil => Rounded(rect, Size(0, 13, 10)),
            Shape.Honey when role == Role.Window => Shop(rect, Size(24, 0, 0), Size(32, 0, 0)),
            Shape.Honey => Rounded(rect, Size(0, 18, rect.Height)),
            Shape.Jade when role == Role.Window => Corners(rect, Size(13, 0, 0), true, Size(12, 0, 0)),
            Shape.Jade when role == Role.Card => Corners(rect, Size(0, 7, 0), false, Size(0, 7, 0)),
            Shape.Jade => Rounded(rect, Math.Min(rect.Width, rect.Height) / 2),
            Shape.Tech => Cut(rect, Size(22, 11, 8), Size(7, 3, 2)),
            _ => new RectangleGeometry(rect)
        };
    }

    static Geometry Rounded(Rect rect, double radius) => new RectangleGeometry(rect, radius, radius);

    /// <summary>Both ears rise out of the same continuous line as the frame.</summary>
    static Geometry Ears(Rect rect) => Paint.Path(pen =>
    {
        double w = rect.Width, h = rect.Height, c = w * 0.56;
        Point At(double x, double y) => new(rect.Left + x, rect.Top + y);
        pen.BeginFigure(At(31, 6), true, true);
        pen.QuadraticBezierTo(At(c * 0.43, 4), At(c - 57, 6), true, true);
        pen.BezierTo(At(c - 53, 6), At(c - 52, 0), At(c - 44, 0), true, true);
        pen.BezierTo(At(c - 35, 0), At(c - 33, 6), At(c - 29, 6), true, true);
        pen.LineTo(At(c + 29, 6), true, true);
        pen.BezierTo(At(c + 33, 6), At(c + 35, 0), At(c + 44, 0), true, true);
        pen.BezierTo(At(c + 52, 0), At(c + 53, 6), At(c + 57, 6), true, true);
        pen.QuadraticBezierTo(At(w * 0.82, 8), At(w - 31, 6), true, true);
        pen.QuadraticBezierTo(At(w, 6), At(w, 37), true, true);
        pen.QuadraticBezierTo(At(w - 3, h * 0.49), At(w, h - 36), true, true);
        pen.QuadraticBezierTo(At(w, h), At(w - 36, h), true, true);
        pen.QuadraticBezierTo(At(w * 0.48, h - 3), At(36, h), true, true);
        pen.QuadraticBezierTo(At(0, h), At(0, h - 36), true, true);
        pen.QuadraticBezierTo(At(2, h * 0.54), At(0, 37), true, true);
        pen.QuadraticBezierTo(At(0, 6), At(31, 6), true, true);
    });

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

    static Geometry Sketchbook(Rect rect, double inset)
    {
        double w = rect.Width, h = rect.Height, fold = 19 - 0.58 * inset;
        if (w < 120 || h < 100) return Rounded(rect, 8);
        Point At(double x, double y) => new(rect.Left + x, rect.Top + y);
        return Paint.Path(pen =>
        {
            void Scallops(double length, Func<double, double, Point> point)
            {
                // Measure the uncut page so the clip and inset outlines have the same number of scallops.
                var count = Math.Max(1, (int)Math.Round((length + 2 * inset) / 32, MidpointRounding.AwayFromZero));
                var step = length / count;
                for (var i = 0; i < count; i++)
                {
                    var x = i * step;
                    pen.BezierTo(point(x + step * 0.24, -0.6), point(x + step * 0.76, -0.6), point(x + step, 2.6), true, false);
                }
            }
            pen.BeginFigure(At(21, 2.6), true, true);
            Scallops(w - 42, (x, y) => At(21 + x, y));
            pen.BezierTo(At(w - 7, 0), At(w, 7), At(w - 2.6, 21), true, false);
            Scallops(h - 42, (x, y) => At(w - y, 21 + x));
            pen.LineTo(At(w - 2.6, h - fold), true, false);
            pen.LineTo(At(w - fold, h - 2.6), true, false);
            pen.LineTo(At(w - 21, h - 2.6), true, false);
            Scallops(w - 42, (x, y) => At(w - 21 - x, h - y));
            pen.BezierTo(At(7, h), At(0, h - 7), At(2.6, h - 21), true, false);
            Scallops(h - 42, (x, y) => At(y, h - 21 - x));
            pen.BezierTo(At(0, 7), At(7, 0), At(21, 2.6), true, false);
        });
    }

    static Geometry Dome(Rect rect)
    {
        double w = rect.Width, h = rect.Height, c = w * 0.56;
        if (w < 240 || h < 110) return Rounded(rect, 15);
        Point At(double x, double y) => new(rect.Left + x, rect.Top + y);
        return Paint.Path(pen =>
        {
            pen.BeginFigure(At(44, 8), true, true);
            pen.LineTo(At(c - 58, 8), true, true);
            pen.BezierTo(At(c - 30, 8), At(c - 32, 0), At(c, 0), true, true);
            pen.BezierTo(At(c + 32, 0), At(c + 30, 8), At(c + 58, 8), true, true);
            pen.LineTo(At(w - 44, 8), true, true);
            pen.BezierTo(At(w - 10, 8), At(w, 20), At(w, 52), true, true);
            pen.QuadraticBezierTo(At(w - 4, h * 0.52), At(w - 2, h - 50), true, true);
            pen.BezierTo(At(w - 1, h - 14), At(w - 19, h - 2), At(w - 56, h - 2), true, true);
            pen.QuadraticBezierTo(At(w * 0.5, h + 2), At(56, h - 2), true, true);
            pen.BezierTo(At(19, h - 2), At(1, h - 14), At(2, h - 50), true, true);
            pen.QuadraticBezierTo(At(4, h * 0.52), At(0, 52), true, true);
            pen.BezierTo(At(0, 20), At(10, 8), At(44, 8), true, true);
        });
    }

    static Geometry Shop(Rect rect, double top, double bottom) => Paint.Path(pen =>
    {
        var roof = new Size(top, top);
        var baseCorner = new Size(bottom, bottom);
        pen.BeginFigure(new(rect.Left + top, rect.Top), true, true);
        pen.LineTo(new(rect.Right - top, rect.Top), true, true);
        pen.ArcTo(new(rect.Right, rect.Top + top), roof, 0, false, SweepDirection.Clockwise, true, true);
        pen.LineTo(new(rect.Right, rect.Bottom - bottom), true, true);
        pen.ArcTo(new(rect.Right - bottom, rect.Bottom), baseCorner, 0, false, SweepDirection.Clockwise, true, true);
        pen.LineTo(new(rect.Left + bottom, rect.Bottom), true, true);
        pen.ArcTo(new(rect.Left, rect.Bottom - bottom), baseCorner, 0, false, SweepDirection.Clockwise, true, true);
        pen.LineTo(new(rect.Left, rect.Top + top), true, true);
        pen.ArcTo(new(rect.Left + top, rect.Top), roof, 0, false, SweepDirection.Clockwise, true, true);
    });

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

    /// <summary>The part of the trim in the title row. The ears and awning lie above the lettering.</summary>
    public static Rect Ornament(Theme theme, Rect window) => theme.Shape switch
    {
        Shape.Ink => new Rect(window.Left + window.Width * 0.56 - 36, window.Top + 15, 72, 12),
        Shape.Pencil => new Rect(window.Left + window.Width * 0.56 - 42, window.Top + 5, 84, 37),
        Shape.Honey when theme.Id == "nai" => new Rect(window.Left + window.Width * 0.56 - 42, window.Top + 5, 84, 37),
        Shape.Honey => new Rect(window.Left + window.Width * 0.56 - 21, window.Top + 10, 42, 30),
        Shape.Jade => new Rect(window.Left + window.Width / 2 - 25, window.Top + 5, 50, 21),
        _ => Rect.Empty
    };

    /// <summary>The small things that make a window belong to its theme.</summary>
    public static void Trim(DrawingContext dc, Theme theme, Rect window)
    {
        var ornament = Ornament(theme, window);
        double left = window.Left, top = window.Top, right = window.Right, bottom = window.Bottom;
        switch (theme.Shape)
        {
            case Shape.Ink:
                Face(dc, theme.Colors.Ink, new(ornament.Left + ornament.Width / 2, top));
                break;
            case Shape.Pencil:
                Pencil(dc, window, new(ornament.Left + ornament.Width / 2, top));
                break;
            case Shape.Honey when theme.Id == "nai":
                Peek(dc, theme, window, new(ornament.Left + ornament.Width / 2, top));
                break;
            case Shape.Honey:
                Awning(dc, window);
                Cherries(dc, new(ornament.Left + ornament.Width / 2, top));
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

    static void Face(DrawingContext dc, Color ink, Point center)
    {
        var line = Paint.Pen(ink, 1.65);
        var dark = Paint.Brush(ink);
        foreach (var side in new[] { -1, 1 })
        {
            Point At(double x, double y) => new(center.X + side * x, center.Y + y);
            dc.DrawEllipse(Paint.Brush(Paint.Hex(0xF6A4A0)), null, At(43, 5.5), 5, 2.6);
            dc.DrawEllipse(dark, null, At(10, 19), 1.8, 2.4);
            dc.DrawEllipse(Paint.Brush(Paint.Hex(0xF39898)), null, At(20, 23), 4, 2);
            dc.DrawLine(line, At(27, 19), At(35, 17));
            dc.DrawLine(line, At(27, 23), At(34, 25));
            dc.DrawGeometry(null, line, Paint.Path(pen =>
            {
                pen.BeginFigure(At(0, 22), false, false);
                pen.QuadraticBezierTo(At(2.6, 26), At(5, 23), true, true);
            }));
        }
        dc.DrawEllipse(dark, null, new(center.X, center.Y + 21), 1.6, 1.2);
    }

    static void Pencil(DrawingContext dc, Rect window, Point center)
    {
        const double thickness = 0.95;
        var seam = new Pen(Paint.Brush(Mint, 0.42), thickness)
        {
            DashCap = PenLineCap.Round,
            DashStyle = new DashStyle(new[] { 3 / thickness, 4.5 / thickness }, 0)
        };
        seam.Freeze();
        dc.DrawRoundedRectangle(null, seam, Paint.Inset(window, 6.5), 17, 17);
        double right = window.Right, bottom = window.Bottom;
        dc.DrawGeometry(Paint.Brush(Paint.Hex(0xBDE3D2)), Paint.Pen(Mint, 1.4), Paint.Path(pen =>
        {
            pen.BeginFigure(new(right - 19, bottom - 3.2), true, true);
            pen.QuadraticBezierTo(new(right - 23, bottom - 23), new(right - 3.2, bottom - 19), true, true);
        }));

        dc.PushTransform(new TranslateTransform(center.X, center.Y));
        dc.DrawGeometry(null, Paint.Pen(Paint.Hex(0xEA776E), 2.3), Geometry.Parse(
            "M -40,33 C -31,29 -28,39 -21,34 C -1,19 -11,8 -17,18 C -28,7 -36,22 -22,34 C -14,41 -9,28 2,31"));
        dc.DrawEllipse(Paint.Brush(Paint.Hex(0xF5BD55)), null, new(-38, 21), 2.2, 2.2);
        dc.DrawEllipse(Paint.Brush(Colors.White), null, new(-1, 15), 1.6, 1.6);

        // Rotate around the tip, exactly where the heart ends.
        dc.PushTransform(new TranslateTransform(2, 31));
        dc.PushTransform(new RotateTransform(-29));
        var pencil = Geometry.Parse("M 0,0 L 10,-4.7 36,-4.7 Q 42,0 36,4.7 L 10,4.7 Z");
        dc.DrawGeometry(Paint.Brush(Paint.Hex(0xFFDFAB)), null, pencil);
        dc.DrawGeometry(Paint.Brush(Paint.Hex(0xFF9383)), null, Geometry.Parse(
            "M 10,-4.7 L 33,-4.7 33,4.7 10,4.7 12,0 Z M 0,0 L 5,-2.4 5,2.4 Z"));
        dc.DrawRoundedRectangle(Paint.Brush(Paint.Hex(0xFFD6B8)), null, new Rect(13, -3, 17, 2), 1, 1);
        dc.DrawGeometry(null, Paint.Pen(Paint.Hex(0x704F43), 1.5), pencil);
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    static void Peek(DrawingContext dc, Theme theme, Rect window, Point center)
    {
        dc.PushClip(new RectangleGeometry(new Rect(window.Left, window.Top + 60, window.Width, window.Height)));
        dc.DrawGeometry(null, Paint.Pen(Paint.Hex(0xF7C467), 3.2), Window(theme, window, 4));
        dc.Pop();

        dc.PushTransform(new TranslateTransform(center.X, center.Y));
        var ink = theme.Colors.Ink;
        var dark = Paint.Brush(ink);
        var toes = Paint.Pen(ink, 1.2);
        dc.DrawGeometry(null, Paint.Pen(ink, 1.5, 0.56), Geometry.Parse("M -42,37 Q 0,33 42,37"));
        foreach (var side in new[] { -1, 1 })
        {
            Point At(double x, double y) => new(side * x, y);
            dc.DrawEllipse(dark, null, At(13, 19), 5.1, 5.8);
            dc.DrawEllipse(Paint.Brush(Paint.Hex(0x81B65B)), null, At(13, 19), 4.3, 5);
            dc.DrawEllipse(Paint.Brush(Paint.Hex(0x282B1F)), null, At(12.7, 19), 2.95, 3.7);
            dc.DrawEllipse(Paint.Brush(Colors.White), null, new(side * 12.7 - 1, 17.4), 1.25, 1.25);
            dc.DrawEllipse(Paint.Brush(Paint.Hex(0xFFA073)), null, At(23, 25), 4.6, 2.1);
            dc.DrawEllipse(dark, null, At(27, 35), 8.7, 6.7);
            dc.DrawEllipse(Paint.Brush(Paint.Hex(0xFFCF54)), null, At(27, 35), 7.2, 5.2);
            dc.DrawEllipse(Paint.Brush(Paint.Hex(0xFFE894)), null, At(27, 33), 4.4, 1.6);
            dc.DrawLine(toes, At(25, 40), At(25, 37.6));
            dc.DrawLine(toes, At(29, 40), At(29, 37.6));
        }
        dc.DrawGeometry(null, Paint.Pen(ink, 1.9), Geometry.Parse("M -4.7,25 Q 0,28.8 4.7,25"));
        dc.Pop();
    }

    static void Leaf(DrawingContext dc, Point center, double degrees, Color green)
    {
        dc.PushTransform(new RotateTransform(degrees, center.X, center.Y));
        dc.DrawGeometry(Paint.Brush(green), null, Paint.Path(pen =>
        {
            var start = new Point(center.X - 8, center.Y);
            pen.BeginFigure(start, true, true);
            pen.QuadraticBezierTo(new(center.X, center.Y - 7), new(center.X + 8, center.Y), true, true);
            pen.QuadraticBezierTo(new(center.X, center.Y + 7), start, true, true);
        }));
        dc.Pop();
    }

    static void Awning(DrawingContext dc, Rect window)
    {
        var trim = Paint.Pen(Caramel, 1);
        dc.PushClip(new RectangleGeometry(new Rect(window.Left, window.Top + 10, window.Width, window.Height - 10)));
        dc.DrawGeometry(null, trim, Outline(Shape.Honey, Role.Window, window, 4.5));
        dc.Pop();

        dc.PushClip(Outline(Shape.Honey, Role.Window, window, 2));
        var yellow = Paint.Brush(Paint.Hex(0xFFBD60));
        var cream = Paint.Brush(Paint.Hex(0xFFF8E8));
        var panels = Math.Max(1, (int)Math.Round(window.Width / 25));
        var width = window.Width / panels;
        for (var i = 0; i < panels; i++)
        {
            double x = window.Left + i * width, y = window.Top;
            dc.DrawGeometry(i % 2 == 0 ? yellow : cream, null, Paint.Path(pen =>
            {
                pen.BeginFigure(new(x, y), true, true);
                pen.LineTo(new(x, y + 4), false, true);
                pen.QuadraticBezierTo(new(x + width / 2, y + 14), new(x + width, y + 4), true, true);
                pen.LineTo(new(x + width, y), false, true);
            }));
        }
        dc.Pop();
    }

    static void Cherries(DrawingContext dc, Point center)
    {
        Point At(double x, double y) => new(center.X + x, center.Y + y);
        var green = Paint.Hex(0x54774E);
        dc.DrawGeometry(null, Paint.Pen(green, 1.65), Paint.Path(pen =>
        {
            pen.BeginFigure(At(-8, 27), false, false);
            pen.QuadraticBezierTo(At(0, 21), At(2, 12), true, true);
            pen.QuadraticBezierTo(At(8, 18), At(9, 28), true, true);
        }));
        Leaf(dc, At(-5, 14), -17, green);
        foreach (var side in new[] { -1, 1 })
        {
            double x = side * 8, y = 30 + side;
            dc.DrawEllipse(Paint.Brush(Paint.Hex(0xAA4938)), null, At(x, y), 7.2, 7);
            dc.DrawEllipse(Paint.Brush(Paint.Hex(0xF47761)), null, At(x, y - 0.65), 6.4, 6.1);
            dc.DrawEllipse(Paint.Brush(Paint.Hex(0xFFF9E5)), null, At(x - 2.4, y - 3), 1.6, 1.25);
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
                pen.BezierTo(Spot(17, 1), Spot(16, -11), Spot(24, -11), true, true);
            }));
            dc.DrawEllipse(Paint.Brush(Gold), null, Spot(12, -0.2), 2.2, 2.2);
        }
        var jade = new LinearGradientBrush(Paint.Hex(0xD2EDD3), Paint.Hex(0x86BE94), 90);
        jade.Freeze();
        dc.DrawGeometry(jade, Paint.Pen(Paint.Hex(0x5E9270), 1),
            new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(middle, 10, 10), new EllipseGeometry(middle, 3.6, 3.6)));
    }

    /// <summary>Each theme lends the selected pet its own backdrop.</summary>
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
                var mint = Paint.Hex(0x4A896E);
                var blob = Around(122, 88);
                dc.DrawGeometry(Paint.Brush(Paint.Hex(0xC9EEDC), isHint ? 0.52 : 1), isHint ? null : Paint.Pen(mint, 1.5),
                    Outline(Shape.Ink, Role.Blob, blob));
                if (!isHint)
                {
                    var accent = Paint.Pen(mint, 2.6);
                    dc.DrawLine(accent, new(blob.X + 114, blob.Y + 13), new(blob.X + 119, blob.Y + 6));
                    dc.DrawLine(accent, new(blob.X + 121, blob.Y + 20), new(blob.X + 129, blob.Y + 17));
                }
                break;
            case Shape.Pencil:
                dc.DrawGeometry(null, Paint.Pen(Paint.Hex(0xB2D595), 3.8, isHint ? 0.32 : 0.78), Scribble(Around(112, 66)));
                break;
            case Shape.Honey:
                var caramel = Paint.Hex(0xCB914D);
                dc.DrawGeometry(Paint.Brush(Paint.Hex(0xFFE39B), isHint ? 0.45 : 1),
                    isHint ? null : Paint.Pen(caramel, 1.3), BiscuitSpot(Around(124, 84)));
                if (!isHint)
                {
                    var dots = new Pen(Paint.Brush(caramel), 1.6)
                    {
                        DashCap = PenLineCap.Round, DashStyle = new DashStyle([0.5 / 1.6, 4.5 / 1.6], 0)
                    };
                    dots.Freeze();
                    dc.DrawEllipse(null, dots, center, 53, 33);
                }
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

    /// <summary>Short, slightly uneven strokes across a patch of paper.</summary>
    static Geometry Scribble(Rect rect) => Paint.Path(pen =>
    {
        const int strokes = 18;
        var middle = new Point(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2);
        for (var index = 0; index <= strokes; index++)
        {
            var part = (double)index / strokes * 2 - 1;
            var reach = Math.Sqrt(1 - 0.88 * part * part) * rect.Width / 2;
            var y = middle.Y + part * rect.Height / 2;
            var tilt = reach * 0.09;
            var left = middle.X - reach + index * 5 % 9 - 4;
            var right = middle.X + reach + index * 7 % 11 - 5;
            pen.BeginFigure(new(left, y + tilt), false, false);
            pen.QuadraticBezierTo(new(middle.X, y + index * 3 % 5 - 2), new(right, y - tilt), true, true);
        }
    });

    static Geometry BiscuitSpot(Rect rect) => Paint.Path(pen =>
    {
        const double step = 2 * Math.PI / 14;
        Point Edge(double angle, double radius) => new(
            rect.X + (1 + Math.Cos(angle) * radius) * rect.Width / 2,
            rect.Y + (1 + Math.Sin(angle) * radius) * rect.Height / 2);
        pen.BeginFigure(Edge(0, 0.93), true, true);
        for (var i = 1; i <= 14; i++)
        {
            var end = i * step;
            pen.QuadraticBezierTo(Edge(end - step / 2, 1.09), Edge(end, 0.93), true, true);
        }
    });
}
