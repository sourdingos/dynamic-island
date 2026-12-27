using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: the small parts the user puts on the folded capsule and in the circles beside it: one list for both. A part knows
/// what it shows now, how it can look and what a click and the wheel over it do; what has to be measured for it is measured
/// only while it is seen. Where they stand: MainWindow.Sides.cs; choosing them: MainWindow.MiniEdit.cs.
/// </summary>
public partial class MainWindow
{
    /// <summary>One of the list. <paramref name="Looks"/>: how it can look, the usual one in a circle first, the usual one in the capsule marked "*".</summary>
    private sealed record MiniKind(string Id, string Group, string Glyph, string Name, string Color, string Looks, Func<MiniView.Face> Now)
    {
        public Action? Press { get; init; }
        public Action<int>? Wheel { get; init; }
        /// <summary>The widest text it usually has.</summary>
        public string Room { get; init; } = "";
        /// <summary>More about it now, for the tip (its name goes before).</summary>
        public Func<string>? Tip { get; init; }

        public string[] AllLooks => Looks.Replace("*", "").Split(' ');
        public string UsualLook(bool alone) => alone ? AllLooks[0] : Array.Find(Looks.Split(' '), l => l.EndsWith('*'))?.TrimEnd('*') ?? AllLooks[0];
    }

    private static string MiniValues => L.T("Показатели");
    private static string MiniSwitches => L.T("Переключатели");
    private static string MiniDoes => L.T("Действия");
    private static string MiniMusic => L.T("Музыка");
    private static string MiniTabs => L.T("Вкладки острова");
    private static string MiniOwn => L.T("Программы и своё");
    private static string[] MiniGroups => [MiniValues, MiniSwitches, MiniDoes, MiniMusic, MiniTabs, MiniOwn];

    private static string LookName(string look) => look switch
    {
        "fill" => L.T("На весь круг"), "ring" => L.T("Кольцо"), "num" => L.T("Кольцо с числом"), "value" => L.T("Значок и число"), "graph" => L.T("График"),
        "name" => L.T("С названием"), "text" => L.T("Только текст"), "leaf" => L.T("Листок"), "dial" => L.T("Стрелки"), _ => L.T("Значок"),
    };

    private const string OpenPart = "open:";
    private List<MiniKind>? _miniKinds;
    private List<MiniKind> MiniKinds => _miniKinds ??= MakeMiniKinds().FindAll(k => PartHere(k.Id));

    private List<MiniKind> MakeMiniKinds()
    {
        const string red = "#FF453A", blue = "#0A84FF", violet = "#5E5CE6", green = "#30D158", amber = "#FF9F0A", yellow = "#FFD60A", sky = "#64D2FF", pink = "#FF5C8A";
        static string Percent(double v) => $"{v:0}%";
        MiniView.Face Load(string glyph, double? value) => value is { } v ? new(glyph, Percent(v), $"{v:0}", Level: v / 100) : new(glyph, "…", Dim: true);
        MiniView.Face Heat(double? value) => value is { } v ? new("\uE9CA", $"{v:0}°", $"{v:0}°", Level: v / 100) : new("\uE9CA", "–", "–", Dim: true);
        Action Tab(RadioButton tab) => () => OpenTabFromPart(tab);
        void Louder(int way) { _audio.Master = Math.Clamp(_audio.Master + way * 0.04f, 0f, 1f); }

        var all = new List<MiniKind>
        {
            new("cpu", MiniValues, "\uE9D9", L.T("Процессор"), "#FF5E7A", "num ring value* graph", () => Load("\uE9D9", PillStats()?.Cpu)) { Press = Tab(TabSystem), Room = "100%" },
            new("gpu", MiniValues, "\uE7F4", L.T("Видеокарта"), "#7BE03A", "num ring value* graph", () => Load("\uE7F4", PillStats()?.Gpu)) { Press = Tab(TabSystem), Room = "100%" },
            new("ram", MiniValues, "\uE950", L.T("Память"), "#2ED4FF", "num ring value* graph", () => Load("\uE950", PillStats()?.Ram)) { Press = Tab(TabSystem), Room = "100%" },
            new("cputemp", MiniValues, "\uE9CA", L.T("Темп. процессора"), "#FF7A45", "num value*", () => Heat(PillSensors()?.CpuTemp)) { Press = Tab(TabSystem), Room = "100°" },
            new("gputemp", MiniValues, "\uE9CA", L.T("Темп. видеокарты"), "#FFB340", "num value*", () => Heat(PillSensors()?.GpuTemp)) { Press = Tab(TabSystem), Room = "100°" },
            new("net", MiniValues, "\uE896", L.T("Сеть"), sky, "value* graph icon", NetFace) { Press = Tab(TabSystem), Tip = () => "↓ " + L.F("{0}/с", DownloadWatcher.FormatBytes(_netDown)) + "   ↑ " + L.F("{0}/с", DownloadWatcher.FormatBytes(_netUp)) },
            new("battery", MiniValues, "\uE83F", L.T("Батарея"), green, "num ring value*", BatteryFace) { Room = "100%" },
            new("volume", MiniValues, "\uE767", L.T("Громкость"), sky, "ring num value*", VolumeFace)
                { Room = "100%", Wheel = Louder, Press = () => { _audio.MasterMuted = !_audio.MasterMuted; }, Tip = () => L.T("колёсико — громче и тише, клик — без звука") },
            new("weather", MiniValues, "\uE753", L.T("Погода"), yellow, "value* icon text", WeatherFace) { Press = Tab(TabWeather) },
            new("date", MiniValues, "\uE787", L.T("Дата"), red, "leaf value* text", DateFace) { Press = Tab(TabCalendar) },
            new("dial", MiniValues, "\uE823", L.T("Часы со стрелками"), amber, "dial*", () => new("\uE823", Level: DateTime.Now.TimeOfDay.TotalMinutes % 720 / 720)) { Press = Tab(TabTimer) },
            new("todo", MiniValues, "\uE762", L.T("Список дел"), green, "icon* value", TodoFace) { Press = () => OpenHomePart("todo") },
            new("next", MiniValues, "\uEA8F", L.T("Ближайшее напоминание"), amber, "value* text icon", NextFace) { Press = Tab(TabCalendar), Tip = () => NextReminder() is { } r ? r.Title + " · " + r.When.ToString("d MMM, " + (_settings.Clock12 ? "h:mm" : "HH:mm"), Loc.Culture) : L.T("напоминаний нет") },
            new("unread", MiniValues, "\uE8BD", L.T("Непрочитанные"), blue, "icon* value", () => new("\uE8BD", _unread.ToString(Loc.Culture), _unread == 0 ? "" : _unread > 99 ? "99+" : _unread.ToString(Loc.Culture), Dim: _unread == 0)) { Press = Tab(TabHome) },

            new("game", MiniValues, "\uE7FC", L.T("Время в игре"), "#8E8CFF", "value* icon text", GameFace) { Press = () => OpenFun("games"), Room = "0:00", Tip = () => _gameClock?.Now is { } g ? g.Game.Name : L.T("сегодня во всех играх") },
            new("manga", MiniValues, "\uE736", L.T("Новые главы"), green, "icon* value", MangaFace) { Press = () => OpenFun("manga"), Tip = () => string.Join(", ", Mangas.Titles.Where(m => m.Fresh > 0).Take(4).Select(m => m.Name)) },

            new("study", MiniValues, "\uE7BE", L.T("Слова на сегодня"), blue, "value* icon", StudyFace) { Press = () => OpenStudyTab(), Room = "99", Tip = StudyTip },

            new("timer", MiniDoes, "\uE916", L.T("Таймер"), amber, "ring value* icon", TimerFace) { Press = PressTimerPart, Wheel = TurnTimerPart, Room = "00:00", Tip = () => _timer.Active ? L.T("клик — пауза и дальше") : L.F("клик — запустить на {0} мин, колёсико меняет время", _settings.PartTimer) },
        };

        // what is switched on and off
        foreach (var id in new[] { "mic", "sound", "dnd", "record", "output", "theme" })
        {
            var (_, glyph, label) = AllActions.First(a => a.Id == id);
            all.Add(new(id, MiniSwitches, glyph, label, id switch { "dnd" => violet, "output" => blue, "theme" => amber, _ => red }, "icon* name", () => ActionPart(id))
            { Press = () => _ = RunAction(id), Tip = id switch { "mic" => () => _audio.MicMuted == true ? L.T("выключен") : L.T("включён"), "sound" => () => _audio.MasterMuted ? L.T("выключен") : L.T("включён"), _ => null } });
        }
        foreach (var id in new[] { "wifi", "bt", "vpn", "air", "clean" })
            if (_controls.TryGetValue(id, out var c))
                all.Add(new(id, MiniSwitches, c.Glyph, c.Name, c.On.ToString(), "icon* name", () => ControlPart(id)) { Press = c.Press, Tip = () => _controlNow.TryGetValue(id, out var now) ? now.Sub : "" });
        all.Add(new("ghost", MiniSwitches, "\uE7B3", L.T("Прозрачный под курсором"), sky, "icon* name", () => new("\uE7B3", L.T("Прозрачный"), On: _settings.Ghost)) { Press = ToggleGhost });

        foreach (var (id, glyph, label) in AllActions.Where(a => all.All(k => k.Id != a.Id)))
        {
            var top = ActionColors.GetValueOrDefault(id, (blue, blue)).Item1;
            var ink = (Color)ColorConverter.ConvertFromString(top);
            all.Add(new(id, MiniDoes, glyph, label, top, "icon* name", () => new(glyph, label, Ink: ink)) { Press = () => _ = RunAction(id) });
        }

        // the player
        all.Add(new(LikePart, MiniMusic, "\uEB51", L.T("Нравится"), pink, "icon*", () => _lastMedia is { } m && LikedNow(m) ? new("\uEB52", On: true) : new("\uEB51", Dim: _lastMedia == null)) { Press = () => _ = ToggleLikeAsync(), Tip = () => _lastMedia is { } m ? LikeKey(m) : "" });
        all.Add(new("play", MiniMusic, "\uE768", L.T("Пауза и дальше"), pink, "icon*", () => new(_lastMedia?.IsPlaying == true ? "\uE769" : "\uE768", Dim: _lastMedia == null)) { Press = () => _ = _media.TogglePlayPause(), Wheel = Louder });
        all.Add(new("next track", MiniMusic, "\uE893", L.T("Следующий трек"), pink, "icon*", () => new("\uE893", Dim: _lastMedia == null)) { Press = () => _ = _media.Next() });
        all.Add(new("previous track", MiniMusic, "\uE892", L.T("Предыдущий трек"), pink, "icon*", () => new("\uE892", Dim: _lastMedia == null)) { Press = () => _ = _media.Previous() });
        all.Add(new("cover", MiniMusic, "\uE8D6", L.T("Обложка"), pink, "icon*", () => new("\uE8D6", Dim: _lastMedia == null, Picture: RoundCover())) { Press = Tab(TabMusic), Tip = () => _lastMedia is { } m ? LikeKey(m) : "" });
        all.Add(new("song", MiniMusic, "\uE8D6", L.T("Название песни"), pink, "text* value", () => _lastMedia is { } m ? new("\uE8D6", Shorten(m.Title, 24), Ink: _albumColor) : new("\uE8D6", "–", Dim: true)) { Press = Tab(TabMusic), Tip = () => _lastMedia is { } m ? LikeKey(m) : "" });

        foreach (var tab in Tabs)
        {
            string glyph = tab.Tag as string ?? "", name = tab.Content as string ?? tab.Name;
            all.Add(new("tab:" + tab.Name, MiniTabs, glyph, name, blue, "icon* name", () => new(tab.Tag as string ?? glyph, tab.Content as string ?? name)) { Press = Tab(tab) });
        }
        return all;
    }

    /// <summary>The kind of a part: one of the list, a program (file, folder, site), or the user's own words; null: it is gone (from a newer version, a tab that is no more).</summary>
    private MiniKind? KindOf(MiniPart p)
    {
        if (p.Id == "text")
        {
            var words = p.Text.Length > 0 ? p.Text : "✦";
            return new("text", MiniOwn, "\uE8D2", L.T("Своя надпись"), "#64D2FF", "text*", () => new(Text: words));
        }
        if (!p.Id.StartsWith(OpenPart, StringComparison.Ordinal)) return MiniKinds.Find(k => k.Id == p.Id);
        var path = p.Id[OpenPart.Length..];
        bool site = SiteLinks.IsSite(path);
        var name = site ? SiteLinks.NameOf(path) : AppIndex.IsStoreApp(path) ? _apps.NameOf(path) ?? L.T("Программа") : Path.GetFileNameWithoutExtension(path.TrimEnd('\\'));
        var picture = site ? SiteBadge(path) : ShellIcons.Get(path, 64) ?? SmallAppIcon(path);
        return new(p.Id, MiniOwn, site ? "\uE774" : "\uE7AC", name, "#0A84FF", "fill icon* name", () => new(site ? "\uE774" : "\uE7AC", Shorten(name, 18), Picture: picture))
        { Press = () => { if (site) SafeShell.OpenUrl(path); else AppIndex.Launch(path); } };
    }

    /// <summary>A part as it stands somewhere: its view, following what it shows.</summary>
    private sealed record Mini(MiniPart Part, MiniKind Kind, MiniView View)
    {
        public void Update() => View.Show(Kind.Now());
    }

    private Mini? MakeMini(MiniPart p, double size, bool alone)
    {
        if (KindOf(p) is not { } kind) return null;
        string look = kind.AllLooks.Contains(p.Look) ? p.Look : kind.UsualLook(alone);
        var chosen = Theme.Parse(p.Color);
        var view = new MiniView(look, size, alone, chosen ?? Theme.Parse(kind.Color) ?? Colors.White) { Chosen = chosen, Back = p.Back, Room = kind.Room, Press = kind.Press, Wheel = kind.Wheel };
        System.Windows.Automation.AutomationProperties.SetName(view, kind.Name);
        if (kind.Press != null) view.Cursor = System.Windows.Input.Cursors.Hand;
        var made = new Mini(p, kind, view);
        // the tip says what it is now, not what it was when it was made
        view.ToolTip = kind.Name;
        view.ToolTipOpening += (_, _) => view.ToolTip = kind.Tip?.Invoke() is { Length: > 0 } more ? kind.Name + ": " + more : kind.Name;
        made.Update();
        return made;
    }

    // ---------------------------------------------------------------- what they show

    private MiniView.Face NetFace()
    {
        if (_netAt == default) return new("\uE896", "…", Dim: true);
        // against the fastest it has been lately: a line's own top speed isn't known
        _netTop = Math.Max(Math.Max(_netTop * 0.995, _netDown), 200_000);
        return new("\uE896", L.F("{0}/с", DownloadWatcher.FormatBytes(_netDown)), Level: _netDown / _netTop);
    }
    private double _netTop;

    private MiniView.Face BatteryFace()
    {
        int b = _demoMedia != null ? 87 : BatteryPercent();
        return b < 0 ? new("\uE83F", "–", "–", Dim: true) : new(Charging() ? "\uEA93" : "\uE83F", b + "%", b.ToString(Loc.Culture), Level: b / 100.0);
    }

    private static bool Charging() => System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;

    private MiniView.Face VolumeFace()
    {
        bool off = _audio.MasterMuted;
        double v = Math.Max(0, _audio.Master);
        return new(off ? "\uE74F" : v < 0.34 ? "\uE993" : v < 0.67 ? "\uE994" : "\uE995", off ? L.T("нет") : $"{v * 100:0}%", off ? "" : $"{v * 100:0}", Level: off ? 0 : v, Dim: off);
    }

    private MiniView.Face WeatherFace()
    {
        if (_lastWeather is not { } w) return new("\uE753", "–", Dim: true);
        var glyph = WeatherService.Glyph(w.Code, w.IsDay);
        return new(glyph, Deg(w.Temp), Symbol: true, Ink: glyph is "☀" or "⛅" ? Color.FromRgb(0xFF, 0xD6, 0x0A) : Color.FromRgb(0xA8, 0xC4, 0xE0));
    }

    private static MiniView.Face DateFace()
    {
        var now = DateTime.Now;
        return new("\uE787", now.ToString("d MMM", Loc.Culture), now.Day.ToString(Loc.Culture), now.ToString("ddd", Loc.Culture).ToUpper(Loc.Culture));
    }

    private MiniView.Face TodoFace()
    {
        int left = Todos.Count(t => !t.Done);
        return new("\uE762", left.ToString(Loc.Culture), left == 0 ? "" : left > 99 ? "99+" : left.ToString(Loc.Culture));
    }

    private Reminder? NextReminder() => _settings.Reminders.Where(r => !r.Notified && r.When > DateTime.Now).MinBy(r => r.When);

    private MiniView.Face NextFace()
    {
        if (NextReminder() is not { } r) return new("\uEA8F", "–", Dim: true);
        var today = DateTime.Today;
        string time = r.When.ToString(_settings.Clock12 ? "h:mm" : "HH:mm", Loc.Culture);
        return new("\uEA8F", r.When.Date == today ? time : r.When.Date == today.AddDays(1) ? L.F("завтра {0}", time) : r.When.ToString("d MMM", Loc.Culture), Ink: Color.FromRgb(0xFF, 0x9F, 0x0A));
    }

    private MiniView.Face TimerFace() => _timer.Active
        ? new(_timer.Running ? "\uE769" : "\uE768", _timer.Display, Level: _timer.Progress, Ink: Color.FromRgb(0xFF, 0x9F, 0x0A))
        : new("\uE916", $"{_settings.PartTimer}:00", Level: 0);

    private void PressTimerPart()
    {
        if (!_timer.Active) { StartQuickTimer(TimeSpan.FromMinutes(_settings.PartTimer)); return; }
        if (_timer.Running) _timer.Pause(); else _timer.Start();
        UpdateLive();
    }

    /// <summary>The wheel: how long the next one will be, or more and less time for the one that runs.</summary>
    private void TurnTimerPart(int way)
    {
        if (_timer.Active) { if (way > 0 || _timer.Remaining > TimeSpan.FromSeconds(70)) _timer.Add(TimeSpan.FromMinutes(way)); }
        else { _settings.PartTimer = Math.Clamp(_settings.PartTimer + way * (_settings.PartTimer + (way > 0 ? 1 : 0) > 10 ? 5 : 1), 1, 120); _settings.SaveSoon(); }
        UpdateMinis(now: true);
    }

    private MiniView.Face ActionPart(string id)
    {
        var (glyph, label, on) = ActionFace(id);
        return new(id == "output" ? _outputGlyph : glyph, label, On: on);
    }

    private MiniView.Face ControlPart(string id)
    {
        var (glyph, name, _, _) = _controls[id];
        bool known = _controlNow.TryGetValue(id, out var now);
        return new(glyph, id switch { "air" => L.T("Полёт"), "clean" => L.T("Стол"), _ => name }, On: known && now.On == true, Dim: known && now.On == null);
    }

    /// <summary>The cover as a small round picture, made again only for another cover.</summary>
    private ImageSource? RoundCover()
    {
        if (_lastArt == null) return _miniCover = null;
        if (ReferenceEquals(_miniCoverOf, _lastArt) && _miniCover != null) return _miniCover;
        _miniCoverOf = _lastArt;
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            var brush = new ImageBrush(_lastArt) { Stretch = Stretch.UniformToFill };
            dc.DrawEllipse(brush, null, new Point(32, 32), 32, 32);
        }
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(64, 64, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(v);
        bmp.Freeze();
        return _miniCover = bmp;
    }
    private object? _miniCoverOf;
    private ImageSource? _miniCover;

    /// <summary>A site's letter on its colour, as a picture (its own icon would have to be downloaded).</summary>
    private static ImageSource SiteBadge(string url)
    {
        var tile = SiteTile(url);
        tile.Measure(new Size(AppIcon, AppIcon));
        tile.Arrange(new Rect(0, 0, AppIcon, AppIcon));
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(AppIcon * 2), (int)(AppIcon * 2), 192, 192, PixelFormats.Pbgra32);
        bmp.Render(tile);
        bmp.Freeze();
        return bmp;
    }

    // ---------------------------------------------------------------- what they open

    /// <summary>A click on a part opens its tab; the same click with that tab open already folds the island.</summary>
    private void OpenTabFromPart(RadioButton tab)
    {
        if (_mode == Mode.Expanded && tab.IsChecked == true) { _pinnedOpen = false; SetMode(Mode.Compact); return; }
        OpenTab(tab);
    }

    private void OpenHomePart(string widget)
    {
        OpenTab(TabHome);
        Dispatcher.BeginInvoke(() => OpenHomeWidget(widget), System.Windows.Threading.DispatcherPriority.Loaded);
    }
}
