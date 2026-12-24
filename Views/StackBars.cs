using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// Own: time as columns side by side, each of parts in colours of their own (what was played when), with a quiet scale behind them. The
/// column under the pointer is lit and tells all of its parts beside it; a click on it is passed on. One thing drawn in one go, however
/// many columns there are; the plate with the words is a part of it too (a window of its own could be left behind the island).
/// </summary>
public sealed class StackBars : FrameworkElement
{
    /// <param name="Value">seconds</param>
    public sealed record Part(string Name, Brush Ink, double Value);
    /// <param name="Under">what stands under it (not every one is written where there is no room)</param>
    /// <param name="Title">what it is, in full</param>
    /// <param name="Now">today is in it</param>
    public sealed record Column(string Under, string Title, bool Now, List<Part> Parts)
    {
        public double All { get; } = Parts.Sum(p => p.Value);
    }

    private const double Scale = 40, Foot = 18, Head = 6, Gap = 2, Round = 4, Widest = 24;
    private List<Column> _columns = [];
    private int _over = -1;
    private readonly Border _tip = new() { CornerRadius = new CornerRadius(11), Padding = new Thickness(10, 7, 12, 8), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0x90, 0x90, 0x98)), IsHitTestVisible = false, Visibility = Visibility.Collapsed };

    /// <summary>A column was clicked.</summary>
    public event Action<int>? Picked;

    /// <summary>Seconds in words, for the scale (short) and for what is told of a column.</summary>
    public Func<double, string> Short { get; set; } = s => (s / 3600).ToString("0.#", CultureInfo.CurrentCulture);
    public Func<double, string> Long { get; set; } = s => (s / 3600).ToString("0.#", CultureInfo.CurrentCulture);

    public List<Column> Columns { get => _columns; set { _columns = value; Light(-1); InvalidateVisual(); } }

    /// <summary>For tests: how the scale goes, and the column that is lit.</summary>
    internal (double Step, double Top) Ticks => TicksFor(_columns.Count == 0 ? 0 : _columns.Max(c => c.All));
    internal int Over => _over;

    public StackBars()
    {
        Height = 152;
        SnapsToDevicePixels = true;
        AddVisualChild(_tip);
        AddLogicalChild(_tip);
        Unloaded += (_, _) => Light(-1);
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _tip;

    protected override Size MeasureOverride(Size room)
    {
        _tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return new Size(double.IsInfinity(room.Width) ? 0 : room.Width, 0);
    }

    /// <summary>The words beside the column, on the side where there is room; higher than the chart, they go up over what is above it.</summary>
    protected override Size ArrangeOverride(Size size)
    {
        if (_over >= 0)
        {
            var (w, h) = (_tip.DesiredSize.Width, _tip.DesiredSize.Height);
            double band = _columns.Count == 0 ? 0 : (size.Width - Scale) / _columns.Count, left = Scale + band * _over;
            double x = left + band + 6 + w <= size.Width ? left + band + 6 : left - 6 - w;
            _tip.Arrange(new Rect(Math.Max(0, x), Math.Min(Head, size.Height - Foot - h), w, h));
        }
        return size;
    }

    /// <summary>A step of the scale that is a round length of time, two or three of them to the highest column.</summary>
    internal static (double Step, double Top) TicksFor(double most)
    {
        double[] steps = [600, 900, 1800, 3600, 7200, 10800, 18000, 36000, 72000, 108000, 180000, 360000, 720000, 1800000, 3600000];
        double step = steps.FirstOrDefault(s => most <= s * 3, steps[^1]);
        return (step, step * Math.Max(1, Math.Ceiling(most / step)));
    }

    private Brush Ink(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;

    private FormattedText Words(string text, double size, Brush ink) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(TryFindResource("TextFont") as FontFamily ?? SystemFonts.MessageFontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private double Band => _columns.Count == 0 ? 0 : (ActualWidth - Scale) / _columns.Count;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, plot = h - Foot - Head, ground = Head + plot;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));   // all of it feels the pointer
        if (_columns.Count == 0 || w < Scale + 10) return;
        var (step, top) = Ticks;
        Brush quiet = Ink("Fg3"), line = Ink("TrackBg"), text = Ink("Fg");
        for (double v = 0; v <= top + 1; v += step)
        {
            double y = Math.Round(ground - plot * v / top) + 0.5;
            dc.PushOpacity(v == 0 ? 0.9 : 0.4);
            dc.DrawRectangle(line, null, new Rect(Scale, y, w - Scale, 1));
            dc.Pop();
            if (v == 0) continue;
            var t = Words(Short(v), 10, quiet);
            dc.DrawText(t, new Point(Scale - 8 - t.Width, y - t.Height / 2));
        }
        double band = Band, bar = Math.Max(2, Math.Min(Widest, band * 0.7));
        var under = _columns.Select(c => Words(c.Under, 10, c.Now ? text : quiet)).ToList();
        int every = (int)Math.Max(1, Math.Ceiling((under.Max(t => t.Width) + 7) / band));
        for (int i = 0; i < _columns.Count; i++)
        {
            var c = _columns[i];
            double left = Scale + band * i, x = left + (band - bar) / 2;
            if (i == _over) { dc.PushOpacity(0.08); dc.DrawRoundedRectangle(text, null, new Rect(left, 0, band, ground), 5, 5); dc.Pop(); }
            // counted from the last one: today always has its words
            if ((_columns.Count - 1 - i) % every == 0) dc.DrawText(under[i], new Point(Math.Clamp(left + band / 2 - under[i].Width / 2, Scale - 6, Math.Max(Scale, w - under[i].Width)), ground + 4));
            if (c.All <= 0) continue;
            double all = Math.Max(3, plot * c.All / top), at = ground;
            var parts = c.Parts.Where(p => p.Value > 0).ToList();
            // the whole column has round shoulders, its parts are cut out of it
            var shape = new StreamGeometry();
            double r = Math.Min(Round, Math.Min(bar / 2, all));
            using (var g = shape.Open())
            {
                g.BeginFigure(new Point(x, ground), true, true);
                g.LineTo(new Point(x, ground - all + r), false, false);
                g.ArcTo(new Point(x + r, ground - all), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
                g.LineTo(new Point(x + bar - r, ground - all), false, false);
                g.ArcTo(new Point(x + bar, ground - all + r), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
                g.LineTo(new Point(x + bar, ground), false, false);
            }
            shape.Freeze();
            dc.PushClip(shape);
            for (int p = 0; p < parts.Count; p++)
            {
                double tall = all * parts[p].Value / c.All, gap = p < parts.Count - 1 && tall > Gap + 1 ? Gap : 0;
                dc.DrawRectangle(parts[p].Ink, null, new Rect(x, at - tall + gap, bar, Math.Max(0.5, tall - gap)));
                at -= tall;
            }
            dc.Pop();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        double x = e.GetPosition(this).X;
        Light(_columns.Count == 0 || x < Scale ? -1 : Math.Clamp((int)((x - Scale) / Band), 0, _columns.Count - 1));
    }

    protected override void OnMouseLeave(MouseEventArgs e) => Light(-1);

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (_over >= 0) Picked?.Invoke(_over); }

    internal void Light(int i)
    {
        if (i == _over) return;
        _over = i;
        InvalidateVisual();
        _tip.Visibility = i < 0 ? Visibility.Collapsed : Visibility.Visible;
        if (i < 0) return;
        var c = _columns[i];
        TextBlock Text(string words, double size, string ink, FontWeight weight) => new() { Text = words, FontSize = size, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 230, Foreground = Ink(ink) };
        bool light = Ink("Fg") is SolidColorBrush { Color: var fg } && fg.R + fg.G + fg.B < 384;   // dark words: a light island
        _tip.Background = new SolidColorBrush(light ? Color.FromArgb(0xFA, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xF6, 0x24, 0x24, 0x2A));
        var all = new StackPanel();
        all.Children.Add(Text(c.Title, 11, "Fg2", FontWeights.Normal));
        all.Children.Add(Text(c.All > 0 ? Long(c.All) : L.T("не играли"), 14, "Fg", FontWeights.SemiBold));
        foreach (var p in c.Parts.Where(p => p.Value > 0).OrderByDescending(p => p.Value))
        {
            var time = Text(Long(p.Value), 11.5, "Fg", FontWeights.SemiBold);
            var name = Text(p.Name, 11.5, "Fg2", FontWeights.Normal);
            name.Margin = new Thickness(7, 0, 0, 0);
            all.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 0), Children = { new Border { Width = 10, Height = 3, CornerRadius = new CornerRadius(1.5), Background = p.Ink, Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center }, time, name } });
        }
        _tip.Child = all;
        InvalidateMeasure();
        InvalidateArrange();
    }
}
