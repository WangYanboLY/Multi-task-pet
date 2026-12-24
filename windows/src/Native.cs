using System;
using System.Runtime.InteropServices;
using System.Text;

namespace AgentPet;

/// <summary>The Windows calls that .NET does not wrap.</summary>
static class Native
{
    // Drawing letters without smoothing.
    public const uint DefaultCharset = 1, NoSmoothing = 3, AlignBaseline = 24;

    [StructLayout(LayoutKind.Sequential)]
    public struct BitmapHeader
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
        public int Color;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Extent { public int Width, Height; }

    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll")] public static extern bool GdiFlush();
    [DllImport("gdi32.dll")] public static extern uint SetTextColor(IntPtr dc, uint color);
    [DllImport("gdi32.dll")] public static extern int SetBkMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] public static extern uint SetTextAlign(IntPtr dc, uint align);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapHeader header, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateFontW")]
    public static extern IntPtr CreateFont(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline,
        uint strikeOut, uint charset, uint precision, uint clip, uint quality, uint pitch, string face);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, EntryPoint = "TextOutW")] public static extern bool TextOut(IntPtr dc, int x, int y, string text, int length);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetTextExtentPoint32W")]
    public static extern bool GetTextExtentPoint32(IntPtr dc, string text, int length, out Extent size);

    // Windows that float without taking the keyboard.
    public const int MouseActivate = 0x0021, NoActivate = 3;
    const int ExtendedStyle = -20;

    [StructLayout(LayoutKind.Sequential)]
    public struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Box
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
        public readonly bool Contains(Point point, int margin) =>
            point.X >= Left - margin && point.X < Right + margin && point.Y >= Top - margin && point.Y < Bottom + margin;
    }

    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, out Box box);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] static extern int SetWindowLong(IntPtr window, int index, int value);

    public static void Move(IntPtr window, int x, int y) => SetWindowPos(window, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);

    /// <summary>Keeps a window out of Alt+Tab and, if asked, from ever taking the keyboard.</summary>
    public static void MakeFloating(IntPtr window, bool neverActive) =>
        SetWindowLong(window, ExtendedStyle, GetWindowLong(window, ExtendedStyle) | 0x00000080 | (neverActive ? 0x08000000 : 0));

    // Finding out whether anything opens a kind of link.
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    static extern int AssocQueryStringW(int flags, int kind, string association, string? extra, StringBuilder? result, ref int length);

    public static bool CanOpen(string scheme)
    {
        var length = 0;
        const int ignoreUnknown = 0x400, progId = 20;
        return AssocQueryStringW(ignoreUnknown, progId, scheme, null, null, ref length) is 0 or 1 && length > 1;
    }

    // Ending the collector together with the app, even if the app crashes.
    [StructLayout(LayoutKind.Sequential)]
    struct JobLimits
    {
        public long PerProcessTime, PerJobTime;
        public uint Flags;
        public UIntPtr MinimumSet, MaximumSet;
        public uint ActiveProcesses;
        public UIntPtr Affinity;
        public uint Priority, Scheduling;
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
        public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObjectW(IntPtr security, string? name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int kind, ref JobLimits limits, int size);
    [DllImport("kernel32.dll")] public static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    /// <summary>Everything put in this job ends when the app does.</summary>
    public static IntPtr CreateJob()
    {
        var job = CreateJobObjectW(IntPtr.Zero, null);
        const uint killOnClose = 0x2000;
        const int extendedLimits = 9;
        var limits = new JobLimits { Flags = killOnClose };
        SetInformationJobObject(job, extendedLimits, ref limits, Marshal.SizeOf(typeof(JobLimits)));
        return job;
    }
}
