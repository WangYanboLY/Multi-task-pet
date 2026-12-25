using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace AgentPet;

/// <summary>Read a bundled status GIF once, then let WPF play the frozen frames on its own clock.</summary>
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
            NotSupportedException or ArgumentException or InvalidOperationException or COMException or OverflowException)
        {
            // A missing or unreadable animation leaves the PNG available.
            return null;
        }
    }
}
