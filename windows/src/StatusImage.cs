using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AgentPet;

/// <summary>A still picture with an optional GIF preview or a link to the desktop reaction.</summary>
sealed class StatusImage : Image
{
    readonly StatusPet? icons;
    readonly AnswerReaction? reaction;
    AnimationClock? playing;

    public StatusImage(ImageSource image, double size, StatusPet? icons = null, AnswerReaction? reaction = null)
    {
        Source = image;
        Stretch = Stretch.Uniform;
        Width = Height = size;
        HorizontalAlignment = HorizontalAlignment.Center;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        if (icons == null) return;
        this.icons = icons;
        this.reaction = reaction;
        Loaded += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged += PreferenceChanged;
            UpdatePlayback();
        };
        Unloaded += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged -= PreferenceChanged;
            Play(null);
        };
        IsVisibleChanged += (_, _) => UpdatePlayback();
    }

    public void Refresh(ImageSource image)
    {
        // The current frame overlays Source. Keep the PNG underneath for immediate fallback.
        if (GetAnimationBaseValue(SourceProperty) != image) Source = image;
        UpdatePlayback();
    }

    void PreferenceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation)) UpdatePlayback();
    }

    void UpdatePlayback()
    {
        if (!IsLoaded || !IsVisible || icons == null || GetAnimationBaseValue(SourceProperty) != icons.Answers
            || !SystemParameters.ClientAreaAnimation)
        {
            Play(null);
            return;
        }
        // Previewing never starts, extends or stops the real notification clock.
        if (reaction != null) Play(icons.ReactionClock(reaction));
        else if (playing == null) Play(icons.AnswerAnimation(true, true)?.CreateClock());
    }

    void Play(AnimationClock? next)
    {
        if (playing == next) return;
        playing = next;
        ApplyAnimationClock(SourceProperty, next);
    }
}
