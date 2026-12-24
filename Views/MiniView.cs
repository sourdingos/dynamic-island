using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// A small part of the folded capsule or a circle beside it: an icon that lights up, a ring with a number, a value with its
/// icon, a little graph, a program's icon with its name… One element drawn in one go: a dozen of them cost the island
/// next to nothing, and one is drawn again only when what it shows has changed.
/// </summary>
public sealed class MiniView : FrameworkElement
{
    /// <summary>What it shows now. <paramref name="Level"/>: 0…1, how full the ring is and the graph's next point (NaN: nothing to measure).</summary>
    public readonly record struct Face(string Glyph = "", string Text = "", string Short = "", string Over = "", double Level = double.NaN, bool On = false, bool Dim = false, ImageSource? Picture = null, bool Symbol = false, Color? Ink = null)
    {
        public bool Same(in Face o) => Glyph == o.Glyph && Text == o.Text && Short == o.Short && Over == o.Over && On == o.On && Dim == o.Dim && Picture == o.Picture && Symbol == o.Symbol && Ink == o.Ink
            && (double.IsNaN(Level) ? double.IsNaN(o.Level) : Math.Abs(Level - o.Level) < 0.004);
    }

    private const int Points = 24;

    private readonly string _look;
    private readonly double _d;          // its height (DIP); a circle's width too
    private readonly bool _alone;        // beside the capsule, on a plate of its own
    private readonly Queue<double> _past = new();
    private Face _face;
    private double _width;               // of a wide one: it gives way only to a noticeably shorter text
    private bool _over, _down;
    private readonly ScaleTransform _grow = new(1, 1);

    /// <summary>For whoever moves it to its place.</summary>
    public TranslateTransform Slide { get; } = new();

    /// <param name="look">"icon", "fill" (a picture as big as the circle), "ring", "num", "value", "graph", "name", "text", "leaf" or "dial"</param>
    public MiniView(string look, double size, bool alone, Color tint)
    {
        (_look, _d, _alone, Tint) = (look, size, alone, tint);
        SetResourceReference(InkProperty, "Fg");
        SetResourceReference(QuietProperty, "Fg3");
        SetResourceReference(TrackProperty, "TrackBg");
        SetResourceReference(PlateProperty, "SidePlate");
        SetResourceReference(RimProperty, "GlassRim");
        RenderTransformOrigin = new Point(0.5, 0.5);
        RenderTransform = new TransformGroup { Children = { _grow, Slide } };
        UseLayoutRounding = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    public Color Tint { get; }
    /// <summary>The colour the user has chosen for its icon, if any (it is the Tint then as well).</summary>
    public Color? Chosen { get; init; }
    /// <summary>The circle's own colour: #RRGGBB, "icon" (the main one of its picture) or "" (the capsule's).</summary>
    public string Back { get; init; } = "";
    private Color? BackColor => !_alone ? null : Back == "icon" ? _face.Picture is BitmapSource icon ? IconArt.Behind(IconArt.Of(icon)) : null : Theme.Parse(Back);
    /// <summary>The widest text it usually has ("100%"): room is kept for it, or the capsule would change its width with every digit.</summary>
    public string Room { get; init; } = "";
    public string Look => _look;
    public Face Shown => _face;

    /// <summary>A click on it (null: it isn't for clicking, the capsule gets the click), and the wheel over it: 1 up, -1 down.</summary>
    public Action? Press { get; set; }
    public Action<int>? Wheel { get; set; }

    // the theme's brushes, followed as they change
    private static DependencyProperty Themed(string name) => DependencyProperty.Register(name, typeof(Brush), typeof(MiniView), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty InkProperty = Themed("Ink"), QuietProperty = Themed("Quiet"), TrackProperty = Themed("Track"), PlateProperty = Themed("Plate"), RimProperty = Themed("Rim");
    private Brush Of(DependencyProperty p) => GetValue(p) as Brush ?? Brushes.Gray;

    private bool Wide => _look is "value" or "graph" or "name" or "text";

    public void Show(in Face face)
    {
        if (_look == "graph" && !double.IsNaN(face.Level))
        {
            _past.Enqueue(face.Level);
            if (_past.Count > Points) _past.Dequeue();
        }
        else if (face.Same(_face)) return;
        _face = face;
        if (Wide)
        {
            double w = WidthNow();
            if (w > _width || w < _width - 9) { _width = w; InvalidateMeasure(); }
        }
        InvalidateVisual();
    }

    // ---------------------------------------------------------------- size

    private double Font => _alone ? _d * 0.375 : 12.5;
    private double GlyphSize => _alone ? _d * 0.42 : _d * 0.62;
    private double Pad => _alone ? _d * 0.34 : _look == "name" ? 7 : 1;   // a name lights up with a plate behind it
    private const double Between = 5, GraphWidth = 38;

    private double WidthNow()
    {
        double text = Math.Max(TextOf(Words, Font).WidthIncludingTrailingWhitespace, Room.Length > 0 && _look != "name" ? TextOf(Room, Font).WidthIncludingTrailingWhitespace : 0);
        double icon = _look == "text" || _face.Glyph.Length == 0 && _face.Picture == null ? 0 : IconRoom + (text > 0 ? Between : 0);
        double graph = _look == "graph" ? GraphWidth + Between : 0;
        return Math.Max(_alone ? _d : 0, Math.Ceiling(Pad * 2 + icon + graph + text));
    }

    private double IconRoom => _face.Picture != null ? Math.Round(GlyphSize * 1.3) : Math.Ceiling(GlyphSize * 1.05);
    private string Words => _face.Text;

    protected override Size MeasureOverride(Size available)
    {
        if (Wide && _width == 0) _width = WidthNow();
        return new Size(Wide ? _width : _d, _d);
    }

    protected override Size ArrangeOverride(Size final) => new(Wide ? _width : _d, _d);

    // ---------------------------------------------------------------- drawing

    private FormattedText TextOf(string s, double size, Brush? brush = null, FontWeight? weight = null, bool icon = false) => new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        icon ? _face.Symbol ? SymbolFace : IconFace : new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, weight ?? FontWeights.SemiBold, FontStretches.Normal),
        Math.Max(1, size), brush ?? Of(InkProperty), null, TextFormattingMode.Ideal, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private static readonly Typeface IconFace = new(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface SymbolFace = new(new FontFamily("Segoe UI Symbol"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private static Brush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    protected override void OnRender(DrawingContext dc)
    {
        double w = Wide ? Math.Max(_width, 1) : _d, h = _d;
        bool lit = _face.On && _look is "icon" or "name";
        var all = new Rect(0, 0, w, h);
        // under the cursor all of it is felt, not just the lines drawn
        dc.DrawRectangle(Brushes.Transparent, null, all);
        var back = lit ? null : BackColor;
        if (_alone)
        {
            dc.DrawRoundedRectangle(lit ? Solid(Tint) : back is { } own ? Solid(own) : Of(PlateProperty), lit ? null : new Pen(Of(RimProperty), 1), new Rect(0.5, 0.5, w - 1, h - 1), h / 2 - 0.5, h / 2 - 0.5);
            if (_over && !lit)
            {
                dc.PushOpacity(0.10);
                dc.DrawRoundedRectangle(Of(InkProperty), null, all, h / 2, h / 2);
                dc.Pop();
            }
        }
        else if (lit) dc.DrawRoundedRectangle(Solid(Tint), null, all, h / 2, h / 2);

        var ink = lit ? WallpaperLayout.Contrast(1, WallpaperLayout.Luminance(Tint)) >= 1.5 ? Brushes.White : Solid(IconArt.InkOn(Tint)) : back is { } on ? Solid(IconArt.InkOn(on)) : _face.Dim ? Of(QuietProperty) : Of(InkProperty);
        var mid = new Point(w / 2, h / 2);
        switch (_look)
        {
            case "ring": Ring(dc, mid); DrawIcon(dc, mid, GlyphSize * (_alone ? 0.92 : 0.8), IconInk(ink)); break;
            case "num":
                Ring(dc, mid);
                if (_face.Short.Length == 0) DrawIcon(dc, mid, GlyphSize * 0.85, IconInk(ink));
                else Centre(dc, TextOf(_face.Short, _d * (_face.Short.Length > 2 ? 0.29 : 0.35), ink), mid);
                break;
            case "fill": Fill(dc, mid, ink); break;
            case "leaf": Leaf(dc, mid, ink); break;
            case "dial": Dial(dc, mid); break;
            case "value" or "name" or "graph" or "text": Row(dc, w, h, ink); break;
            default: DrawIcon(dc, mid, GlyphSize, IconInk(ink)); Count(dc, w); break;
        }
    }

    /// <summary>
    /// An icon that lights up is of the text's colour until it does; one that only shows something has its own. A chosen one comes
    /// before both, unless it can't be told from the circle; and an icon's own might not be told from a circle of another colour.
    /// </summary>
    private Brush IconInk(Brush ink)
    {
        if (_face.On && _look is "icon" or "name" || _face.Dim) return ink;
        var back = BackColor;
        if (Chosen is { } chosen && (back is not { } on || IconArt.Reads(chosen, on))) return Solid(chosen);
        return back == null && _face.Ink is { } own ? Solid(own) : ink;
    }

    private void DrawIcon(DrawingContext dc, Point mid, double size, Brush ink)
    {
        if (_face.Picture is { } pic)
        {
            double d = Math.Round(size * 1.3), k = Math.Min(d / Math.Max(1, pic.Width), d / Math.Max(1, pic.Height));
            if (_face.Dim) dc.PushOpacity(0.5);
            dc.DrawImage(pic, new Rect(mid.X - pic.Width * k / 2, mid.Y - pic.Height * k / 2, pic.Width * k, pic.Height * k));
            if (_face.Dim) dc.Pop();
            return;
        }
        if (_face.Glyph.Length > 0) Centre(dc, TextOf(_face.Glyph, size, ink, icon: true), mid);
    }

    /// <summary>
    /// The picture as big as the circle: a solid square or disc cut to it, whatever empty margin its file has; any other
    /// (a letter, a bird) as big as fits inside, on the circle's colour.
    /// </summary>
    private void Fill(DrawingContext dc, Point mid, Brush ink)
    {
        if (_face.Picture is not BitmapSource pic) { DrawIcon(dc, mid, GlyphSize * 1.15, IconInk(ink)); return; }
        var shape = IconArt.Of(pic);
        // its box in the picture's own units; the picture is drawn whole, so large and so placed that the box is where it has to be
        double ux = pic.Width / pic.PixelWidth, uy = pic.Height / pic.PixelHeight;
        var box = new Rect(shape.Box.X * ux, shape.Box.Y * uy, shape.Box.Width * ux, shape.Box.Height * uy);
        double side = shape.Solid ? _d : _d * 0.7, k = side / Math.Max(0.1, shape.Solid ? Math.Min(box.Width, box.Height) : Math.Max(box.Width, box.Height));
        if (_face.Dim) dc.PushOpacity(0.5);
        if (shape.Solid) dc.PushClip(new EllipseGeometry(mid, _d / 2, _d / 2));
        dc.DrawImage(pic, new Rect(mid.X - (box.X + box.Width / 2) * k, mid.Y - (box.Y + box.Height / 2) * k, pic.Width * k, pic.Height * k));
        if (shape.Solid) dc.Pop();
        if (_face.Dim) dc.Pop();
        if (!_over || !shape.Solid) return;
        dc.PushOpacity(0.12);
        dc.DrawEllipse(Brushes.White, null, mid, _d / 2, _d / 2);
        dc.Pop();
    }

    private static void Centre(DrawingContext dc, FormattedText t, Point mid) => dc.DrawText(t, new Point(mid.X - t.WidthIncludingTrailingWhitespace / 2, mid.Y - t.Height / 2));

    private void Ring(DrawingContext dc, Point mid)
    {
        double thick = Math.Max(2, _d * 0.075), r = _d / 2 - thick / 2 - (_alone ? 2.5 : 0.5);
        dc.DrawEllipse(null, new Pen(Of(TrackProperty), thick), mid, r, r);
        if (double.IsNaN(_face.Level)) return;
        double part = Math.Clamp(_face.Level, 0, 1);
        if (part < 0.005) return;
        var pen = new Pen(Solid(Tint), thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (part > 0.995) { dc.DrawEllipse(null, pen, mid, r, r); return; }
        double a = part * Math.Tau;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(mid.X, mid.Y - r), false, false);
            c.ArcTo(new Point(mid.X + r * Math.Sin(a), mid.Y - r * Math.Cos(a)), new Size(r, r), 0, part > 0.5, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }

    /// <summary>A leaf of the calendar: the day of the week over the day.</summary>
    private void Leaf(DrawingContext dc, Point mid, Brush ink)
    {
        var over = TextOf(_face.Over, _d * 0.25, Solid(Tint), FontWeights.Bold);
        var day = TextOf(_face.Short, _d * 0.44, ink);
        double lap = _d * 0.13, top = mid.Y - (over.Height + day.Height - lap) / 2;   // a line's own room above and below its letters
        dc.DrawText(over, new Point(mid.X - over.Width / 2, top));
        dc.DrawText(day, new Point(mid.X - day.Width / 2, top + over.Height - lap));
    }

    /// <summary>A clock with hands: Level is the part of twelve hours gone.</summary>
    private void Dial(DrawingContext dc, Point mid)
    {
        double r = _d / 2 - (_alone ? 3 : 0.5);
        var ink = Of(InkProperty);
        var tick = new Pen(Of(QuietProperty), 1);
        if (!_alone) dc.DrawEllipse(null, new Pen(Of(TrackProperty), 1.2), mid, r, r);
        Point At(double turn, double far) => new(mid.X + Math.Sin(turn * Math.Tau) * far, mid.Y - Math.Cos(turn * Math.Tau) * far);
        for (int i = 0; i < 4; i++) dc.DrawLine(tick, At(i / 4.0, r - 0.5), At(i / 4.0, r - _d * 0.09));
        if (double.IsNaN(_face.Level)) return;
        double hour = _face.Level, minute = _face.Level * 12 % 1;
        Pen Hand(Brush b, double k) => new(b, Math.Max(1.4, _d * k)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawLine(Hand(ink, 0.075), mid, At(hour, r * 0.5));
        dc.DrawLine(Hand(Solid(Tint), 0.055), mid, At(minute, r * 0.76));
        dc.DrawEllipse(ink, null, mid, _d * 0.045, _d * 0.045);
    }

    /// <summary>The icon, the graph and the words side by side.</summary>
    private void Row(DrawingContext dc, double w, double h, Brush ink)
    {
        var text = TextOf(Words, Font, ink);
        bool icon = _look != "text" && (_face.Glyph.Length > 0 || _face.Picture != null);
        double inside = (icon ? IconRoom : 0) + (_look == "graph" ? GraphWidth : 0) + text.WidthIncludingTrailingWhitespace + (icon && Words.Length > 0 ? Between : 0) + (_look == "graph" ? Between : 0);
        double x = Math.Max(Pad, (w - inside) / 2);
        if (icon)
        {
            DrawIcon(dc, new Point(x + IconRoom / 2, h / 2), GlyphSize, IconInk(ink));
            x += IconRoom + (Words.Length > 0 || _look == "graph" ? Between : 0);
        }
        if (_look == "graph") { Graph(dc, new Rect(x, h * 0.28, GraphWidth, h * 0.44)); x += GraphWidth + Between; }
        dc.DrawText(text, new Point(x, (h - text.Height) / 2));
    }

    private void Graph(DrawingContext dc, Rect r)
    {
        dc.DrawLine(new Pen(Of(TrackProperty), 1), new Point(r.Left, r.Bottom), new Point(r.Right, r.Bottom));
        if (_past.Count < 2) return;
        double top = Math.Max(0.2, _past.Max());   // a quiet line isn't blown up to a mountain
        var line = new StreamGeometry();
        var fill = new StreamGeometry();
        using (var c = line.Open())
        using (var f = fill.Open())
        {
            double step = r.Width / (Points - 1), x = r.Right - (_past.Count - 1) * step;
            f.BeginFigure(new Point(x, r.Bottom), true, true);
            bool first = true;
            foreach (double v in _past)
            {
                var p = new Point(x, r.Bottom - Math.Clamp(v / top, 0, 1) * r.Height);
                if (first) c.BeginFigure(p, false, false); else c.LineTo(p, true, true);
                f.LineTo(p, false, false);
                first = false;
                x += step;
            }
            f.LineTo(new Point(r.Right, r.Bottom), false, false);
        }
        line.Freeze(); fill.Freeze();
        dc.DrawGeometry(Solid(Color.FromArgb(0x38, Tint.R, Tint.G, Tint.B)), null, fill);
        dc.DrawGeometry(null, new Pen(Solid(Tint), 1.4) { LineJoin = PenLineJoin.Round }, line);
    }

    /// <summary>How many there are (messages, things to do), on the icon's shoulder.</summary>
    private void Count(DrawingContext dc, double w)
    {
        if (_face.Short.Length == 0) return;
        var n = TextOf(_face.Short, Math.Max(8, _d * 0.27), Brushes.White, FontWeights.Bold);
        double hh = Math.Max(11, _d * 0.4), ww = Math.Max(hh, n.Width + hh * 0.5);
        var at = new Rect(w - ww + (_alone ? 2 : 3), _alone ? -1 : -3, ww, hh);
        dc.DrawRoundedRectangle(Solid(Tint), null, at, hh / 2, hh / 2);
        dc.DrawText(n, new Point(at.X + (ww - n.Width) / 2, at.Y + (hh - n.Height) / 2));
    }

    // ---------------------------------------------------------------- the mouse

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        if (Press == null && Wheel == null) return;
        _over = true;
        Grow(_alone ? 1.12 : 1.06);
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _over = false;
        if (!_down) Grow(1);
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Press == null) { base.OnMouseLeftButtonDown(e); return; }
        e.Handled = _down = true;
        CaptureMouse();   // it shrinks under the press: a cursor near its rim would be off it before the button is up
        Grow(0.9);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (!_down) return;
        _down = false;
        Grow(_over ? _alone ? 1.12 : 1.06 : 1);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (Press == null || !_down) { base.OnMouseLeftButtonUp(e); return; }
        e.Handled = true;
        _down = false;
        ReleaseMouseCapture();
        Grow(_over ? _alone ? 1.12 : 1.06 : 1);
        var at = e.GetPosition(this);
        if (at.X > -8 && at.Y > -8 && at.X < ActualWidth + 8 && at.Y < ActualHeight + 8) Press();   // taken away from it first: not a click
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (Wheel == null) { base.OnMouseWheel(e); return; }
        e.Handled = true;
        Wheel(e.Delta > 0 ? 1 : -1);
    }

    private void Grow(double to)
    {
        if (Motion.Reduced) return;
        var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(to < 1 ? 80 : 220)) { EasingFunction = to < 1 ? null : new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut } };
        _grow.BeginAnimation(ScaleTransform.ScaleXProperty, a);
        _grow.BeginAnimation(ScaleTransform.ScaleYProperty, a);
    }
}
