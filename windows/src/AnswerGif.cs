using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace AgentPet;

/// <summary>Read a bundled GIF once, then let WPF play the frozen frames on its own clock.</summary>
static class AnswerGif
{
    public static ObjectAnimationUsingKeyFrames? Load(string path, bool indexed = false)
    {
        try
        {
            using var file = File.OpenRead(path);
            var decoder = new GifBitmapDecoder(file, BitmapCreateOptions.PreservePixelFormat,
                indexed ? BitmapCacheOption.OnDemand : BitmapCacheOption.OnLoad);
            if (decoder.Metadata is not BitmapMetadata screen || decoder.Frames.Count < 2) return null;
            var width = Convert.ToInt32(screen.GetQuery("/logscrdesc/Width"));
            var height = Convert.ToInt32(screen.GetQuery("/logscrdesc/Height"));
            var area = (long)width * height * decoder.Frames.Count;
            if (width < 1 || height < 1 || area > (indexed ? 24_000_000 : 4_000_000)) return null;

            var animation = new ObjectAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
            var elapsed = TimeSpan.Zero;
            // Keep long clips in their original one-byte palette format, retaining every
            // frame and its delay without caching four full color channels per pixel.
            var stride = width * (indexed ? 1 : 4);
            var pixels = new byte[height * stride];
            for (var index = 0; index < decoder.Frames.Count; index++)
            {
                var frame = decoder.Frames[index];
                // These files clear each patch before the next. The final frame can stay
                // on screen because the loop returns to the first complete bitmap.
                if (frame.Metadata is not BitmapMetadata data) return null;
                var disposal = Convert.ToInt32(data.GetQuery("/grctlext/Disposal"));
                if (disposal != 2 && !(disposal == 1 && index == decoder.Frames.Count - 1)) return null;
                var left = Convert.ToInt32(data.GetQuery("/imgdesc/Left"));
                var top = Convert.ToInt32(data.GetQuery("/imgdesc/Top"));
                var delay = Convert.ToInt32(data.GetQuery("/grctlext/Delay"));
                if (delay < 1 || left < 0 || top < 0 || left > width - frame.PixelWidth || top > height - frame.PixelHeight) return null;

                BitmapSource image;
                if (indexed)
                {
                    if (frame.Format != PixelFormats.Indexed8 || (frame.Palette ?? decoder.Palette) is not { } palette) return null;
                    var transparent = Convert.ToInt32(data.GetQuery("/grctlext/TransparentColorIndex"));
                    if (transparent < 0 || transparent >= palette.Colors.Count) return null;
                    if (palette.Colors[transparent].A != 0)
                    {
                        var colors = new List<Color>(palette.Colors) { [transparent] = Colors.Transparent };
                        palette = new BitmapPalette(colors);
                    }
                    for (var i = 0; i < pixels.Length; i++) pixels[i] = (byte)transparent;
                    frame.CopyPixels(pixels, stride, top * stride + left);
                    image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Indexed8, palette, pixels, stride);
                }
                else
                {
                    Array.Clear(pixels, 0, pixels.Length);
                    var patch = new FormatConvertedBitmap(frame, PixelFormats.Pbgra32, null, 0);
                    patch.CopyPixels(pixels, stride, top * stride + left * 4);
                    image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
                }
                image.Freeze();
                animation.KeyFrames.Add(new DiscreteObjectKeyFrame(image, KeyTime.FromTimeSpan(elapsed)));
                elapsed += TimeSpan.FromMilliseconds(delay * 10);
            }
            animation.Duration = elapsed;
            animation.Freeze();
            return animation;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or
            NotSupportedException or ArgumentException or InvalidOperationException or COMException or OverflowException)
        {
            // A missing or unreadable animation leaves the PNG available.
            return null;
        }
    }
}
