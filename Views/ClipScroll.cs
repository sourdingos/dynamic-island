using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// As high as what it holds, up to a limit (or the room it is given); past it the wheel scrolls. Unlike a ScrollViewer it cuts its content off only
/// when it really is too high: until then a tile may be drawn outside its place (a bubble, an icon jumping up).
/// </summary>
public sealed class ClipScroll : Decorator
{
    public static readonly DependencyProperty LimitProperty = DependencyProperty.Register(nameof(Limit), typeof(double), typeof(ClipScroll),
        new FrameworkPropertyMetadata(double.PositiveInfinity, FrameworkPropertyMetadataOptions.AffectsMeasure));
    private static readonly DependencyProperty OffsetProperty = DependencyProperty.Register("Offset", typeof(double), typeof(ClipScroll),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsArrange));

    private double _target, _content, _view;

    public double Limit { get => (double)GetValue(LimitProperty); set => SetValue(LimitProperty, value); }

    /// <summary>How much of it is out of sight; 0: all of it is seen.</summary>
    public double Over => Math.Max(0, _content - _view);
    /// <summary>The view and where it is, as parts of the whole (for a thumb beside it).</summary>
    public (double At, double Part) Thumb => _content <= 0 ? (0, 1) : (Math.Clamp((double)GetValue(OffsetProperty), 0, Over) / _content, Math.Min(1, _view / _content));
    public event Action? Scrolled;
    /// <summary>When one of them was last scrolled with the wheel: what comes under the cursor meanwhile isn't meant by it.</summary>
    public static long LastScrolled { get; private set; }

    protected override Size MeasureOverride(Size avail)
    {
        if (Child == null) return default;
        Child.Measure(new Size(avail.Width, double.PositiveInfinity));
        return new Size(Child.DesiredSize.Width, Math.Min(Child.DesiredSize.Height, Math.Min(Limit, avail.Height)));
    }

    protected override Size ArrangeOverride(Size size)
    {
        if (Child == null) return size;
        _content = Child.DesiredSize.Height;
        _view = size.Height;
        double at = Math.Clamp((double)GetValue(OffsetProperty), 0, Over);
        ClipToBounds = Over > 0.5;
        Child.Arrange(new Rect(0, -at, size.Width, Math.Max(size.Height, _content)));
        Scrolled?.Invoke();
        return size;
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e.Handled || Over <= 0.5) return;
        e.Handled = true;
        LastScrolled = Environment.TickCount64;
        ScrollTo(_target - e.Delta * 0.7);
    }

    // the whole of it takes the wheel, not only what is drawn on it
    protected override HitTestResult? HitTestCore(PointHitTestParameters p) =>
        Over > 0.5 && new Rect(RenderSize).Contains(p.HitPoint) ? new PointHitTestResult(this, p.HitPoint) : base.HitTestCore(p);

    public void ScrollTo(double to, bool now = false)
    {
        _target = Math.Clamp(to, 0, Over);
        BeginAnimation(OffsetProperty, new DoubleAnimation(_target, TimeSpan.FromMilliseconds(now || Motion.Reduced ? 0 : 170)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>Scrolls just enough to show the part between these two heights of the content.</summary>
    public void Show(double top, double bottom)
    {
        double at = _target;
        if (bottom > at + _view) at = bottom - _view;
        if (top < at) at = top;
        ScrollTo(at);
    }
}
