using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace AgentPet;

/// <summary>Read the bundled laugh once, then let WPF play the frozen frames on its own clock.</summary>
static class AnswerGif
{
    public static ObjectAnimationUsingKeyFrames? Load(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            var decoder = new GifBitmapDecoder(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Metadata is not BitmapMetadata screen || decoder.Frames.Count < 2) return null;
            var width = Convert.ToInt32(screen.GetQuery("/logscrdesc/Width"));
            var height = Convert.ToInt32(screen.GetQuery("/logscrdesc/Height"));
            if (width < 1 || height < 1 || (long)width * height * decoder.Frames.Count > 4_000_000) return null;

            var animation = new ObjectAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
            var elapsed = TimeSpan.Zero;
            var stride = width * 4;
            foreach (var frame in decoder.Frames)
            {
                // Each patch in this GIF clears to transparent after display (disposal 2).
                // Keep its original offset on a fresh logical screen so the feet stay put.
                if (frame.Metadata is not BitmapMetadata data || Convert.ToInt32(data.GetQuery("/grctlext/Disposal")) != 2) return null;
                var left = Convert.ToInt32(data.GetQuery("/imgdesc/Left"));
                var top = Convert.ToInt32(data.GetQuery("/imgdesc/Top"));
                var delay = Convert.ToInt32(data.GetQuery("/grctlext/Delay"));
                if (delay < 1 || left + frame.PixelWidth > width || top + frame.PixelHeight > height) return null;

                var pixels = new byte[height * stride];
                var patch = new FormatConvertedBitmap(frame, PixelFormats.Pbgra32, null, 0);
                patch.CopyPixels(pixels, stride, top * stride + left * 4);
                var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
                image.Freeze();
                animation.KeyFrames.Add(new DiscreteObjectKeyFrame(image, KeyTime.FromTimeSpan(elapsed)));
                elapsed += TimeSpan.FromMilliseconds(delay * 10);
            }
            animation.Duration = elapsed;
            animation.Freeze();
            return animation;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or
            NotSupportedException or ArgumentException or InvalidOperationException or COMException)
        {
            // A missing or unreadable animation leaves the PNG available.
            return null;
        }
    }
}
