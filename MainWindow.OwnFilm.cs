#if DEBUG   // the film about this build: not in the release build
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// "--run own &lt;folder&gt; film-&lt;scene&gt;": a scene of the film about this build, 1920×1080, 30 frames a second. It is the program
/// itself on made-up data, drawn frame by frame (<see cref="FilmClock"/>) on a stage: a camera that comes nearer, the island's window
/// and its cards where they stand on the screen, and the pointer, which is the real one: what is under it lights up and is clicked.
/// The words and the music are added afterwards (.github/film).
/// </summary>
public partial class MainWindow
{
    /// <summary>A number on its way to another one, slow at both ends.</summary>
    private sealed class Glide(double now)
    {
        private double _from = now, _to = now, _t, _for;
        public double Now { get; private set; } = now;
        public double Left => Math.Max(0, _for - _t);
        public void To(double to, double seconds)
        {
            (_from, _to, _t, _for) = (Now, to, 0, seconds);
            if (seconds <= 0) Now = to;
        }
        public void Step(double dt)
        {
            if (_t >= _for) return;
            _t += dt;
            double u = Math.Min(1, _t / _for);
            Now = _from + (_to - _from) * (u * u * u * (u * (u * 6 - 15) + 10));
        }
    }

    // the camera: the middle of what it sees and its upper edge (the island's middle and the screen's top are 0), and how near it is
    private readonly Glide _camX = new(0), _camTop = new(-14), _camZoom = new(3.6);
    // the pointer, on the same stage
    private readonly Glide _handX = new(0), _handY = new(400), _handSeen = new(0);
    private double _handBend, _clickedAt = -10;
    private Point _handFrom, _handTo;
    private FilmReel? _reel;
    private string _filmFolder = "";
    /// <summary>A program under the island (<see cref="Program"/>), if there is one in this scene.</summary>
    private Window? _under;

    private async Task OwnFilmAsync(string folder, string scene)
    {
        _filmFolder = folder;
        _overFailed = true;   // what Windows' composition moves is not in WPF's own picture: all of it is drawn by WPF here
        _settings.LiteGraphics = false;
        Services.Motion.TestSystemReduced = Services.Motion.TestNoTransparency = false;   // a server's Windows asks for no motion
        _settings.Sounds = false;
        _settings.Karaoke = false;   // a line of the song would make the capsule longer
        _fakeCursor = null;
        Island.IsHitTestVisible = true;
        NoClickOutside = true;
        _pinnedOpen = false;
        // the camera comes near: letters are drawn as they are designed, not fitted to the points of a small size
        TextOptions.SetTextFormattingMode(Root, TextFormattingMode.Ideal);
        TextOptions.SetTextHintingMode(Root, TextHintingMode.Animated);
        PlayMade("", "", "");
        SetMode(Mode.Compact);
        PlaceHand(new Point(0, 420));
        await Task.Delay(1500);
        Application.Current.Resources["MenuBg"] = new SolidColorBrush(Color.FromArgb(0xF6, 0x1E, 0x1E, 0x24));   // what Windows blurs behind a menu isn't in this picture
        FilmClock.Take(Dispatcher, new DateTime(2026, 12, 24, 18, 24, 0));
        FilmData();
        await Wait(1.5);
        using (_reel = new FilmReel(Path.Combine(folder, "film-" + scene)))
        {
            switch (scene)
            {
                case "home": await FilmHome(); break;
                case "tabs": await FilmTabs(); break;
                case "sides": await FilmSides(); break;
                case "like": await FilmLike(); break;
                case "files": await FilmFiles(); break;
                case "timer": await FilmTimer(); break;
                case "reminder": await FilmReminder(); break;
                case "looks": await FilmLooks(); break;
                case "ghost": await FilmGhost(); break;
                case "end": await FilmEnd(); break;
                default: if (!await FilmNews(scene)) Log.Write("film: no such scene: FAIL"); break;
            }
            Log.Write($"film: {scene}: {_reel.Frames} frames, {_reel.Frames / (double)FilmReel.Fps:0.00} s");
        }
        System.Diagnostics.Process.GetCurrentProcess().Kill();   // closing by itself it would wait for a time that stands
    }

    // ---------------------------------------------------------------- a scene's own words

    /// <summary>A scene is filmed a little past its end: the next one fades in over that.</summary>
    private const double Over = 8.0 / FilmReel.Fps;

    /// <summary>Time goes on, nothing is filmed.</summary>
    private async Task Wait(double seconds)
    {
        for (int i = (int)Math.Round(seconds * 60); i > 0; i--) await StageStep();
    }

    /// <summary>The scene is filmed up to this second of it.</summary>
    private async Task Until(double second)
    {
        while (_reel!.Frames < (int)Math.Round(second * FilmReel.Fps))
        {
            await StageStep(); await StageStep();
            DrawStage();
            _reel.Done();
        }
    }

    /// <summary>So many seconds more.</summary>
    private Task Roll(double seconds) => Until(_reel!.Frames / (double)FilmReel.Fps + seconds);

    private async Task StageStep()
    {
        const double dt = 1 / 60.0;
        foreach (var g in new[] { _camX, _camTop, _camZoom, _handX, _handY, _handSeen }) g.Step(dt);
        StepProps(dt);
        PlaceHand(HandAt);
        await FilmClock.Step(dt);
    }

    private void Camera(double zoom, double top = -14, double x = 0, double seconds = 1)
    {
        _camZoom.To(zoom, seconds); _camTop.To(top, seconds); _camX.To(x, seconds);
    }

    /// <summary>The pointer goes there, in a slight curve.</summary>
    private void Hand(Point to, double seconds = 0.7)
    {
        _handFrom = HandAt; _handTo = to;
        _handBend = Math.Min(26, (to - _handFrom).Length * 0.08);
        _handX.To(to.X, seconds); _handY.To(to.Y, seconds);
        if (_handSeen.Now < 0.5) _handSeen.To(1, 0.25);
    }

    /// <summary>It comes from there.</summary>
    private void PlaceNow(Point at)
    {
        _handX.To(at.X, 0); _handY.To(at.Y, 0);
        _handFrom = _handTo = at;
    }

    private void HandAway(double seconds = 0.35) => _handSeen.To(0, seconds);

    private Point HandAt
    {
        get
        {
            var p = new Point(_handX.Now, _handY.Now);
            var way = _handTo - _handFrom;
            if (way.Length < 1) return p;
            double u = Math.Clamp((p - _handFrom).Length / way.Length, 0, 1);
            way.Normalize();
            return p + new Vector(-way.Y, way.X) * (Math.Sin(u * Math.PI) * _handBend);
        }
    }

    /// <summary>The real pointer goes along.</summary>
    private void PlaceHand(Point at)
    {
        var on = Root.PointToScreen(new Point(at.X + Root.ActualWidth / 2, at.Y - Top));
        Native.SetCursorPos((int)Math.Round(on.X), (int)Math.Round(on.Y));
    }

    private async Task Tap(double after = 0.12)
    {
        _clickedAt = FilmClock.Now;
        Heard("click");
        Native.MouseClick();
        await Roll(after);
    }

    /// <summary>Where a part of the island is on the stage (by default its middle).</summary>
    private Point StagePoint(FrameworkElement e, double x = 0.5, double y = 0.5)
    {
        var p = e.TransformToAncestor(Root).Transform(new Point(e.ActualWidth * x, e.ActualHeight * y));
        return new Point(p.X - Root.ActualWidth / 2, p.Y + Top);
    }

    // ---------------------------------------------------------------- the picture

    private static readonly Geometry Arrow = Geometry.Parse("M0,0 L0,16.6 L3.9,12.9 L6.4,18.6 L9,17.5 L6.5,11.9 L11.8,11.9 Z");

    private void DrawStage()
    {
        double z = _camZoom.Now * FilmReel.K, dx = FilmReel.W / 2.0 - _camX.Now * z, dy = -_camTop.Now * z;
        Matrix On(double x, double y) => new(z, 0, 0, z, dx + x * z, dy + y * z);
        double middle = Left + ActualWidth / 2;
        if (_under?.Content is Visual program) _reel!.Draw(program, On(_under.Left - middle, _under.Top));
        _reel!.Draw(Root, On(-Root.ActualWidth / 2, Top));
        foreach (var card in Application.Current.Windows.OfType<SideToast>())
        {
            if (!card.IsVisible || card.Opacity <= 0) continue;
            TextOptions.SetTextHintingMode(card, TextHintingMode.Animated);
            _reel.Draw(card, On(card.Left - middle, card.Top));
        }
        foreach (var (menu, at) in FilmMenus()) _reel.Draw(menu, On(at.X - Root.ActualWidth / 2, at.Y + Top));
        DrawProps();
        if (_handSeen.Now <= 0.01) return;
        var hand = HandAt;
        double size = 2.3 * FilmReel.K, since = FilmClock.Now - _clickedAt;
        var tip = new Point(hand.X * z + dx, hand.Y * z + dy);
        var pointer = new DrawingVisual();
        using var dc = pointer.RenderOpen();
        dc.PushOpacity(_handSeen.Now);
        if (since is >= 0 and < 0.45)
        {
            double u = since / 0.45, r = (10 + 46 * (1 - Math.Pow(1 - u, 3))) * FilmReel.K;
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(70 * (1 - u)), 255, 255, 255)), new Pen(new SolidColorBrush(Color.FromArgb((byte)(230 * (1 - u)), 255, 255, 255)), 3 * FilmReel.K), tip, r, r);
        }
        if (since is >= 0 and < 0.24) size *= 1 - 0.12 * Math.Sin(since / 0.24 * Math.PI);
        dc.PushTransform(new MatrixTransform(size, 0, 0, size, tip.X, tip.Y));
        dc.PushTransform(new TranslateTransform(0.7, 1.1));
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(50, 0, 0, 0)), 3.2) { LineJoin = PenLineJoin.Round }, Arrow);
        dc.Pop();
        dc.DrawGeometry(Brushes.White, new Pen(new SolidColorBrush(Color.FromRgb(0x16, 0x16, 0x1C)), 1.1) { LineJoin = PenLineJoin.Round }, Arrow);
        dc.Pop();
        dc.Pop();
        dc.Close();
        _reel.Draw(pointer, Matrix.Identity);
    }

    // ---------------------------------------------------------------- the scenes

    /// <summary>The camera on the folded capsule in the middle, and on the open island on the right: the words stand on the left then.</summary>
    private void CameraOnCapsule(double seconds = 0.9) => Camera(3.6, -14, 0, seconds);
    private void CameraOnIsland(double seconds = 0.9) => Camera(1.65, -34, -182, seconds);

    /// <summary>What the pages show: nothing of this computer's.</summary>
    private void FilmData()
    {
        var now = DateTime.Now;
        _weatherFrozen = false;
        ApplyWeather(DemoWeather(now, now) with { Place = "Сочи" });
        _weatherFrozen = true;   // the real one must not take its place
        CityBox.Text = "Сочи";
        WeatherStatus.Text = L.T("Обновлено в ") + "14:00";
        _settings.WidgetTodos = [.. DemoTodos];
        _settings.Reminders =
        [
            new Reminder { Title = "Созвон с командой", When = now.Date.AddHours(now.Hour + 2.5) },
            new Reminder { Title = "Забрать посылку", When = now.Date.AddDays(1).AddHours(18) },
            new Reminder { Title = "Тренировка", When = now.Date.AddDays(2).AddHours(9) },
        ];
        NotesStore.Notes.Clear();
        NotesStore.Notes.AddRange(
        [
            new Note { Text = "Идея: тёмная тема для сайта и плавные переходы", Created = now.AddMinutes(-12) },
            new Note { Text = "Купить: молоко, кофе, батарейки", Created = now.AddHours(-3) },
            new Note { Text = "Перезвонить в сервис насчёт ноутбука", Created = now.AddDays(-1) },
        ]);
        _clips.Clear();
        _clips.AddRange(
        [
            new ClipItem("Встречаемся в 19:00 у входа в парк", null, null, now.AddMinutes(-1)),
            new ClipItem("ул. Садовая, 14, подъезд 2", null, null, now.AddMinutes(-9)),
            new ClipItem("dotnet publish -c Release -r win-x64", null, null, now.AddMinutes(-25)),
        ]);
        var kept = Path.Combine(Path.GetTempPath(), "atoll-film-usage.json");
        File.Delete(kept);
        _usage = new DayUsage(kept);
        foreach (var (key, name, minutes) in new (string, string, int[])[]
        {
            ("chrome", "Браузер", [0, 34, 41, 12, 20]), ("telegram", "Мессенджер", [6, 9, 4, 12, 7]), ("code", "Редактор кода", [0, 0, 11, 38, 30]), ("figma", "Макеты", [0, 0, 0, 8, 22]),
        })
            for (int h = 0; h < minutes.Length; h++) if (minutes[h] > 0) _usage.Add(now.Date.AddHours(9 + h), key, minutes[h] * 60, name, @"C:\demo\" + key + ".exe");
        for (int i = 0; i < 14; i++) _usage.AddTrack(now.Date);
        _settings.HomeApps = false;   // nothing in it yet
        _settings.HiddenTabs = ["TabChat", "TabWidgets"];
        ApplyTabLayout();
        BuildHome();
    }

    /// <summary>Home as it was left in the first scene.</summary>
    private void FullHome()
    {
        _settings.HomeWidgets["timer"] = "M"; _settings.HomeWidgets["notes"] = "M";
        BuildHome();
    }

    /// <summary>A made-up song with made-up words, its sound in the film's own measure.</summary>
    private void PlaySong()
    {
        _demoMedia = new MediaSnapshot("Ночной город", "Своя запись", "Яндекс Музыка", "ru.yandex.desktop.music", DemoArt(), true, TimeSpan.FromSeconds(70), DateTimeOffset.Now, TimeSpan.FromSeconds(214));
        UpdateMediaUi();
        _currentLyrics = new Lyrics([.. new[] { "Здесь идут слова песни", "строчка за строчкой", "в такт музыке", "и подсвечиваются сами", "пока она играет" }.Select((w, i) => new LyricLine(TimeSpan.FromSeconds(66 + i * 2.4), w))], true);
        ShowLyrics(true, "");
        _vizDemo ??= () =>
        {
            double t = FilmClock.Now, beat = t / 0.6 % 1, hit = Math.Exp(-beat * 5);
            return [.. Enumerable.Range(0, AudioVisualizer.BandCount).Select(i => (float)Math.Clamp((0.30 + 0.62 * hit * (i % 3 == 0 ? 1 : 0.6)) * (0.62 + 0.38 * Math.Sin(t * (2.1 + i * 0.37) + i * 1.7)), 0.04, 1))];
        };
    }

    /// <summary>The capsule comes out of a point; a click opens Home, and widgets are added on the spot.</summary>
    private async Task FilmHome()
    {
        _homeGroup = GDo;
        Island.BeginAnimation(OpacityProperty, null);
        Island.Opacity = 0;
        Camera(4.1, -16, seconds: 0);
        await Until(0.4);
        Emerge();
        Camera(3.6, -14, seconds: 2.4);
        await Until(1.5);
        PlaceNow(new Point(262, 112));
        Hand(new Point(66, 62), 0.9);
        await Until(2.8);
        Hand(new Point(24, 28), 0.5);
        await Until(3.3);
        CameraOnIsland(0.8);
        await Until(3.6);
        TabHome.IsChecked = true;
        await Tap();
        await Until(4.2);
        PlaySong();
        await Until(4.7);
        Hand(StagePoint(HomeEditButton), 0.6);
        await Until(5.4);
        await Tap(0.3);
        Button InBar(Func<Button, bool> which) => FindAll<Button>(HomeEditBar).First(which);
        Hand(StagePoint(InBar(b => b.Content as string == L.T("+ Добавить"))), 0.4);
        await Until(6.2);
        Camera(1.5, -34, -200, 0.8);   // the list needs room
        await Tap(0.3);
        Hand(StagePoint(InBar(b => b.Uid == "w:timer")), 0.45);
        await Until(7.1);
        await Tap(0.3);
        Hand(StagePoint(FindAll<RadioButton>(HomeEditBar).First(r => (string)r.Content == L.T("Средний"))), 0.45);
        await Until(8);
        await Tap(0.3);
        Hand(StagePoint(InBar(b => b.Uid == "w:notes")), 0.45);
        await Until(8.9);
        await Tap(0.3);
        Hand(StagePoint(InBar(b => b.Content as string == L.T("Готово"))), 0.45);
        await Until(9.8);
        CameraOnIsland(0.7);
        await Tap(0.1);
        _pinnedOpen = true;
        Hand(new Point(150, 200), 0.6);
        await Until(10.4);
        HandAway();
        await Until(10.8 + Over);
    }

    /// <summary>Tab turns the pages, on the beat.</summary>
    private async Task FilmTabs()
    {
        FullHome();
        PlaySong();
        TabHome.IsChecked = true;
        _pinnedOpen = true; Expand();
        CameraOnIsland(0);
        PlaceNow(new Point(330, 330));
        await Wait(1.5);
        for (double t = 0.6; t < 5.2; t += 0.6)
        {
            await Until(t);
            TurnPage(1);
            VolumeSlider.Value = 0.6;   // there are no speakers here
            if (t > 4.5) Camera(1.32, -34, -228, 0.6);   // the last one is tall
        }
        await Until(6.3);
        _demoMedia = null; UpdateMediaUi();
        _pinnedOpen = false; SetMode(Mode.Compact);
        CameraOnCapsule(0.8);
        await Until(7.2 + Over);
    }

    /// <summary>Circles come on both sides; the microphone and the volume answer to the pointer.</summary>
    private async Task FilmSides()
    {
        bool off = false; double loud = 0.3;
        void Made(string id, Func<MiniView.Face> now, Action press, Action<int>? wheel)
        {
            int i = MiniKinds.FindIndex(k => k.Id == id);
            MiniKinds[i] = MiniKinds[i] with { Now = now, Press = press, Wheel = wheel };
        }
        Made("mic", () => new(off ? "\uEC54" : "\uE720", On: off), () => off = !off, null);
        Made("cpu", () => new("\uE9D9", "23%", "23", Level: 0.23), () => { }, null);
        Made("battery", () => new("\uE83F", "87%", "87", Level: 0.87), () => { }, null);
        Made("volume", () => new(loud < 0.34 ? "\uE993" : loud < 0.67 ? "\uE994" : "\uE995", $"{loud * 100:0}%", $"{loud * 100:0}", Level: loud), () => { }, way => loud = Math.Clamp(loud + way * 0.04, 0, 1));
        static MiniPart Part(string id, string look = "") => new() { Id = id, Look = look };
        CameraOnCapsule(0);
        PlaceNow(new Point(60, 200));
        await Wait(0.5);
        await Until(0.4);
        Camera(3.05, -18, seconds: 1.6);
        _settings.Parts = new MiniParts
        {
            Left = [Part("tab:TabNotes"), Part("region"), Part("timer"), Part("volume"), Part("mic")],
            Right = [Part("cpu"), Part("battery"), Part("date"), Part("dial"), Part("dnd")],
        };
        BuildMinis();
        MiniView Circle(string id) => _sideMinis.First(m => m.Kind.Id == id).View;
        await Until(1.9);
        Hand(StagePoint(Circle("mic")), 0.7);
        await Until(2.8);
        await Tap();
        await Until(3.7);
        Hand(StagePoint(Circle("volume")), 0.4);
        await Until(4.25);
        for (int i = 0; i < 14; i++) { TurnWheel(1); await Roll(1 / 15.0); }
        await Until(6 + Over);
    }

    /// <summary>A song: its cover on the capsule, and the heart to the right of it.</summary>
    private async Task FilmLike()
    {
        _settings.MusicHeart = "yandex"; _settings.LikedTracks.Clear();
        TestYandex = _ => Task.FromResult(PlayerLike.Answer.On);
        CameraOnCapsule(0);
        PlaceNow(new Point(190, 190));
        await Wait(0.5);
        await Until(0.6);
        PlaySong();
        await Until(1.8);
        Hand(StagePoint(_heart!.View), 0.7);
        await Until(2.7);
        await Tap();
        await Until(3.6);
        Hand(new Point(200, 120), 0.7);
        await Until(4.8 + Over);
    }

    /// <summary>A finished download under the capsule, with the line of its time; a click opens its folder.</summary>
    private async Task FilmFiles()
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "atoll-film")).FullName;
        var file = Path.Combine(folder, "Билеты на поезд.pdf");
        File.WriteAllBytes(file, new byte[1840 * 1024]);
        SafeShell.TestShown = _ => { };
        _settings.DownloadCard = "under"; _settings.DownloadCardSeconds = 5;
        CameraOnCapsule(0);
        PlaceNow(new Point(235, 150));
        await Wait(0.5);
        await Until(0.5);
        Downloaded(file);
        await Until(1.8);
        Hand(new Point(20, 76), 0.8);
        await Until(3);
        await Tap();
        await Until(4.2);
        HandAway();
        await Until(4.8 + Over);
        SafeShell.TestShown = null;
        File.Delete(file);
    }

    /// <summary>The timer to the second, picked with the wheel; its time runs out before our eyes, and it rings.</summary>
    private async Task FilmTimer()
    {
        CameraOnCapsule(0);
        PlaceNow(new Point(30, 30));
        _handSeen.To(1, 0);
        TabTimer.IsChecked = true;
        TimerPicked = TimeSpan.FromMinutes(2);
        await Wait(0.5);
        CameraOnIsland(0.8);
        await Until(0.25);
        await Tap();
        _pinnedOpen = true;
        await Until(0.9);
        var drums = FindAll<NumberWheel>(TimerCustomRow).ToList();
        Hand(StagePoint(drums[1]), 0.45);
        await Until(1.4);
        TurnWheel(-1);
        await Until(1.75);
        Hand(StagePoint(drums[2]), 0.3);
        await Until(2.1);
        for (int i = 0; i < 6; i++) { TurnWheel(1); await Roll(0.1); }
        await Until(2.85);
        Hand(StagePoint(TimerStartButton), 0.4);
        await Until(3.3);
        await Tap(0.3);
        _pinnedOpen = false; SetMode(Mode.Compact);
        CameraOnCapsule(0.8);
        Hand(new Point(215, 150), 0.8);
        await Until(4.6);
        // three seconds of it in every frame, the last one as it is
        while (_timer.Remaining.TotalSeconds > 4.2) { await FilmClock.Step(3 - 1.0 / FilmReel.Fps); await Until((_reel!.Frames + 1) / (double)FilmReel.Fps); }
        await FilmClock.Step(_timer.Remaining.TotalSeconds - 1);
        double rings = _reel!.Frames / (double)FilmReel.Fps + 1;
        Log.Write($"film: timer: it rings at {rings:0.00} s");
        KeepSound("timer");
        await Until(rings + 0.7);
        Hand(new Point(60, 74), 0.7);
        await Until(9.6 + Over);
    }

    /// <summary>A reminder: its words, a day, a time.</summary>
    private async Task FilmReminder()
    {
        _settings.Reminders.RemoveAt(1);
        TabCalendar.IsChecked = true;
        _pinnedOpen = true; Expand();
        Camera(1.52, -34, -198, 0);
        PlaceNow(new Point(40, 300));
        _handSeen.To(1, 0);
        await Wait(1.2);
        const string title = "Забрать заказ";
        Hand(StagePoint(_remindTitle, 0.4), 0.5);
        await Until(0.6);
        await Tap(0.15);
        for (int i = 1; i <= title.Length; i++) { _remindTitle.Text = title[..i]; _remindTitle.CaretIndex = i; await Roll(0.07); }
        Hand(StagePoint(FindAll<TextBlock>(_remindWhen!.Pick).First(t => t.Text == "30")), 0.45);
        await Until(2.4);
        await Tap(0.2);
        Hand(StagePoint(FindAll<Button>(_remindWhen.Pick).First(b => b.Content as string == "18:00")), 0.4);
        await Until(3.2);
        await Tap(0.2);
        Hand(StagePoint(_remindSave!), 0.4);
        await Until(4);
        await Tap(0.4);
        Hand(new Point(60, 470), 0.6);
        await Until(6 + Over);
    }

    /// <summary>What moves inside the open island, then what hangs round the folded one.</summary>
    private async Task FilmLooks()
    {
        FullHome();
        PlaySong();
        _settings.BackdropColor = "own";
        TabHome.IsChecked = true;
        _pinnedOpen = true; Expand();
        CameraOnIsland(0);
        PlaceNow(new Point(0, 700));
        void Behind(string scene) { _settings.Backdrop = scene; ApplyScene(); }
        Behind("aurora");
        await Wait(2);
        double t = 0;
        foreach (var scene in new[] { "aurora", "synth", "deep", "space" })
        {
            await Until(t);
            Behind(scene);
            t += 1.2;
        }
        await Until(4.6);
        _demoMedia = null; UpdateMediaUi();
        _settings.Backdrop = ""; ApplyScene();
        _pinnedOpen = false; SetMode(Mode.Compact);
        CameraOnCapsule(0.8);
        _settings.Decor = "neon"; ApplyGarland();   // it comes when the capsule is there
        t = 6.6;
        foreach (var decor in new[] { "sakura", "lanterns", "leaves" })
        {
            await Until(t);
            _settings.Decor = decor; ApplyGarland();
            t += 1.4;
        }
        await Until(10.8 + Over);
    }

    /// <summary>In the way of a program's tabs: under the pointer it nearly disappears, and the click goes to the tab. A double one opens it.</summary>
    private async Task FilmGhost()
    {
        FullHome();
        _settings.Ghost = true; _settings.GhostOpen = "double"; _settings.GhostOpacity = 12;
        double middle = Left + ActualWidth / 2;
        _under = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, AllowsTransparency = true, Background = Brushes.Transparent,
            Left = middle - Program.Wide / 2, Top = 2, Width = Program.Wide, Height = Program.High, Content = new Program(),
        };
        _under.Show();
        Native.KeepTopmost(_hwnd);
        Camera(2.7, -26, seconds: 0);
        PlaceNow(new Point(170, 150));
        TabHome.IsChecked = true;
        await Wait(1);
        await Until(0.3);
        Hand(new Point(8, 25), 0.9);
        await Until(1.8);
        await Tap(0.1);
        await Until(2.6);
        Hand(new Point(-120, 130), 0.6);
        await Until(3.4);
        Hand(new Point(-20, 26), 0.5);
        await Until(3.95);
        CameraOnIsland(0.8);
        await Until(4.2);
        await Tap(0.1);
        await Tap(0.1);
        await Until(4.6);
        PlaySong();
        await Until(7.2 + Over);
        _under.Close();
        _under = null;
    }

    private async Task FilmEnd()
    {
        CameraOnCapsule(0);
        PlaceNow(new Point(-160, 230));
        Hand(new Point(150, 200), 2);
        await Until(3.6 + Over);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern void mouse_event(uint what, int x, int y, int by, IntPtr extra);

    private static void TurnWheel(int by) => mouse_event(0x0800, 0, 0, by * 120, IntPtr.Zero);

    /// <summary>A program for the island to be in the way of: a window with tabs, nobody's in particular. A click that reaches it chooses the tab.</summary>
    private sealed class Program : FrameworkElement
    {
        public const double Wide = 676, High = 240;
        private const double X = 8, Y = 4, W = Wide - 2 * X, H = High - 16, One = 132;
        private static readonly string[] Tabs = ["Почта", "Документы", "Маршрут", "Заметки"];
        private int _tab;

        protected override void OnMouseLeftButtonDown(System.Windows.Input.MouseButtonEventArgs e)
        {
            var at = e.GetPosition(this);
            int tab = (int)((at.X - X - 10) / (One + 4));
            if (at.Y > Y + 40 || tab < 0 || tab >= Tabs.Length) return;
            _tab = tab;
            InvalidateVisual();
        }

        private static Brush Ink(int rgb, double a = 1)
        {
            var b = new SolidColorBrush(Color.FromArgb((byte)(255 * a), (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
            b.Freeze();
            return b;
        }

        protected override void OnRender(DrawingContext dc)
        {
            for (int i = 5; i > 0; i--) dc.DrawRoundedRectangle(Ink(0x120A2C, 0.05), null, new Rect(X - i, Y - i + 3, W + 2 * i, H + 2 * i), 12 + i, 12 + i);
            dc.PushClip(new RectangleGeometry(new Rect(X, Y, W, H), 11, 11));
            dc.DrawRectangle(Ink(0xD9DDE8), null, new Rect(X, Y, W, H));
            dc.DrawRectangle(Ink(0xFFFFFF), null, new Rect(X, Y + 37, W, H));
            var plain = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            var bold = new Typeface(plain.FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            void Words(string s, double x, double y, double size, int rgb, Typeface face) =>
                dc.DrawText(new FormattedText(s, Loc.Culture, FlowDirection.LeftToRight, face, size, Ink(rgb), 2), new Point(x, y));
            void Line(double x, double y, double w, int rgb = 0xD5DAE6, double h = 7) => dc.DrawRoundedRectangle(Ink(rgb), null, new Rect(x, y, w, h), h / 2, h / 2);
            for (int i = 0; i < Tabs.Length; i++)
            {
                double x = X + 10 + i * (One + 4);
                if (i == _tab) dc.DrawRoundedRectangle(Ink(0xFFFFFF), null, new Rect(x, Y + 6, One, 40), 9, 9);
                Words(Tabs[i], x + 14, Y + 13, 12, i == _tab ? 0x1B1E2B : 0x5C6378, i == _tab ? bold : plain);
                Words("×", x + One - 20, Y + 11, 13, 0x7A8196, plain);
            }
            dc.DrawRoundedRectangle(Ink(0xEEF0F6), null, new Rect(X + 14, Y + 46, W - 28, 24), 12, 12);
            Line(X + 28, Y + 55, 150, 0xB9C0D2, 6);
            double y0 = Y + 84;
            if (_tab != 2)
                for (int i = 0; i < 4; i++)
                {
                    double y = y0 + i * 34;
                    dc.DrawEllipse(Ink(new[] { 0x6C84E6, 0xF287B4, 0x4FB4F0, 0xF2A65A }[i]), null, new Point(X + 34, y + 12), 11, 11);
                    Line(X + 56, y + 3, 120 + i * 17, 0x9AA3BA); Line(X + 56, y + 15, 380 - i * 31); Line(X + W - 74, y + 3, 44);
                }
            else
            {
                // a way across a town
                dc.DrawRoundedRectangle(Ink(0xE3EEDF), null, new Rect(X + 14, y0, 400, 160), 10, 10);
                for (int i = 0; i < 4; i++) dc.DrawLine(new Pen(Ink(0xFFFFFF), 5), new Point(X + 14, y0 + 20 + i * 42), new Point(X + 414, y0 + 6 + i * 42));
                for (int i = 0; i < 6; i++) dc.DrawLine(new Pen(Ink(0xFFFFFF), 5), new Point(X + 50 + i * 66, y0), new Point(X + 34 + i * 66, y0 + 160));
                dc.DrawGeometry(null, new Pen(Ink(0x3D6BFF), 5) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Geometry.Parse($"M{X + 74},{y0 + 112} l5,-42 l131,-5 l6,-42 l66,-2"));
                dc.DrawEllipse(Ink(0x3D6BFF), new Pen(Brushes.White, 3), new Point(X + 74, y0 + 112), 7, 7);
                dc.DrawEllipse(Ink(0xF0506E), new Pen(Brushes.White, 3), new Point(X + 282, y0 + 21), 7, 7);
                Line(X + 434, y0 + 6, 130, 0x9AA3BA, 9); Line(X + 434, y0 + 26, 180); Line(X + 434, y0 + 40, 150); Line(X + 434, y0 + 54, 168);
                dc.DrawRoundedRectangle(Ink(0x3D6BFF), null, new Rect(X + 434, y0 + 76, 104, 28), 14, 14);
            }
            dc.Pop();
        }
    }
}
#endif
