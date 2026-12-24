$ErrorActionPreference = 'Continue'
New-Item -ItemType Directory -Force shots | Out-Null
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Get-CimInstance Win32_OperatingSystem | Select-Object Caption, Version, OSArchitecture | Format-List
"Session {0} interactive {1}" -f [Diagnostics.Process]::GetCurrentProcess().SessionId, [Environment]::UserInteractive
"Screen {0}  work area {1}" -f [Windows.Forms.Screen]::PrimaryScreen.Bounds, [Windows.Forms.Screen]::PrimaryScreen.WorkingArea
".NET Framework release {0}" -f (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full').Release
dotnet --list-sdks
Get-ChildItem C:\Windows\Fonts | Where-Object Name -match '^(simsun|msyh|simhei|deng|sserif|tahoma|micross|segui|verdana|msgothic|yugoth|simyou|ntailu|mingliu|seguiemj|msjh)' | ForEach-Object { '{0,-18} {1}' -f $_.Name, $_.Length }
Get-Process explorer -ErrorAction SilentlyContinue | Format-Table Id, SessionId
$signature = @'
using System; using System.Drawing; using System.Runtime.InteropServices;
public static class Gdi {
  [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFontW(int h, int w, int e, int o, int weight, uint i, uint u, uint s, uint charset, uint op, uint cp, uint quality, uint pitch, string face);
  [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
  [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
  [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool TextOutW(IntPtr dc, int x, int y, string s, int n);
  [DllImport("gdi32.dll")] static extern int SetBkMode(IntPtr dc, int mode);
  public static void Text(Graphics g, string face, int px, int weight, uint charset, int x, int y, string text) {
    IntPtr dc = g.GetHdc(); IntPtr font = CreateFontW(-px, 0, 0, 0, weight, 0, 0, 0, charset, 0, 0, 3, 0, face); IntPtr old = SelectObject(dc, font);
    SetBkMode(dc, 1); TextOutW(dc, x, y, text, text.Length); SelectObject(dc, old); DeleteObject(font); g.ReleaseHdc(dc);
  }
}
'@
Add-Type -TypeDefinition $signature -ReferencedAssemblies System.Drawing
$samples = @(
  @('SimSun', 16, 400), @('NSimSun', 16, 400), @('SimSun', 20, 400), @('SimSun', 24, 400), @('MS Sans Serif', 13, 400), @('MS Sans Serif', 16, 400),
  @('Microsoft Sans Serif', 14, 400), @('Tahoma', 13, 400), @('Tahoma', 14, 400), @('Tahoma', 15, 400), @('Tahoma', 16, 400), @('Verdana', 13, 400), @('Verdana', 14, 400), @('Segoe UI', 14, 400), @('MS Gothic', 16, 400), @('Microsoft YaHei UI', 16, 400), @('System', 16, 400), @('Trebuchet MS', 15, 400), @('Lucida Console', 13, 400))
$bitmap = New-Object Drawing.Bitmap 760, 620
$g = [Drawing.Graphics]::FromImage($bitmap); $g.Clear([Drawing.Color]::White)
$y = 6
foreach ($s in $samples) { [Gdi]::Text($g, $s[0], $s[1], $s[2], 1, 6, $y, ('{0} {1}: Refactor the billing worker 3/5 00:36 ' -f $s[0], $s[1]) + [regex]::Unescape('\u7ed9\u5468\u62a5\u52a0\u4e0a\u81ea\u52a8\u6c47\u603b\u56fe\u8868\uff0c\u9700\u8981\u5904\u7406\u3002')); $y += 31 }
$bitmap.Save("$PWD\shots\fonts.png")
$big = New-Object Drawing.Bitmap 1520, 1240
$g2 = [Drawing.Graphics]::FromImage($big); $g2.InterpolationMode = 'NearestNeighbor'; $g2.PixelOffsetMode = 'Half'; $g2.DrawImage($bitmap, 0, 0, 1520, 1240); $big.Save("$PWD\shots\fonts-2x.png")
$screen = [Windows.Forms.Screen]::PrimaryScreen.Bounds
$shot = New-Object Drawing.Bitmap $screen.Width, $screen.Height
try { [Drawing.Graphics]::FromImage($shot).CopyFromScreen(0, 0, 0, 0, $shot.Size); $shot.Save("$PWD\shots\desktop.png") } catch { "Screenshot failed: $_" }
python --version
winget --version
