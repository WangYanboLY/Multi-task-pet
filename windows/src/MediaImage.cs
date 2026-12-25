using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace AgentPet;

/// <summary>A bundled picture. Only an existing companion GIF can supply moving frames.</summary>
sealed class MediaPet(BitmapSource still, string? gif = null) : Pet
{
    readonly Lazy<ObjectAnimationUsingKeyFrames?>? source = gif == null ? null : new(() => AnswerGif.Load(gif, indexed: true));
    WeakReference<AnimationClock>? playback;
    public BitmapSource Still { get; } = still;
    public bool HasGif => source != null;
    public bool Round => Id == "log";

    public ObjectAnimationUsingKeyFrames? Animation(bool allowMotion) => allowMotion ? source?.Value : null;

    // Opening a second view joins the same file. Only visible views keep the clock alive.
    public AnimationClock? Clock()
    {
        if (Animation(SystemParameters.ClientAreaAnimation) is not { } timeline) return null;
        if (playback != null && playback.TryGetTarget(out var current)) return current;
        var next = timeline.CreateClock();
        playback = new WeakReference<AnimationClock>(next);
        return next;
    }
}

/// <summary>Show an original file at its own aspect ratio, with the PNG always available underneath.</summary>
sealed class MediaImage : Image
{
    readonly MediaPet pet;
    AnimationClock? playing;

    public MediaImage(MediaPet pet, double size, bool play = true)
    {
        this.pet = pet;
        Source = pet.Still;
        Stretch = Stretch.Uniform;
        Width = Height = size;
        HorizontalAlignment = HorizontalAlignment.Center;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        if (pet.Round) Clip = new EllipseGeometry(new Rect(0, 0, size, size));
        if (!play || !pet.HasGif) return;
        Loaded += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged += PreferenceChanged;
            RefreshPlayback();
        };
        Unloaded += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged -= PreferenceChanged;
            Play(null);
        };
        IsVisibleChanged += (_, _) => RefreshPlayback();
    }

    void PreferenceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation)) RefreshPlayback();
    }

    void RefreshPlayback() => Play(IsLoaded && IsVisible ? pet.Clock() : null);

    void Play(AnimationClock? next)
    {
        if (playing == next) return;
        playing = next;
        ApplyAnimationClock(SourceProperty, next);
    }
}
