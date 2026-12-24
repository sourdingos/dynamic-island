using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: what keeps the way from one size to another even: work that every frame of it used to do again (or that fell into the
/// middle of it) is done before it, once.
/// </summary>
public partial class MainWindow
{
    // ---------------------------------------------------------------- the shadow

    private long _shadowColoursTill;     // the shadow glows in a colour or changes it: it can't be a ready picture meanwhile
    private bool _shadowsAsked;

    private Views.SoftShadow.Look ShadowLook(double radius) => Views.SoftShadow.LookOf(radius, IslandShadow.BlurRadius, IslandShadow.ShadowDepth, IslandShadow.Color, IslandShadow.Opacity);

    /// <summary>
    /// The shadow of the outline as it is now: of a large island a ready picture with its sides stretched, else (a small or an
    /// attached one, a notice's drop, a coloured flash) worked out for it, as it always was.
    /// </summary>
    private void FollowShadow(Geometry outline, double w, double h)
    {
        if (!_settings.ShowShadow) { ShadowParts(Visibility.Collapsed, Visibility.Collapsed); return; }   // none: nothing is laid out, cut and drawn for it
        ShadowHost.Width = w;
        ShadowHost.Height = Math.Max(1, h);
        bool soft = false;
        if (!Attached && _bubbleNow.R <= 0 && _dropNow.R <= 0 && Environment.TickCount64 > _shadowColoursTill)
        {
            var look = ShadowLook(Radius(Math.Min(w, h)));
            if (Views.SoftShadow.Fits(w, h, look)) { soft = ShadowSoft.Show(w, h, look); if (!soft) ShadowsAhead(); }
        }
        if (soft) ShadowParts(Visibility.Visible, Visibility.Collapsed); else ShadowParts(Visibility.Collapsed, Visibility.Visible);
        if (soft && !SeenThrough) { ShadowCut.Clip = null; return; }   // an opaque island covers what the picture has under its rim
        // a box with the outline as a hole by the even-odd rule: the same clip as box minus outline, without working out
        // their difference every frame the island moves (a sum on the render thread, each frame)
        var outside = new GeometryGroup { FillRule = FillRule.EvenOdd, Children = { new RectangleGeometry(new Rect(-200, -200, w + 400, h + 400)), outline } };
        outside.Freeze();
        if (soft) { ShadowCut.Clip = outside; return; }
        IslandShadowPath.Data = outline;
        IslandShadowPath.Clip = outside;   // (inside the ready picture: laid over that, it was cut out again for each redraw of the island)
    }

    private void ShadowParts(Visibility ready, Visibility exact)
    {
        if (ShadowCut.Visibility != ready) ShadowCut.Visibility = ready;
        if (ShadowKept.Visibility != exact) ShadowKept.Visibility = exact;
    }

    /// <summary>What is behind the island shows through its body.</summary>
    private bool SeenThrough => ClearBlur || !FrostHost.IsVisible && !PhotoHost.IsVisible && (FindResource("IslandBg") as SolidColorBrush)?.Color.A != 255;

    private int _shadowsSoon;

    /// <summary>The shadow gets another look (a theme, the colour of a song's cover): its pictures are there before the island opens the next time.</summary>
    private async void ShadowsSoon(int ms)
    {
        int asked = ++_shadowsSoon;
        await Task.Delay(ms);
        if (asked == _shadowsSoon && !_shutDown) ShadowsAhead();
    }

    /// <summary>The pictures of the shadow for the radii the corners go through, one at a time while nothing else goes on.</summary>
    private async void ShadowsAhead()
    {
        if (_shadowsAsked || !_settings.ShowShadow || Attached) return;
        _shadowsAsked = true;
        try
        {
            for (bool more = true; more; )
            {
                await Task.Delay(40);
                more = await Dispatcher.InvokeAsync(() =>
                {
                    if (Morphing) return true;
                    double open = RestRadius(600), pill = RestRadius(CompactHeight);
                    for (double r = Math.Max(open, pill); r >= Math.Min(open, pill) - 1; r -= 2)
                        if (ShadowLook(r) is var look && !Views.SoftShadow.Made(look)) { Views.SoftShadow.Make(look); return true; }
                    return false;
                }, DispatcherPriority.ApplicationIdle);
            }
        }
        finally { _shadowsAsked = false; }
    }

    // ---------------------------------------------------------------- the page that comes

    private FrameworkElement? _pageDue;      // asked for, and being drawn before anything moves
    private double _pageDueSlide;
    private int _pageDueFrames;
    private bool _pageDueFull;
    private long _pageDueSince;
    private TimeSpan _pageDueLast;

    /// <summary>
    /// A page is dearest the first time it is drawn: its words, covers and rounded corners all at once. That used to fall into the
    /// first steps of the way to its size, and the island stood still there for a moment. So it is laid out and drawn first, a
    /// hundredth of it to be seen, under the page that is still there; when the frames flow again, everything sets out together.
    /// Both pages go their way as pictures (<see cref="KeepPage"/>): scaled a little in every frame, each rounded corner on them
    /// would be worked out anew.
    /// </summary>
    private bool DrawAhead(FrameworkElement next, double slide)
    {
        if (_pageDue is { } late && late != next) { late.Visibility = Visibility.Collapsed; ResetPage(late); }   // changed one's mind meanwhile
        _pageDue = null;
        if (_mode != Mode.Expanded || Services.Motion.Reduced || _shownPage == null || _shownPage == next || !_shownPage.IsVisible || HasNativeWindow(next)) return false;
        foreach (var page in AllPages)
            if (page != next && page != _shownPage && page.Visibility != Visibility.Collapsed) { page.Visibility = Visibility.Collapsed; ResetPage(page); }
        ResetPage(next);
        next.Opacity = 0.01;   // nothing at all is not drawn
        next.IsHitTestVisible = false;
        next.Visibility = Visibility.Visible;
        KeepPage(next);
        _pageDueFull = false;
        (_pageDue, _pageDueSlide, _pageDueFrames, _pageDueSince, _pageDueLast) = (next, slide, 0, Environment.TickCount64, TimeSpan.Zero);
        CompositionTarget.Rendering -= DueFrame;
        CompositionTarget.Rendering += DueFrame;
        return true;
    }

    private void KeepPage(FrameworkElement page)
    {
        // (not snapped to whole pixels: at the end of its way, a hair's breadth from its place, that put it a pixel off till it was let go)
        if (page.CacheMode == null && !HasNativeWindow(page)) page.CacheMode = new BitmapCache { RenderAtScale = Dpi * UiScale };
    }

    private void DueFrame(object? sender, EventArgs e)
    {
        if (_pageDue == null) { CompositionTarget.Rendering -= DueFrame; return; }
        var at = ((RenderingEventArgs)e).RenderingTime;
        if (at == _pageDueLast) return;
        double gap = _pageDueLast == TimeSpan.Zero ? 1000 : (at - _pageDueLast).TotalMilliseconds;
        _pageDueLast = at;
        _pageDueFrames++;
        if ((_pageDueFrames < 2 || gap > 26 || !_pageDueFull) && Environment.TickCount64 - _pageDueSince < 130) return;
        CompositionTarget.Rendering -= DueFrame;
        SetOut();
    }

    /// <summary>The page is drawn: the one before it goes, it comes, and the island takes its size.</summary>
    private void SetOut()
    {
        if (_pageDue is not { } next) return;
        _pageDue = null;
        next.Opacity = 1;
        next.IsHitTestVisible = true;
        SwapPages(next, _pageDueSlide);
        if (_mode != Mode.Expanded) { next.CacheMode = null; return; }
        Reveal(next, 0.98, _pageDueSlide, 0, () => { if (_shownPage == next) next.CacheMode = null; });
        if (_platesWatched) { FindPlates(); FollowPlates(); }
        Kick(1.5);
        MorphTo(TargetSize(Mode.Expanded));
    }

    // ---------------------------------------------------------------- the open island comes and goes as one picture

    private bool _openWarm;          // drawn while the cursor is on the capsule, before it is asked for
    private long _openWarmTill;

    private static readonly Thickness OpenMargin = new(14, 10, 14, 14), OpenMarginFree = new(-400, 10, -400, -2000);

    /// <summary>
    /// On its way in and out the open view is laid out as wide as it will be (or was), drawn once, and only laid over the island after
    /// that: the island opens over it like a curtain, in every level of motion. (Laid out in a narrow island its header lay over
    /// itself for some frames.) Let go once it and the outline have arrived (<see cref="LetOpenViewGo"/>).
    /// </summary>
    private void KeepOpenView()
    {
        ExpandedView.Width = CurrentPage.Width;
        if (ExpandedView.CacheMode != null) return;
        ExpandedView.HorizontalAlignment = HorizontalAlignment.Center;
        ExpandedView.Margin = OpenMarginFree;   // never narrower than itself: nothing to cut, nothing to lay out again
        ExpandedView.CacheMode = new BitmapCache { RenderAtScale = Dpi * UiScale };
    }

    private bool OpenViewKept => ExpandedView.CacheMode != null;

    private void LetOpenViewGo()
    {
        ExpandedView.CacheMode = null;
        ExpandedView.Width = double.NaN;
        ExpandedView.HorizontalAlignment = HorizontalAlignment.Stretch;
        ExpandedView.Margin = OpenMargin;
    }

    // ---------------------------------------------------------------- a notice comes and goes laid out once

    private bool _toastKeptWide;
    private static readonly Thickness ToastRoom = new(12, 0, 18, 0);   // its margins in MainWindow.xaml

    /// <summary>
    /// A notice is laid out as wide as it is going to be (or was) and the island only opens over it: laid out anew at every width on the
    /// way, its words were cut off somewhere else in each frame.
    /// </summary>
    private void KeepToastWide(double island)
    {
        _toastKeptWide = true;
        ToastView.Width = Math.Max(1, island - ToastRoom.Left - ToastRoom.Right);
        ToastView.HorizontalAlignment = HorizontalAlignment.Center;
        ToastView.Margin = new Thickness(ToastRoom.Left - 400, 0, ToastRoom.Right - 400, 0);
    }

    private void LetToastGo()
    {
        if (!_toastKeptWide) return;
        _toastKeptWide = false;
        ToastView.Width = double.NaN;
        ToastView.HorizontalAlignment = HorizontalAlignment.Stretch;
        ToastView.Margin = ToastRoom;
    }

    /// <summary>
    /// The cursor is on the capsule: it may be about to open. The page is laid out and drawn now, a hundredth of it to be seen (and
    /// that cut by the capsule), so opening has only to show it. It is put away again if nothing comes of it.
    /// </summary>
    private void WarmOpenView()
    {
        if (Lite || _mode != Mode.Compact || _hidden || _dragging || _editMode || _content.ContainsKey(ExpandedView)) return;
        _openWarmTill = Environment.TickCount64 + 4000;
        if (_openWarm) return;
        if (ExpandedView.Visibility == Visibility.Visible || HasNativeWindow(CurrentPage)) return;
        _openWarm = true;
        KeepOpenView();
        ExpandedView.BeginAnimation(OpacityProperty, null);
        ExpandedView.Opacity = 0.01;
        ExpandedView.IsHitTestVisible = false;
        ExpandedView.Visibility = Visibility.Visible;
    }

    /// <summary>
    /// A few seconds after the start, with nobody at the island: what its first opening needs and has never been made, so that it
    /// goes like all the others.
    /// </summary>
    private void WarmOpening()
    {
        if (_mode != Mode.Compact || _rendering || Island.IsMouseOver) return;
        ShadowsAhead();
        WarmOpenView();
    }

    /// <summary>Now and then: nothing came of it.</summary>
    private void CoolOpenView()
    {
        if (!_openWarm || Island.IsMouseOver || Environment.TickCount64 < _openWarmTill) return;
        _openWarm = false;
        ExpandedView.IsHitTestVisible = true;
        if (_mode == Mode.Expanded || _content.ContainsKey(ExpandedView)) return;
        ExpandedView.Visibility = Visibility.Collapsed;
        ExpandedView.Opacity = 0;
        LetOpenViewGo();
    }
}
