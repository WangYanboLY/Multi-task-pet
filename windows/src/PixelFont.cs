using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace AgentPet;

/// <summary>
/// Bitmap lettering made from fonts that ship with Windows. SimSun still carries the hand-made
/// 16 pixel Chinese bitmaps; Verdana without smoothing sits well next to them.
/// </summary>
sealed class PixelFont
{
    public readonly record struct Run(int X, int Y, int Length);
    public sealed record Glyph(Run[] Runs, int Advance);

    const string NotAtLineStart = "，。、；：？！）》」』”’…·,.;:?!)%", NotAtLineEnd = "（《「『“‘(";
    static readonly Dictionary<(int, int), PixelFont> Sizes = [];

    /// <summary>The height of a line, in font pixels.</summary>
    public readonly int Height;
    /// <summary>How many device pixels one font pixel covers.</summary>
    public readonly int Zoom;
    public int Leading => (int)Math.Round(Height / 4.0);
    /// <summary>How much wider bold strokes are.</summary>
    public int Weight => Math.Max(1, (int)Math.Round(Height / 16.0));

    readonly Dictionary<string, Glyph> glyphs = [];

    PixelFont(int height, int zoom) => (Height, Zoom) = (height, zoom);

    /// <summary>
    /// Whole scales repeat the 16 pixel bitmaps. In between, uneven pixels would look broken,
    /// so the letters are drawn at the exact size instead.
    /// </summary>
    public static PixelFont For(double scale)
    {
        var whole = (int)Math.Round(scale);
        var zoom = Math.Abs(scale - whole) < 0.01 ? Math.Max(1, whole) : Math.Max(1, (int)scale);
        var key = ((int)Math.Round(16 * scale / zoom), zoom);
        return Sizes.TryGetValue(key, out var font) ? font : Sizes[key] = new PixelFont(key.Item1, zoom);
    }

    public Glyph this[string element] => glyphs.TryGetValue(element, out var glyph) ? glyph : glyphs[element] = Rasterize(element);

    public int Width(IEnumerable<string> line, bool bold) => line.Sum(element => this[element].Advance + (bold ? Weight : 0));

    /// <summary>Breaks text into lines of at most <paramref name="width"/> font pixels.</summary>
    public List<List<string>> Lines(string text, bool bold, int width, int limit)
    {
        width = Math.Max(width, Height);
        var lines = new List<List<string>>();
        foreach (var paragraph in text.Replace("\r", "").Split('\n'))
        {
            var line = new List<string>();
            int used = 0, breakAt = 0;
            for (var elements = StringInfo.GetTextElementEnumerator(paragraph); elements.MoveNext();)
            {
                var element = elements.GetTextElement();
                if (line.Count > 0 && CanBreak(line[line.Count - 1], element)) breakAt = line.Count;
                var advance = this[element].Advance + (bold ? Weight : 0);
                if (used + advance > width && line.Count > 0 && element != " ")
                {
                    var cut = breakAt > 0 ? breakAt : line.Count;
                    lines.Add(line.GetRange(0, cut));
                    line.RemoveRange(0, cut);
                    used = Width(line, bold);
                    breakAt = 0;
                }
                line.Add(element);
                used += advance;
            }
            lines.Add(line);
        }
        if (limit <= 0 || lines.Count <= limit) return lines;
        lines.RemoveRange(limit, lines.Count - limit);
        var last = lines[limit - 1];
        while (last.Count > 0 && Width(last.Concat([".", ".", "."]), bold) > width) last.RemoveAt(last.Count - 1);
        while (last.Count > 0 && last[last.Count - 1] == " ") last.RemoveAt(last.Count - 1);
        last.AddRange([".", ".", "."]);
        return lines;
    }

    static bool CanBreak(string previous, string next) =>
        !NotAtLineStart.Contains(next) && !NotAtLineEnd.Contains(previous)
        && (previous is " " or "-" or "/" || previous[0] >= 0x2E80 || next[0] >= 0x2E80);

    /// <summary>Draws one character without smoothing and keeps its pixels as horizontal runs.</summary>
    Glyph Rasterize(string element)
    {
        var first = char.ConvertToUtf32(element + "\0", 0);
        // Formatted times can contain narrow spaces that no bitmap font has.
        if (first != 0x3000 && char.IsWhiteSpace(element, 0)) element = " ";
        var isLatin = first < 0x250 || element == " ";
        var isPicture = first >= 0x1F000 || first is >= 0x2600 and < 0x27C0;
        var (face, size) = isLatin ? ("Verdana", Height * 14 / 16) : isPicture ? ("Segoe UI Emoji", Height * 13 / 16) : ("SimSun", Height);

        int width = Height * 4, height = Height * 3, left = Height;
        var dc = Native.CreateCompatibleDC(IntPtr.Zero);
        var header = new Native.BitmapHeader { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
        var bitmap = Native.CreateDIBSection(dc, ref header, 0, out var bits, IntPtr.Zero, 0);
        var font = Native.CreateFont(-size, 0, 0, 0, 400, 0, 0, 0, Native.DefaultCharset, 0, 0, Native.NoSmoothing, 0, face);
        var oldBitmap = Native.SelectObject(dc, bitmap);
        var oldFont = Native.SelectObject(dc, font);
        try
        {
            Native.SetTextColor(dc, 0xFFFFFF);
            Native.SetBkMode(dc, 1);
            // Every font shares SimSun's baseline.
            Native.SetTextAlign(dc, Native.AlignBaseline);
            var baseline = Height + (int)Math.Round(Height * 14 / 16.0) - (isLatin ? 0 : isPicture ? 1 : 0);
            Native.TextOut(dc, left, baseline, element, element.Length);
            Native.GetTextExtentPoint32(dc, element, element.Length, out var extent);
            Native.GdiFlush();
            var pixels = new int[width * height];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            var runs = new List<Run>();
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    if ((pixels[y * width + x] & 0xFF) == 0) continue;
                    var start = x;
                    while (x < width && (pixels[y * width + x] & 0xFF) != 0) x++;
                    runs.Add(new Run(start - left, y - Height, x - start));
                }
            var inkEnd = runs.Count > 0 ? runs.Max(run => run.X + run.Length) : 0;
            return new Glyph([.. runs], Math.Max(extent.Width, inkEnd + 1));
        }
        finally
        {
            Native.SelectObject(dc, oldBitmap);
            Native.SelectObject(dc, oldFont);
            Native.DeleteObject(bitmap);
            Native.DeleteObject(font);
            Native.DeleteDC(dc);
        }
    }
}
