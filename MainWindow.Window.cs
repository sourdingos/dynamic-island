using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// The island's window and where it takes the mouse.
/// Composed: a plain window that Windows puts together from what the graphics card drew, see-through by its alpha —
/// nothing is copied on the CPU, as a layered window is copied on every change. Layered: the window as it always was.
/// Either way clicks land only on what can be seen: the island's outline (not the square box around it, not its
/// shadow), the handle, a pill beside it; anywhere else they go to the window underneath.
/// </summary>
public partial class MainWindow
{
    private readonly bool _composed;
    private bool _yieldThrough, _shapeThrough, _hitFailLogged;
    // ahead of drawing: a click is not to wait for a frame
    private readonly DispatcherTimer _hitPoll = new(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(50) };
    private Point _cursorAt = new(double.NaN, double.NaN);
    private long _cursorAtTime;
    private Vector _cursorPace;      // pixels a millisecond
    private Point? _notOurs;         // the mouse was felt there on something drawn that takes no clicks (a light, a flake)

    /// <summary>
    /// "--window composed|layered" on the command line, else Settings.WindowMode; layered unless "composed" is asked for
    /// (and the graphics card draws it). Composed is a little smoother while Windows' compositor has time to spare (the
    /// open and fold at 59 frames a second against 57, the compositor at a third of the work), but each of its frames
    /// waits for the compositor: busy with a live wallpaper and the snowfall, it got 19-29 frames a second where the
    /// layered window kept 50-60.
    /// </summary>
    private static bool ComposedWanted(string[] args)
    {
        int i = Array.IndexOf(args, "--window");
        string want = i >= 0 ? args.ElementAtOrDefault(i + 1) ?? "" : Settings.Current.WindowMode;
        return want == "composed" && (RenderCapability.Tier >> 16) >= 2;
    }

    /// <summary>In the constructor, before the window exists: a plain window instead of a layered one.</summary>
    private void UseComposedWindow()
    {
        AllowsTransparency = false;
        // ClearType counts on an opaque background: on a see-through window its colour fringes would show
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
    }

    /// <summary>In SourceInitialized, after the window's message hook is in place.</summary>
    private void PrepareComposedWindow()
    {
        LiveGlass.Prepare(this);   // see-through by its alpha, no system border or rounding
        // Only a layered window lets clicks through (WS_EX_TRANSPARENT). With a constant alpha of 255 it is still drawn
        // and composed as a plain window. WPF takes the style off such a window on every move: see WindowMessage.
        int ex = Native.GetWindowLong(_hwnd, Native.GWL_EXSTYLE);
        Native.SetWindowLong(_hwnd, Native.GWL_EXSTYLE, ex | Native.WS_EX_LAYERED | WS_EX_TRANSPARENT);
        bool alpha = Native.SetLayeredWindowAttributes(_hwnd, 0, 255, Native.LWA_ALPHA);
        _shapeThrough = true;
        bool layered = (Native.GetWindowLong(_hwnd, Native.GWL_EXSTYLE) & Native.WS_EX_LAYERED) != 0;
        Log.Write($"island window: composed (layered for clicks: {layered}, alpha set: {alpha})");
    }

    /// <summary>From WndProc, first: true when the message was handled here.</summary>
    private bool WindowMessage(int msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == Native.WM_STYLECHANGING && _composed && unchecked((int)(long)wParam) == Native.GWL_EXSTYLE)
        {
            // WPF (HwndTarget) clears WS_EX_LAYERED on every move or resize of a window it doesn't draw see-through
            // itself. Kept here — STYLESTRUCT.styleNew is at offset 4 — and WPF still draws the window as a plain one.
            Marshal.WriteInt32(lParam, 4, Marshal.ReadInt32(lParam, 4) | Native.WS_EX_LAYERED);
            return true;
        }
        if (msg == Native.WM_MOUSEMOVE) UpdateClickThrough(felt: true);   // off the outline: the very next click goes through
        return false;
    }

    /// <summary>A few times a second, and about every frame near the island so it takes the cursor as it arrives.</summary>
    private void PollClickThrough()
    {
        SyncTopCatch();
        var want = TimeSpan.FromMilliseconds(UpdateClickThrough() ? 16 : 50);
        if (_hitPoll.Interval != want) _hitPoll.Interval = want;
    }

    /// <summary>
    /// Lets the cursor through unless it is on something of ours, or about to be. Returns whether it is near the island.
    /// This is asked now and then, and a hand may be on the island and have pressed before the next time, the sooner the busier the
    /// computer is; the click went to the window behind. So the island is ready before the cursor comes: a cursor flying towards it
    /// is awaited, and away from the shadow round the island a layered window needs to let nothing through (Windows does it by
    /// itself where nothing is drawn).
    /// </summary>
    /// <param name="felt">The mouse has moved over a point of this window that is drawn, and Windows gave it to us.</param>
    private bool UpdateClickThrough(bool felt = false)
    {
        if (_hwnd == IntPtr.Zero) return false;
        Native.GetCursorPos(out var c);
        if (_fakeCursor is Native.POINT fake) c = fake;
        var at = new Point(c.X, c.Y);
        FollowCursor(at);
        bool catches;
        try
        {
            catches = _dragging || Mouse.Captured != null || CatchesClicks(at) || ComingHere(at);   // in the hand (a drag, a slider) it keeps the cursor
            if (catches) _notOurs = null;
            else if (!_composed && SomethingToClick)
            {
                if (felt) _notOurs = at;
                else if (_notOurs is { } there && (at - there).Length > 60) _notOurs = null;
                catches = _notOurs == null && !InShadow(at);
            }
        }
        catch (InvalidOperationException e)
        {
            catches = !_composed;   // as the window was without this: a composed window would block the screen
            if (!_hitFailLogged) { _hitFailLogged = true; Log.Write("island window: hit test failed: " + e.Message); }
        }
        if (catches == _shapeThrough)
        {
            _shapeThrough = !catches;
            ApplyClickThrough();
        }
        return NearIsland(at);
    }

    private void ApplyClickThrough()
    {
        if (_hwnd == IntPtr.Zero) return;
        bool on = _yieldThrough || _shapeThrough;
        int ex = Native.GetWindowLong(_hwnd, Native.GWL_EXSTYLE);
        if (((ex & WS_EX_TRANSPARENT) != 0) == on) return;
        Native.SetWindowLong(_hwnd, Native.GWL_EXSTYLE, on ? ex | WS_EX_TRANSPARENT : ex & ~WS_EX_TRANSPARENT);
    }

    /// <summary>How fast the cursor goes, from where it was a moment ago.</summary>
    private void FollowCursor(Point at)
    {
        long now = Environment.TickCount64, ms = now - _cursorAtTime;
        if (ms is >= 0 and < 6) return;
        _cursorPace = ms is > 0 and < 160 && !double.IsNaN(_cursorAt.X) ? (at - _cursorAt) / ms : new Vector();
        (_cursorAt, _cursorAtTime) = (at, now);
    }

    /// <summary>At its pace the cursor will be on the island, or on a circle beside it, within the next few looks at it. A slow one is seen in time without this.</summary>
    private bool ComingHere(Point at)
    {
        if (!SomethingToClick || GhostNow || _yieldThrough || _cursorPace.Length < 0.2 || IslandOnScreen(2) is not { } r) return false;
        if (_sidesShown) foreach (var m in _sideMinis) if (m.View.IsVisible) r.Union(new Rect(m.View.PointToScreen(new Point(0, 0)), m.View.PointToScreen(new Point(m.View.ActualWidth, m.View.ActualHeight))));
        return Crosses(at, at + _cursorPace * 90, r);
    }

    /// <summary>Does the way from one point to the other touch the rectangle?</summary>
    internal static bool Crosses(Point a, Point b, Rect r)
    {
        double from = 0, to = 1;
        foreach (var (p, d, lo, hi) in new[] { (a.X, b.X - a.X, r.Left, r.Right), (a.Y, b.Y - a.Y, r.Top, r.Bottom) })
        {
            if (Math.Abs(d) < 1e-9) { if (p < lo || p > hi) return false; continue; }
            double t1 = (lo - p) / d, t2 = (hi - p) / d;
            from = Math.Max(from, Math.Min(t1, t2));
            to = Math.Min(to, Math.Max(t1, t2));
        }
        return from <= to;
    }

    /// <summary>The island (or its handle) is there to be clicked at all.</summary>
    private bool SomethingToClick => IsVisible && Root.Visibility == Visibility.Visible && Root.IsHitTestVisible && Root.Opacity >= 0.05 && !_fullscreenHidden && !_yieldThrough && !GhostNow && (Island.IsVisible || Handle.IsVisible);

    /// <summary>Near enough to be on the shadow, or on something that hangs on the island.</summary>
    private bool InShadow(Point screen)
    {
        if (MouseOnly() is not { } r) return true;
        double reach = 60 * UiScale * Dpi;
        r.Inflate(reach, reach);
        return r.Contains(screen);
    }

    private Rect? MouseOnly() => Island.IsVisible ? IslandOnScreen(0)
        : Handle.IsVisible && PresentationSource.FromVisual(Handle) != null ? new Rect(Handle.PointToScreen(new Point(0, 0)), Handle.PointToScreen(new Point(Handle.ActualWidth, Handle.ActualHeight))) : null;

    /// <summary>Is there something of ours to click at this screen point?</summary>
    private bool CatchesClicks(Point screen)
    {
        if (!IsVisible || Root.Visibility != Visibility.Visible || !Root.IsHitTestVisible || Root.Opacity < 0.05 || PresentationSource.FromVisual(Root) == null) return false;
        if (!GhostNow && OnOutline(screen)) return true;   // see-through: only what lies beside it (a pill with a word to put back) takes a click
        bool hit = false;
        VisualTreeHelper.HitTest(Root, SkipForClicks, _ => { hit = true; return HitTestResultBehavior.Stop; }, new PointHitTestParameters(Root.PointFromScreen(screen)));
        return hit;
    }

    /// <summary>The island's own outline as drawn now (with its waves, its pull towards the cursor, its ears), and what is left between it and the top of the screen.</summary>
    private bool OnOutline(Point screen)
    {
        if (!Island.IsVisible || !Island.IsHitTestVisible || Island.Opacity < 0.05 || IslandShape.Data is not Geometry shape || PresentationSource.FromVisual(IslandShape) == null) return false;
        return shape.FillContains(IslandShape.PointFromScreen(screen), 0.25, ToleranceType.Absolute)
            || TopCatch.IsVisible && new Rect(TopCatch.RenderSize).Contains(TopCatch.PointFromScreen(screen));
    }

    /// <summary>
    /// A hand throws the cursor up until the screen ends: its tip is then in the few pixels above the island, its arrow lies on the
    /// island, and the click went to the window behind. Where the island floats at the very top, that strip is the island's too:
    /// drawn, though nobody can see it (a layered window takes no clicks where nothing is drawn).
    /// </summary>
    private void SyncTopCatch()
    {
        double gap = IslandTopMargin;
        bool wanted = _edge == Edge.Free && gap > 0 && !_hidden && !_dragging && _py.Value <= _edgeScreen.Top + 2;
        if (wanted != (TopCatch.Visibility == Visibility.Visible)) TopCatch.Visibility = wanted ? Visibility.Visible : Visibility.Collapsed;
        double high = gap / UiScale + 6;   // and a little past the screen: the island gives way under the cursor
        if (!wanted || TopCatch.Height == high) return;
        TopCatch.Height = high;
        TopCatch.Margin = new Thickness(0, -high, 0, 0);
    }

    // the island itself counts by its outline (above); elsewhere what is hidden or has nothing to see lets the cursor
    // through, as a layered window's empty pixels do
    private HitTestFilterBehavior SkipForClicks(DependencyObject d)
    {
        if (d == Island || d is UIElement { IsVisible: false } or UIElement { IsHitTestVisible: false } or UIElement { Opacity: < 0.05 })
            return HitTestFilterBehavior.ContinueSkipSelfAndChildren;
        bool empty = d switch { Panel p => Clear(p.Background), Border b => Clear(b.Background), _ => false };
        return empty ? HitTestFilterBehavior.ContinueSkipSelf : HitTestFilterBehavior.Continue;
    }

    private static bool Clear(Brush? b) => b == null || b.Opacity <= 0 || b is SolidColorBrush { Color.A: 0 };

    /// <summary>Within reach of the island (or of the handle while it is put away).</summary>
    private bool NearIsland(Point screen)
    {
        FrameworkElement? el = Island.IsVisible ? Island : Handle.IsVisible ? Handle : null;
        if (el == null || PresentationSource.FromVisual(el) == null) return false;
        var r = new Rect(el.PointToScreen(new Point(0, 0)), el.PointToScreen(new Point(el.ActualWidth, el.ActualHeight)));
        r.Inflate(_sidesShown ? 340 : 120, 120);   // the circles beside it reach further
        return r.Contains(screen);
    }
}
