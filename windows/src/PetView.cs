using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AgentPet;

/// <summary>The pet on the desktop with its three circles.</summary>
sealed class PetView : FrameworkElement
{
    static readonly Size Design = new(124, 158);
    /// <summary>Room for a hop above the circles, which float higher over the taller drawn pets.</summary>
    const double Headroom = 32, CircleLift = 16;
    static readonly (Lane Lane, Point Center, double Diameter)[] Circles =
        [(Lane.Running, new(20.5, 22), 21), (Lane.Answers, new(51, 25.5), 29), (Lane.Attention, new(79, 14), 23)];
    static readonly DependencyProperty StatusFrameProperty = DependencyProperty.Register(
        "StatusFrame", typeof(BitmapSource), typeof(PetView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    readonly Store store;
    readonly IdleIndicator idle = new();
    Overview overview;
    Motion? motion;
    AnimationClock? statusAnimation;
    Pet pet;
    (PixelPet From, int Step)? morph;
    int answers;

    public PetView(Store store)
    {
        this.store = store;
        pet = store.Look.Pet;
        overview = store.Overview;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        Loaded += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged += AnimationPreferenceChanged;
            pet = store.Look.Pet;
            if (pet is not (StatusPet or MediaPet)) StartMotion();
            ReadAnimation();
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged -= AnimationPreferenceChanged;
            motion?.Stop();
            motion = null;
            morph = null;
            idle.Show(false);
            Play(null);
        };
        IsVisibleChanged += (_, _) => { UpdatePlayback(); InvalidateVisual(); };
        answers = overview.Count(Lane.Answers);
        AutomationProperties.SetAutomationId(this, "pet");
        Refresh();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    /// <summary>The pointer is over one of the circles.</summary>
    public Action<Lane>? Pointed { get; init; }

    bool IsPixel => store.Look.Theme.IsPixel;

    /// <summary>Design units are stretched a little so that one pixel of a pixel pet is a whole number of device pixels.</summary>
    double Unit => PetArt.Cell(1, Paint.Dpi(this)) / 3.5;

    public void Refresh()
    {
        if (pet != store.Look.Pet) ChangeTo(store.Look.Pet);
        // The task list only changes on refresh. Reuse its counts across GIF frames.
        overview = store.Overview;
        if (motion != null)
        {
            motion.IsWorking = overview.Count(Lane.Running) > 0;
            if (overview.Count(Lane.Answers) > answers) motion.Jump(2);
        }
        answers = overview.Count(Lane.Answers);
        UpdatePlayback();
        AutomationProperties.SetName(this, "Agent Pet，" + string.Join("，", Lanes.All.Select(lane => $"{Lanes.Title(lane)} {overview.Count(lane)}")));
        InvalidateVisual();
    }

    public void Notice() => motion?.Jump();

    void AnimationPreferenceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SystemParameters.ClientAreaAnimation)) return;
        UpdatePlayback();
        InvalidateVisual();
    }

    void UpdatePlayback()
    {
        if (!IsLoaded || !IsVisible || !SystemParameters.ClientAreaAnimation)
        {
            idle.Show(false);
            Play(null);
            return;
        }
        if (pet is StatusPet icons)
        {
            var state = icons.State(overview, store.Reaction.Active);
            idle.Show(state == TaskIcon.Quiet);
            Play(icons.ClockFor(state, store.Reaction));
        }
        else
        {
            idle.Show(false);
            Play((pet as MediaPet)?.Clock());
        }
    }

    /// <summary>Reads the GIF while nothing else is going on, so that the first laugh does not wait for it.</summary>
    void ReadAnimation()
    {
        if (pet is StatusPet icons) Dispatcher.BeginInvoke(() =>
        {
            if (IsLoaded && IsVisible && pet == icons) icons.AnswerAnimation(true, SystemParameters.ClientAreaAnimation);
        }, DispatcherPriority.ApplicationIdle);
    }

    void Play(AnimationClock? next)
    {
        // The shared deadline can move without restarting the current frame.
        if (statusAnimation == next) return;
        statusAnimation = next;
        ApplyAnimationClock(StatusFrameProperty, next);
    }

    Motion StartMotion()
    {
        motion = new Motion { IsWorking = store.Overview.Count(Lane.Running) > 0 };
        motion.Changed += InvalidateVisual;
        return motion;
    }

    void ChangeTo(Pet next)
    {
        var from = pet as PixelPet;
        pet = next;
        morph = null;
        if (next is StatusPet or MediaPet)
        {
            motion?.Stop();
            motion = null;
            ReadAnimation();
            return;
        }
        var movement = motion ?? StartMotion();
        if (from == null || next is not PixelPet || !movement.IsMoving)
        {
            movement.Jump();
            return;
        }
        morph = (from, 0);
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(45) };
        timer.Tick += (_, _) =>
        {
            // A newer change takes over from this one.
            var isCurrent = morph?.From == from && pet == next;
            if (isCurrent) morph = morph!.Value.Step + 1 < PetArt.MorphSteps ? (from, morph.Value.Step + 1) : null;
            if (!isCurrent || morph == null) timer.Stop();
            InvalidateVisual();
        };
        timer.Start();
    }

    protected override Size MeasureOverride(Size available) => new(Design.Width * Unit, Design.Height * Unit);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var point = e.GetPosition(this);
        foreach (var circle in Circles)
            if ((new Point(point.X / Unit, point.Y / Unit - Headroom + (IsPixel ? 0 : CircleLift)) - circle.Center).Length <= circle.Diameter / 2 + 1) Pointed?.Invoke(circle.Lane);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var density = Unit * Paint.Dpi(this);
        var pose = motion?.Pose ?? default;
        var theme = store.Look.Theme;
        var rise = pose.Lift * 3.5;
        double Snap(double length) => Paint.Snap(length, density);

        dc.PushTransform(new ScaleTransform(Unit, Unit));
        dc.PushTransform(new TranslateTransform(0, Snap(Headroom)));
        if (pet is MediaPet media)
        {
            var image = GetValue(StatusFrameProperty) as BitmapSource ?? media.Still;
            var fit = Math.Min(108.0 / image.PixelWidth, 92.0 / image.PixelHeight);
            var w = fit * image.PixelWidth;
            var h = fit * image.PixelHeight;
            var bounds = new Rect(54.34 - w / 2, 117.5 - h, w, h);
            if (media.Round) dc.PushClip(new EllipseGeometry(bounds));
            dc.DrawImage(image, bounds);
            if (media.Round) dc.Pop();
        }
        else if (pet is StatusPet icons)
        {
            var image = GetValue(StatusFrameProperty) as BitmapSource ?? icons.Select(overview, store.Reaction.Active);
            var fit = 1.14 * Math.Min(114.0 / image.PixelWidth, 82.0 / image.PixelHeight);
            var w = fit * image.PixelWidth;
            var h = fit * image.PixelHeight;
            dc.PushTransform(idle.Offset);
            dc.DrawImage(image, new Rect(54.34 - w / 2, 117.5 - h, w, h));
            dc.Pop();
        }
        else
        {
            var shadow = IsPixel ? Paint.Brush(Paint.Hex(0x2637CB)) : Paint.Brush(theme.Colors.Ink, 0.2);
            dc.DrawEllipse(shadow, null, new Point(54.5, 118.25), 47.5 - rise, 5.25);

            dc.PushTransform(IsPixel ? new TranslateTransform(Snap(-1), Snap(32.5 - rise)) : new TranslateTransform(-9.5, 20.6 - rise));
            PetArt.Draw(dc, pet, pose, IsPixel ? 1 : 1.14, density, true, morph);
            dc.Pop();
        }

        dc.PushTransform(new TranslateTransform(0, Snap((IsPixel ? 0 : -CircleLift) + (pose.Lift > 0 ? -rise : pose.Bent ? 1 : 0))));
        foreach (var circle in Circles) PetArt.Badge(dc, theme, circle.Lane, overview.Count(circle.Lane), circle.Center, circle.Diameter, density);
        dc.Pop();
        if (pose.Asleep)
        {
            dc.PushTransform(IsPixel ? new TranslateTransform(Snap(94), 0) : new TranslateTransform(88, 26));
            PetArt.Dream(dc, theme, pose.Dream, density);
            dc.Pop();
        }
        dc.Pop();
        dc.Pop();
    }
}
