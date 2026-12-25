using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AgentPet;

/// <summary>A task icon in the picker, or a portrait synchronized with the desktop.</summary>
sealed class StatusImage : Image
{
    readonly StatusPet icons;
    readonly AnswerReaction? reaction;
    readonly IdleIndicator idle = new();
    TaskIcon state;
    AnimationClock? playing;

    public StatusImage(StatusPet icons, TaskIcon state, double size, AnswerReaction? reaction = null, bool isPlaceholder = false)
    {
        this.icons = icons;
        this.state = state;
        this.reaction = reaction;
        Source = icons.Still(state);
        Stretch = Stretch.Uniform;
        Width = Height = size;
        HorizontalAlignment = HorizontalAlignment.Center;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        if (isPlaceholder) return;
        Loaded += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged += PreferenceChanged;
            UpdatePlayback();
        };
        Unloaded += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged -= PreferenceChanged;
            RenderTransform = idle.Show(false);
            Play(null);
        };
        IsVisibleChanged += (_, _) => UpdatePlayback();
    }

    public void Refresh(TaskIcon next)
    {
        if (state != next)
        {
            state = next;
            Source = icons.Still(state);
        }
        UpdatePlayback();
    }

    void PreferenceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation)) UpdatePlayback();
    }

    void UpdatePlayback()
    {
        var enabled = IsLoaded && IsVisible && SystemParameters.ClientAreaAnimation;
        RenderTransform = idle.Show(enabled && state == TaskIcon.Quiet);
        if (!enabled)
        {
            Play(null);
            return;
        }
        // Previewing never starts, extends or stops the real notification clock.
        if (reaction != null) Play(icons.ClockFor(state, reaction));
        else if (playing == null) Play(icons.Animation(state, true)?.CreateClock());
    }

    void Play(AnimationClock? next)
    {
        if (playing == next) return;
        playing = next;
        ApplyAnimationClock(SourceProperty, next);
    }
}

/// <summary>A one-DIP hint on the idle control. Between hints there are no per-frame callbacks.</summary>
sealed class IdleIndicator
{
    static readonly ParallelTimeline pattern = Pattern();
    TranslateTransform? offset;
    public Transform Offset => offset ?? Transform.Identity;

    static ParallelTimeline Pattern()
    {
        var hint = new DoubleAnimationUsingKeyFrames
        {
            BeginTime = TimeSpan.Zero,
            Duration = TimeSpan.FromMilliseconds(360),
            FillBehavior = FillBehavior.Stop
        };
        foreach (var value in new[] { 0, -1, 1, -0.65, 0.4, 0 })
            hint.KeyFrames.Add(new LinearDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(hint.KeyFrames.Count * 72))));
        var repeat = new ParallelTimeline { Duration = TimeSpan.FromSeconds(5), RepeatBehavior = RepeatBehavior.Forever };
        repeat.Children.Add(hint);
        repeat.Freeze();
        return repeat;
    }

    public Transform Show(bool enabled)
    {
        if (enabled && offset == null)
        {
            // Attach before handing the transform to WPF. An animated transform cannot
            // be frozen. Once detached it is discarded, never edited on a later visit.
            offset = new TranslateTransform();
            var group = (ClockGroup)pattern.CreateClock();
            offset.ApplyAnimationClock(TranslateTransform.XProperty, (AnimationClock)group.Children[0]);
        }
        else if (!enabled && offset != null)
        {
            offset.ApplyAnimationClock(TranslateTransform.XProperty, null);
            offset = null;
        }
        return Offset;
    }
}
