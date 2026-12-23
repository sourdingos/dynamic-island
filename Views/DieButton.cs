using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DynamicIsland.Views;

/// <summary>Own: a small twenty-sided die to be thrown with a click. It turns for a moment, then says what it was thrown for.</summary>
public sealed class DieButton : FrameworkElement
{
    private static readonly DependencyProperty TurnProperty = DependencyProperty.Register("Turn", typeof(double), typeof(DieButton), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public event Action? Clicked;
    private bool _rolling, _over;

    public DieButton()
    {
        Cursor = Cursors.Hand;
        MouseEnter += (_, _) => { _over = true; InvalidateVisual(); };
        MouseLeave += (_, _) => { _over = false; InvalidateVisual(); };
        MouseLeftButtonDown += (_, e) => e.Handled = true;
        MouseLeftButtonUp += (_, e) => { e.Handled = true; if (!_rolling) Clicked?.Invoke(); };
    }

    /// <summary>It is thrown; <paramref name="landed"/> is called once it lies.</summary>
    public void Roll(Action landed)
    {
        if (_rolling) return;
        if (Services.Motion.Reduced) { landed(); return; }
        _rolling = true;
        var a = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(760)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        a.Completed += (_, _) => { BeginAnimation(TurnProperty, null); _rolling = false; landed(); };
        BeginAnimation(TurnProperty, a);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, u = (double)GetValue(TurnProperty);
        dc.DrawRoundedRectangle(_over ? new SolidColorBrush(Color.FromArgb(0x18, 0x80, 0x80, 0x80)) : Brushes.Transparent, null, new Rect(0, 0, w, h), h / 2, h / 2);
        double hop = Math.Sin(Math.PI * Math.Min(1, u * 1.3)) * 4 * (u < 0.77 ? 1 : 0);
        CharacterView.TurnedDie(dc, new Point(w / 2, h / 2 - hop), Math.Min(w, h) * 0.34, 0.35 + u * Math.Tau * 2, -0.25 + u * Math.Tau, 0.1 + u * Math.Tau, CharacterView.DieRuby);
    }

    protected override Size MeasureOverride(Size available) => new(0, 0);
}
