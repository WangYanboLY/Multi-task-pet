using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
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

    readonly Store store;
    readonly Motion motion = new();
    Pet pet;
    (PixelPet From, int Step)? morph;
    int answers;

    public PetView(Store store)
    {
        this.store = store;
        pet = store.Look.Pet;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        motion.Changed += InvalidateVisual;
        store.Look.Changed += () =>
        {
            if (pet != store.Look.Pet) ChangeTo(store.Look.Pet);
            InvalidateVisual();
        };
        answers = store.Overview.Count(Lane.Answers);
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
        var overview = store.Overview;
        motion.IsWorking = overview.Count(Lane.Running) > 0;
        if (overview.Count(Lane.Answers) > answers) motion.Jump(2);
        answers = overview.Count(Lane.Answers);
        AutomationProperties.SetName(this, "Agent Pet，" + string.Join("，", Lanes.All.Select(lane => $"{Lanes.Title(lane)} {overview.Count(lane)}")));
        InvalidateVisual();
    }

    public void Notice() => motion.Jump();

    void ChangeTo(Pet next)
    {
        var from = pet as PixelPet;
        pet = next;
        if (from == null || next is not PixelPet || !motion.IsMoving)
        {
            motion.Jump();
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
        var pose = motion.Pose;
        var theme = store.Look.Theme;
        var overview = store.Overview;
        var rise = pose.Lift * 3.5;
        double Snap(double length) => Paint.Snap(length, density);

        dc.PushTransform(new ScaleTransform(Unit, Unit));
        dc.PushTransform(new TranslateTransform(0, Snap(Headroom)));
        var shadow = IsPixel ? Paint.Brush(Paint.Hex(0x2637CB)) : Paint.Brush(theme.Colors.Ink, 0.2);
        dc.DrawEllipse(shadow, null, new Point(54.5, 118.25), 47.5 - rise, 5.25);

        dc.PushTransform(IsPixel ? new TranslateTransform(Snap(-1), Snap(32.5 - rise)) : new TranslateTransform(-9.5, 20.6 - rise));
        PetArt.Draw(dc, pet, pose, IsPixel ? 1 : 1.14, density, true, morph);
        dc.Pop();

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
