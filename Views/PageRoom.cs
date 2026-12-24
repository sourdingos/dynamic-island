using System.Windows;
using System.Windows.Controls;

namespace DynamicIsland.Views;

/// <summary>
/// Own: where the pages of the open island stand. Each is laid out in its own width and stands in the middle, however wide the
/// island is at this moment: while it opens, folds or goes from one page to another, nothing on a page is measured or placed anew.
/// (In a grid every frame of that laid the whole page out again, and its words crept by parts of a pixel, each its own way.)
/// What sticks out is cut by the island's outline.
/// </summary>
public sealed class PageRoom : Panel
{
    /// <summary>The room a page is given: its own width and as much height as it needs. Whoever measures a page beforehand gives it the same.</summary>
    public static Size RoomFor(FrameworkElement page) => new(double.IsNaN(page.Width) ? double.PositiveInfinity : page.Width, double.PositiveInfinity);

    protected override Size MeasureOverride(Size available)
    {
        double w = 0, h = 0;
        foreach (UIElement c in InternalChildren)
        {
            if (c.Visibility == Visibility.Collapsed) continue;
            c.Measure(c is FrameworkElement page ? RoomFor(page) : available);
            w = Math.Max(w, c.DesiredSize.Width);
            h = Math.Max(h, c.DesiredSize.Height);
        }
        return new Size(Math.Min(w, available.Width), h);
    }

    protected override Size ArrangeOverride(Size final)
    {
        foreach (UIElement c in InternalChildren)
            if (c.Visibility != Visibility.Collapsed) c.Arrange(new Rect((final.Width - c.DesiredSize.Width) / 2, 0, c.DesiredSize.Width, c.DesiredSize.Height));
        return final;
    }

    protected override System.Windows.Media.Geometry? GetLayoutClip(Size slot) => null;
}
