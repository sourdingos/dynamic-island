using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: the user's small parts where they stand: up to five circles on each side of the folded capsule, and up to three
/// inside it on each side of the clock. The circles go with the capsule (its size, its place, how solid it is), step aside for
/// its second bubble and a Discord call, and are away while the island is open, on a side of the screen or in the taskbar.
/// </summary>
public partial class MainWindow
{
    private const int MostBeside = 5, MostInside = 3;
    private const double InsideSize = 22;

    private readonly List<Mini> _sideMinis = [], _pillMinis = [];
    private bool _sidesShown;

    /// <summary>All of them made anew from the settings: one was added, moved, removed, given another look.</summary>
    private void BuildMinis()
    {
        Sides.Children.Clear();
        PillPartsLeft.Children.Clear();
        PillPartsRight.Children.Clear();
        _sideMinis.Clear();
        _pillMinis.Clear();
        double size = Math.Clamp(_settings.SideSize, 24, 36);
        // the heart that comes by itself: next to the capsule, before the user's own
        _heart = MakeMini(new MiniPart { Id = LikePart }, size, alone: true);
        if (_heart != null)
        {
            _heart.View.Visibility = Visibility.Collapsed;
            _heart.View.Opacity = 0;
            Sides.Children.Add(_heart.View);
            _sideMinis.Add(_heart = Awake(_heart, _heart.Part));
        }
        foreach (var (parts, left) in new[] { (_settings.Parts.Left, true), (_settings.Parts.Right, false) })
            foreach (var p in parts.Take(MostBeside))
                if (MakeMini(p, size, alone: true) is { } m)
                {
                    SidesPanel.SetLeft(m.View, left);
                    m.View.Opacity = 0;
                    Sides.Children.Add(m.View);
                    _sideMinis.Add(Awake(m, p));
                }
        foreach (var (parts, row, left) in new[] { (_settings.Parts.InLeft, PillPartsLeft, true), (_settings.Parts.InRight, PillPartsRight, false) })
            foreach (var p in parts.Take(MostInside))
                if (MakeMini(Narrow(p), InsideSize, alone: false) is { } m)
                {
                    m.View.Margin = _upright ? new Thickness(0, left ? 5 : 0, 0, left ? 0 : 5) : new Thickness(left ? 7 : 0, 0, left ? 0 : 7, 0);
                    row.Children.Add(m.View);
                    _pillMinis.Add(Awake(m, p));
                }
        _sidesShown = false;
        SyncSides();
        FitPill();
    }

    /// <summary>In a column on a side of the screen there is no room for words: a part's narrow look instead.</summary>
    private MiniPart Narrow(MiniPart p)
    {
        if (!_upright || KindOf(p) is not { } k || (p.Look.Length > 0 ? p.Look : k.UsualLook(false)) is not ("value" or "graph" or "name" or "text")) return p;
        var narrow = p.Copy();
        narrow.Look = k.AllLooks.Contains("num") ? "num" : "icon";
        return narrow;
    }

    /// <summary>It answers clicks and the wheel, and shows at once what they changed (and once more when Windows has done it).</summary>
    private Mini Awake(Mini m, MiniPart part)
    {
        m = m with { Part = part };
        if (m.Kind.Press is { } press)
            m.View.Press = async () =>
            {
                press();
                UpdateMinis(now: true);
                await Task.Delay(350);
                UpdateMinis(now: true);
            };
        if (m.Kind.Wheel is { } wheel) m.View.Wheel = way => { wheel(way); UpdateMinis(now: true); };
        m.View.ContextMenu = new ContextMenu();
        m.View.ContextMenuOpening += (_, _) => FillMiniMenu(m.View.ContextMenu, m.Part, m.Kind, m.View.Look);
        return m;
    }

    /// <summary>Four times a second: states and the timer; what is measured, once a second.</summary>
    private void UpdateMinis(bool now = false)
    {
        SyncHeart();
        SyncSides();
        bool second = now || _tickCount % 4 == 0;
        if (_sidesShown) Refresh(_sideMinis);
        if (_mode == Mode.Compact && !_hidden) Refresh(_pillMinis);
        if (second && _miniEditor?.IsVisible == true) foreach (var m in _editorMinis) m.Update();
        if (_homeMinis.Count > 0 && HomePage.IsVisible) foreach (var m in _homeMinis.Values) if (second || m.Part.Kind.Group != MiniValues) { m.Part.Update(); TellMini(m); }

        void Refresh(List<Mini> all)
        {
            foreach (var m in all) if (second || m.Kind.Group != MiniValues) m.Update();
        }
    }

    /// <summary>One of these is seen now: what it shows has to be read (as <see cref="PillWants"/> for the capsule's own line).</summary>
    private bool MiniWants(params string[] ids)
    {
        if (_miniEditor?.IsVisible == true && Any(_editorMinis)) return true;
        if (_homeMinis.Count > 0 && HomePage.IsVisible && _homeMinis.Values.Any(m => Array.IndexOf(ids, m.Part.Kind.Id) >= 0)) return true;
        return !_hidden && !_fullscreenHidden && (_sidesShown && Any(_sideMinis) || _mode == Mode.Compact && Any(_pillMinis));
        bool Any(List<Mini> all) => all.Exists(m => m.View.Visibility == Visibility.Visible && Array.IndexOf(ids, m.Kind.Id) >= 0);
    }

    private bool MiniShown(string id) => _sideMinis.Concat(_pillMinis).Any(m => m.Kind.Id == id && m.View.Visibility == Visibility.Visible);

    /// <summary>Every second: the switches' states are asked of Windows only while one of them is seen.</summary>
    private void FeedMinis()
    {
        if (_slowCount % 4 == 1 && !SystemPage.IsVisible && MiniWants("wifi", "bt", "vpn", "air", "clean", "output")) _ = RefreshControlsAsync();
    }

    // ---------------------------------------------------------------- the circles beside it

    private bool SidesWanted => _sideMinis.Exists(m => m.View.Visibility == Visibility.Visible) && _mode is Mode.Compact or Mode.Toast && !Vertical && !_inBar && !_hidden && !_fullscreenHidden && !_gameMode && !_editMode && !_atelier && IsLoaded;

    /// <summary>They come out of the folded capsule's ends once it has got to its size, one after another, and go at once as it opens.</summary>
    private void SyncSides()
    {
        bool want = SidesWanted;
        if (want && !_sidesShown && !AtItsSize) return;   // asked again with the island's next frame
        if (want) PlaceSides();
        if (want == _sidesShown) return;
        _sidesShown = SidesHost.IsHitTestVisible = want;
        bool calm = Services.Motion.Reduced || Lite;
        Sides.Visibility = want || !calm ? Visibility.Visible : Visibility.Hidden;
        if (want) UpdateMinis(now: true);
        foreach (bool left in new[] { true, false })
        {
            var side = Sides.Children.Cast<MiniView>().Where(c => SidesPanel.GetLeft(c) == left).ToList();
            if (left) side.Reverse();   // from the capsule outwards
            for (int i = 0; i < side.Count; i++)
                if (want) ComeOut(side[i], left, TimeSpan.FromMilliseconds(35 * i));
                else if (calm) { side[i].BeginAnimation(OpacityProperty, null); side[i].Opacity = 0; }
                else side[i].BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(90)));
        }
        if (!want && !calm) _ = Gone();

        async Task Gone()
        {
            await Task.Delay(120);
            if (!_sidesShown) Sides.Visibility = Visibility.Hidden;
        }
    }

    /// <summary>One circle comes out of the capsule's end to its place.</summary>
    private void ComeOut(MiniView c, bool left, TimeSpan wait)
    {
        if (Services.Motion.Reduced || Lite) { c.BeginAnimation(OpacityProperty, null); c.Opacity = 1; return; }
        c.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { BeginTime = wait });
        c.Slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(left ? 18 : -18, 0, TimeSpan.FromMilliseconds(340))
            { BeginTime = wait, EasingFunction = new BackEase { Amplitude = 0.45, EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>Over the capsule as it is now, with the room there is beside it: to the window's edge, or the screen's.</summary>
    private void PlaceSides()
    {
        double w = Island.ActualWidth, h = Math.Min(Island.ActualHeight, 58), k = UiScale;
        SidesHost.Width = w;
        SidesHost.Height = h;
        double beside = (Root.ActualWidth - 4) / 2 / k - w / 2, centre = Left + Width / 2;
        double left = Math.Min(beside, (centre - _edgeScreen.Left - 4) / k - w / 2), right = Math.Min(beside, (_edgeScreen.Right - 4 - centre) / k - w / 2);
        if (_callShown && _callPill != null) right -= _callPill.DesiredSize.Width / k + 8;   // a call comes first: it stands past them
        Sides.Room(left, right, Math.Max(0, _split.Value) * (MotionSpec.SplitGap + h), Garland.Kind.Length > 0 ? 15 : 8);   // clear of what hangs on the capsule's ends
    }

    /// <summary>What the circles take to the right of the capsule (a Discord call and the Caps Lock notice stand past them).</summary>
    private double SidesTaken => _sidesShown ? Sides.RightTaken * UiScale : 0;

    // ---------------------------------------------------------------- changing them

    /// <summary>The four places in the order they are read, left to right.</summary>
    private (string Id, List<MiniPart> Parts, int Most)[] MiniPlaces =>
        [("left", _settings.Parts.Left, MostBeside), ("inleft", _settings.Parts.InLeft, MostInside), ("inright", _settings.Parts.InRight, MostInside), ("right", _settings.Parts.Right, MostBeside)];

    private void MinisChanged()
    {
        _settings.Save();
        BuildMinis();
        RenderMiniEditor();
    }

    /// <summary>The same for a colour that is still being chosen: the parts and the capsule over the editor, not what the colour is chosen with.</summary>
    private void MinisRepainted()
    {
        _settings.SaveSoon();
        BuildMinis();
        if (_miniEditor is not { Children.Count: > 0 }) return;
        _editorMinis.Clear();
        _miniEditor.Children.RemoveAt(0);
        _miniEditor.Children.Insert(0, MiniStrip());
    }

    /// <summary>One step to the left or right; past the end of its place, into the next one that has room.</summary>
    private void MoveMini(MiniPart p, int way)
    {
        var places = MiniPlaces;
        int at = Array.FindIndex(places, x => x.Parts.Contains(p));
        if (at < 0) return;
        var here = places[at].Parts;
        int i = here.IndexOf(p), to = i + way;
        if (to >= 0 && to < here.Count) { (here[i], here[to]) = (here[to], here[i]); MinisChanged(); return; }
        for (int n = at + way; n >= 0 && n < places.Length; n += way)
        {
            if (places[n].Parts.Count >= places[n].Most) continue;
            here.RemoveAt(i);
            places[n].Parts.Insert(way > 0 ? 0 : places[n].Parts.Count, p);
            if (places[n].Id.StartsWith("in") != places[at].Id.StartsWith("in")) p.Look = "";   // the usual look is another one there
            MinisChanged();
            return;
        }
    }

    private void RemoveMini(MiniPart p)
    {
        foreach (var place in MiniPlaces) place.Parts.Remove(p);
        MinisChanged();
    }

    private static readonly string[] MiniColors = ["#FF453A", "#FF9F0A", "#FFD60A", "#30D158", "#63E6E2", "#64D2FF", "#0A84FF", "#5E5CE6", "#BF5AF2", "#FF5C8A", "#FFFFFF"];

    /// <summary>The circle's colours by name, for its menu: any other is chosen in Settings.</summary>
    private static List<(string Id, string Name)> BackChoices(MiniKind kind)
    {
        var all = new List<(string, string)> { ("", L.T("Как капсула")) };
        if (kind.Now().Picture != null) all.Add(("icon", L.T("По значку")));
        all.AddRange([("#0A84FF", L.T("Синий")), ("#30D158", L.T("Зелёный")), ("#BF5AF2", L.T("Фиолетовый")), ("#FF9F0A", L.T("Оранжевый")), ("#FF453A", L.T("Красный")), ("#FFFFFF", L.T("Белый")), ("#000000", L.T("Чёрный"))]);
        return all;
    }

    private void FillMiniMenu(ContextMenu menu, MiniPart p, MiniKind kind, string look)
    {
        menu.Items.Clear();
        MenuItem Item(string text, string glyph, Action? click)
        {
            var item = new MenuItem { Header = text, Icon = new TextBlock { FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 14, Text = glyph } };
            if (click != null) item.Click += (_, _) => click();
            return item;
        }
        var name = Item(Shorten(kind.Name, 30), kind.Glyph, null);
        name.IsEnabled = false;
        menu.Items.Add(name);
        menu.Items.Add(new Separator());
        if (!_settings.Parts.All.Contains(p))
        {
            // the heart that came by itself
            menu.Items.Add(Item(L.T("Больше не показывать"), "\uE74D", () => { _settings.MusicHeart = "none"; _settings.Save(); }));
            menu.Items.Add(Item(L.T("Капсула и кружочки…"), "\uE713", OpenMiniEditor));
            return;
        }
        if (kind.AllLooks.Length > 1)
        {
            var looks = Item(L.T("Вид"), "\uE771", null);
            foreach (var l in kind.AllLooks)
            {
                var one = new MenuItem { Header = LookName(l), IsCheckable = true, IsChecked = l == look };
                one.Click += (_, _) => { p.Look = l; MinisChanged(); };
                looks.Items.Add(one);
            }
            menu.Items.Add(looks);
        }
        if (_settings.Parts.Left.Contains(p) || _settings.Parts.Right.Contains(p))
        {
            var back = Item(L.T("Цвет кружочка"), "\uE790", null);
            foreach (var (id, text) in BackChoices(kind))
            {
                var one = new MenuItem { Header = text, IsCheckable = true, IsChecked = string.Equals(p.Back, id, StringComparison.OrdinalIgnoreCase) };
                one.Click += (_, _) => { p.Back = id; MinisChanged(); };
                back.Items.Add(one);
            }
            var own = new MenuItem { Header = L.T("Другой…") };
            own.Click += (_, _) => { _miniChosen = p; RenderMiniEditor(); OpenMiniEditor(); };
            back.Items.Add(own);
            menu.Items.Add(back);
        }
        var places = MiniPlaces;
        bool first = places[0].Parts.FirstOrDefault() == p, last = places[^1].Parts.LastOrDefault() == p;
        if (!first) menu.Items.Add(Item(L.T("Левее"), "\uE76B", () => MoveMini(p, -1)));
        if (!last) menu.Items.Add(Item(L.T("Правее"), "\uE76C", () => MoveMini(p, 1)));
        menu.Items.Add(Item(L.T("Убрать"), "\uE74D", () => RemoveMini(p)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(L.T("Капсула и кружочки…"), "\uE713", OpenMiniEditor));
    }
}
