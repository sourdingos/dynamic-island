using System.Windows;
using System.Windows.Controls;

namespace DynamicIsland.Views;

/// <summary>
/// Lies exactly over the capsule and lays its children out beside it: the ones marked <see cref="LeftProperty"/> to its left,
/// the rest to its right, in the order they are read. What has no room (the window or the screen ends) is left out, the
/// furthest from the capsule first.
/// </summary>
public sealed class SidesPanel : Panel
{
    public static readonly DependencyProperty LeftProperty = DependencyProperty.RegisterAttached("Left", typeof(bool), typeof(SidesPanel), new PropertyMetadata(false));
    public static bool GetLeft(UIElement e) => (bool)e.GetValue(LeftProperty);
    public static void SetLeft(UIElement e, bool left) => e.SetValue(LeftProperty, left);

    internal const double Between = 6;   // DIP

    private double _roomLeft = double.PositiveInfinity, _roomRight = double.PositiveInfinity, _taken, _gap = 8;

    /// <summary>How far there is room beside the capsule, what already stands to its right (the second activity's bubble), and how far from the capsule the first one stands.</summary>
    public void Room(double left, double right, double taken, double gap)
    {
        if (Math.Abs(left - _roomLeft) < 0.5 && Math.Abs(right - _roomRight) < 0.5 && Math.Abs(taken - _taken) < 0.1 && gap == _gap) return;
        (_roomLeft, _roomRight, _taken, _gap) = (left, right, taken, gap);
        InvalidateArrange();
    }

    /// <summary>How much of the room to the right of the capsule the ones shown there take.</summary>
    public double RightTaken { get; private set; }

    /// <summary>Those that found no room.</summary>
    public int LeftOut { get; private set; }

    protected override Size MeasureOverride(Size available)
    {
        foreach (UIElement c in InternalChildren) c.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return new Size(0, 0);
    }

    protected override Size ArrangeOverride(Size final)
    {
        LeftOut = 0;
        Side(InternalChildren.Cast<UIElement>().Where(GetLeft).Reverse(), _roomLeft, 0, (x, w) => -x - w);
        RightTaken = Side(InternalChildren.Cast<UIElement>().Where(c => !GetLeft(c)), _roomRight, _taken, (x, _) => final.Width + x);
        return final;

        // from the capsule outwards; returns how far the last one reaches
        double Side(IEnumerable<UIElement> all, double room, double from, Func<double, double, double> at)
        {
            double x = from + _gap, end = 0;
            bool full = false;
            foreach (var c in all)
            {
                var s = c.DesiredSize;
                if (c.Visibility == Visibility.Collapsed || s.Width <= 0) { c.Arrange(new Rect()); continue; }
                full |= x + s.Width > room;
                if (full) { LeftOut++; c.Arrange(new Rect()); continue; }
                c.Arrange(new Rect(at(x, s.Width), (final.Height - s.Height) / 2, s.Width, s.Height));
                end = x + s.Width - from;
                x += s.Width + Between;
            }
            return end;
        }
    }

    // nothing of the panel itself is felt by the mouse: it lies over the capsule
    protected override System.Windows.Media.HitTestResult? HitTestCore(System.Windows.Media.PointHitTestParameters p) => null;
}
