using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Views;

/// <summary>
/// Own: the shadow of the open island out of one small picture, drawn beforehand: its corners as they are, its sides stretched
/// between them. The shadow itself is a blur 34 wide over all of the island; worked out anew for every frame of the way from one
/// size to another, it was the dearest thing on that way (and each frame wanted a picture of another size on the graphics card).
/// Fits a shape both sides of which are longer than its two corners with their blur: <see cref="Fits"/>.
/// </summary>
public sealed class SoftShadow : FrameworkElement
{
    /// <summary>How far the picture goes on under the shape's rim, whose outline may ripple.</summary>
    internal const double Under = 8;

    /// <summary>A picture's pieces: 0…2 the upper row, 3 and 4 the sides, 5…7 the lower row.</summary>
    private sealed record Picture(ImageSource[] Pieces);
    /// <summary>What a shadow looks like: as the effect that casts it (DropShadowEffect, straight down).</summary>
    public readonly record struct Look(int Radius, double Blur, double Down, Color Color, double Opacity)
    {
        /// <summary>From the corner to where a side is the same all along: the corner itself and the blur's reach.</summary>
        internal double Corner => Math.Ceiling(Radius + Blur);
        /// <summary>The room its picture leaves round the shape.</summary>
        internal double Out => Math.Ceiling(Blur + Down) + 2;
    }

    private static readonly Dictionary<Look, Picture> Pictures = [];

    private Look _look;
    private Picture? _picture;
    private double _w, _h;

    public SoftShadow()
    {
        IsHitTestVisible = false;
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);   // the pieces share their borders: no thin light lines between them
    }

    /// <summary>The pictures are made for every other radius: the difference is lost in the blur.</summary>
    public static Look LookOf(double radius, double blur, double down, Color color, double opacity) => new((int)Math.Round(Math.Clamp(radius, 0, 60) / 2) * 2, blur, down, color, Math.Round(opacity, 2));

    /// <summary>Is there room for the corners with their blur?</summary>
    public static bool Fits(double w, double h, Look look) => Math.Min(w, h) >= 2 * look.Corner + 2;

    /// <summary>Shows it round a shape of this size. False when its picture isn't made yet (<see cref="Make"/>).</summary>
    public bool Show(double w, double h, Look look)
    {
        if (_picture != null && look == _look && Math.Abs(w - _w) < 0.01 && Math.Abs(h - _h) < 0.01) return true;
        if (!Pictures.TryGetValue(look, out var picture)) return false;
        (_look, _picture, _w, _h) = (look, picture, w, h);
        InvalidateVisual();
        return true;
    }

    public static bool Made(Look look) => Pictures.ContainsKey(look);

    /// <summary>Draws the picture for this look (a few milliseconds: while nothing else goes on). A blur needs no more pixels on a fine screen.</summary>
    public static void Make(Look look)
    {
        if (Pictures.ContainsKey(look)) return;
        if (Pictures.Count >= 40) foreach (var old in Pictures.Keys.Where(l => l.Color != look.Color).ToList()) Pictures.Remove(old);   // songs have come and gone
        double c = look.Corner, o = look.Out, side = 2 * c + 2, all = side + 2 * o, round = Math.Max(0, look.Radius - Under * 0.6);
        var outside = new GeometryGroup
        {
            FillRule = FillRule.EvenOdd,
            Children = { new RectangleGeometry(new Rect(-o - 1, -o - 1, all + 2, all + 2)), new RectangleGeometry(new Rect(Under, Under, side - 2 * Under, side - 2 * Under), round, round) },
        };
        // the shadow alone, not the shape that casts it: under the rim there is nothing else either
        var path = new System.Windows.Shapes.Path
        {
            Data = new RectangleGeometry(new Rect(0, look.Down, side, side), look.Radius, look.Radius), Fill = new SolidColorBrush(look.Color), Opacity = look.Opacity,
            Effect = new BlurEffect { Radius = look.Blur, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance },
        };
        var cut = new System.Windows.Controls.Canvas { Clip = outside, Children = { path } };
        var room = new System.Windows.Controls.Canvas { Width = all, Height = all, Children = { cut } };
        System.Windows.Controls.Canvas.SetLeft(cut, o);
        System.Windows.Controls.Canvas.SetTop(cut, o);
        room.Measure(new Size(all, all));
        room.Arrange(new Rect(0, 0, all, all));
        int px = (int)all;
        var whole = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32);
        whole.Render(room);
        ImageSource Cut(int x, int y, int w, int h)
        {
            var pixels = new byte[w * h * 4];
            whole.CopyPixels(new Int32Rect(x, y, w, h), pixels, w * 4, 0);
            var piece = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, pixels, w * 4);
            piece.Freeze();
            return piece;
        }
        int a = (int)(o + c), b = a + 2;   // a corner, the two pixels in the middle, the other corner
        Pictures[look] = new([Cut(0, 0, a, a), Cut(a, 0, 2, a), Cut(b, 0, a, a), Cut(0, a, a, 2), Cut(b, a, a, 2), Cut(0, b, a, a), Cut(a, b, 2, a), Cut(b, b, a, a)]);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_picture is not { } p || _w < 1 || _h < 1) return;
        double c = _look.Corner, o = _look.Out, midW = Math.Max(0, _w - 2 * c), midH = Math.Max(0, _h - 2 * c), big = o + c;
        dc.DrawImage(p.Pieces[0], new Rect(-o, -o, big, big));
        dc.DrawImage(p.Pieces[1], new Rect(c, -o, midW, big));
        dc.DrawImage(p.Pieces[2], new Rect(_w - c, -o, big, big));
        dc.DrawImage(p.Pieces[3], new Rect(-o, c, big, midH));
        dc.DrawImage(p.Pieces[4], new Rect(_w - c, c, big, midH));
        dc.DrawImage(p.Pieces[5], new Rect(-o, _h - c, big, big));
        dc.DrawImage(p.Pieces[6], new Rect(c, _h - c, midW, big));
        dc.DrawImage(p.Pieces[7], new Rect(_w - c, _h - c, big, big));
    }
}
