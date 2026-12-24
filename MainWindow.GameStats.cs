using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: «Развлечения» → Игры → Статистика: how much was played in a week, two weeks, a month, three, half a year, a year or between two
/// days picked by hand, in all games or in one: a chart, each game's part, the longest and the best; saved as a picture or as a table.
/// The island keeps every day it has counted, for as long as the game stands on the shelf.
/// </summary>
public partial class MainWindow
{
    private const string StatsView = "stats";
    private static bool IsStats(string view) => view.StartsWith(StatsView, StringComparison.Ordinal);
    /// <summary>The one game whose statistics are open ("": all of them).</summary>
    private string StatsOne => IsStats(_funView) && _funView.Length > StatsView.Length ? _funView[(StatsView.Length + 1)..] : "";

    /// <summary>So many spans back from today, and the days picked by hand.</summary>
    private int _statBack;
    private (DateTime From, DateTime To) _statOwn = (DateTime.Today.AddDays(-6), DateTime.Today);
    /// <summary>The two months are open for picking.</summary>
    private bool _statPick;
    /// <summary>From the statistics to a picture of them: the way back leads here again. And the game they are of.</summary>
    private bool _shareStats;
    private string _shareStatsOne = "";

    private (string Id, string Name)[] SpanNames =>
        [("week", L.T("Неделя")), ("fortnight", L.T("2 недели")), ("month", L.T("Месяц")), ("quarter", L.T("3 месяца")), ("half", L.T("6 месяцев")), ("year", L.T("Год")), ("own", L.T("Свои даты"))];

    private (DateTime From, DateTime To) StatDays => _settings.GameSpan == "own" ? _statOwn : GameStats.Span(_settings.GameSpan, DateTime.Today, _statBack);

    private GameStats.Sum StatSum(string one)
    {
        var (from, to) = StatDays;
        return GameStats.Of(one.Length > 0 ? Games.Games.FindAll(g => g.Id == one) : Games.Games, from, to, DateTime.Today);
    }

    // ================================================================ colours: one game has the same one, whatever span is looked at

    // (five that can be told apart side by side by any eye, on a dark plate and on a light one; what is left is grey)
    private static readonly string[] StatDark = ["#338ced", "#e76624", "#00a888", "#d28e05", "#e24d8b"], StatLight = ["#257de0", "#f47230", "#00b894", "#f2a600", "#ee7fac"];
    private readonly Dictionary<string, int> _statInks = [];

    /// <summary>The five most played have one each, and keep it; one that isn't among them now gives its own back only when it is needed.</summary>
    private void DealInks(GameStats.Sum s)
    {
        var first = s.Games.Take(StatDark.Length).Select(g => g.Game.Id).ToList();
        foreach (var id in first)
        {
            if (_statInks.ContainsKey(id)) continue;
            if (_statInks.Count == StatDark.Length) _statInks.Remove(_statInks.Keys.First(k => !first.Contains(k)));
            _statInks[id] = Enumerable.Range(0, StatDark.Length).First(i => !_statInks.ContainsValue(i));
        }
    }

    private Brush StatInk(string id) => _statInks.TryGetValue(id, out int i) ? TintText((_settings.DarkTheme ? StatDark : StatLight)[i]) : TintText("#8E8E93");

    // ================================================================ the page

    private UIElement StatsPage(string one)
    {
        var page = new StackPanel();
        var picker = new RangePicker { Busy = d => (one.Length > 0 ? Games.Games.Find(g => g.Id == one)?.Days.GetValueOrDefault(GameShelf.KeyOf(d)) ?? 0 : Games.On(d)) > 0 };
        picker.Set(_statOwn.From, _statOwn.To);
        var quick = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var own = SettingsTile(L.T("С КАКОГО ДНЯ ПО КАКОЙ"), picker, quick);
        own.Margin = new Thickness(0, 6, 0, 0);
        var rest = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };

        var spans = new WrapPanel();
        foreach (var (id, name) in SpanNames)
        {
            var chip = new RadioButton { Style = (Style)FindResource("Segment"), GroupName = "GameSpan", Content = name, Tag = id, IsChecked = _settings.GameSpan == id, Margin = new Thickness(0, 0, 2, 0) };
            chip.Checked += (_, _) =>
            {
                if (_settings.GameSpan == id) return;
                // the days chosen by hand begin where one was looking
                if (id == "own") { _statOwn = StatDays; _statPick = true; picker.Set(_statOwn.From, _statOwn.To); }
                _settings.GameSpan = id;
                _settings.SaveSoon();
                _statBack = 0;
                Fill();
            };
            spans.Children.Add(chip);
        }
        void Take(DateTime from, DateTime to) { _statOwn = (from, to); _statPick = false; picker.Set(from, to); Fill(); }
        var today = DateTime.Today;
        var month = new DateTime(today.Year, today.Month, 1);
        foreach (var (name, days) in new (string, Func<(DateTime, DateTime)>)[]
        {
            (L.T("Этот месяц"), () => (month, today)), (L.T("Прошлый месяц"), () => (month.AddMonths(-1), month.AddDays(-1))), (L.T("Этот год"), () => (new DateTime(today.Year, 1, 1), today)),
            (L.T("Прошлый год"), () => (new DateTime(today.Year - 1, 1, 1), new DateTime(today.Year - 1, 12, 31))),
            (L.T("Всё время"), () => (GameStats.Of(Games.Games, today, today, today).Since ?? today, today)),
        })
        {
            var chip = new Button { Style = (Style)FindResource("ToolChip"), Content = name, Margin = new Thickness(0, 0, 5, 0), Focusable = false };
            chip.Click += (_, _) => { var (from, to) = days(); Take(from, to); };
            quick.Children.Add(chip);
        }
        // both ends chosen: the months make room for what was asked for
        picker.Changed += (from, to, both) => { _statOwn = (from, to); _statPick = !both; Fill(); };
        page.Children.Add(spans);
        page.Children.Add(own);
        page.Children.Add(rest);
        Fill();
        return page;

        void Fill()
        {
            own.Visibility = _settings.GameSpan == "own" && _statPick ? Visibility.Visible : Visibility.Collapsed;
            rest.Children.Clear();
            var s = StatSum(one);
            DealInks(s);
            rest.Children.Add(StatsTile(s, one, by => { _statBack = Math.Max(0, _statBack + by); Fill(); }, i =>
            {
                // a week or a month of the chart: a click goes into it
                if (s.Step == "day") return;
                _settings.GameSpan = "own";
                foreach (RadioButton chip in spans.Children) chip.IsChecked = (string)chip.Tag == "own";
                Take(s.Columns[i].From, s.Columns[i].To);
            }, () => { _statPick = !_statPick; Fill(); }));
            if (s.Seconds > 0)
            {
                rest.Children.Add(StatFacts(s, one.Length > 0));
                if (one.Length == 0) rest.Children.Add(StatGames(s));
            }
            string hint = s.Since is not { } since ? L.T("Остров ещё не насчитал ни минуты: просто играйте, он сам узнает игру и начнёт считать.")
                : since > s.From ? L.F("Остров считает с {0}: что было раньше, он не знает.", since.ToString("d MMMM yyyy", Loc.Culture)) + (Games.Games.Exists(g => g.Before > 0) ? " " + L.T("Часы из Steam и вписанные вами в этот счёт не входят: у них нет дней.") : "") : "";
            if (hint.Length > 0) { var h = SettingsHint(hint); h.Margin = new Thickness(6, 10, 6, 0); rest.Children.Add(h); }
            Remeasure();
        }
    }

    /// <summary>"25 ноября – 24 декабря", with the years where they are not this one.</summary>
    internal static string DaysWords(DateTime from, DateTime to, DateTime today)
    {
        string Day(DateTime d, bool month, bool year) => d.ToString(month ? year ? "d MMMM yyyy" : "d MMMM" : "%d", Loc.Culture);
        bool years = from.Year != to.Year || to.Year != today.Year;
        return from == to ? Day(from, true, years) : from.Year == to.Year && from.Month == to.Month ? Day(from, false, false) + "–" + Day(to, true, years) : Day(from, true, years && from.Year != to.Year) + " – " + Day(to, true, years);
    }

    /// <summary>How much it was, how that stands beside the time before, and the chart.</summary>
    private Border StatsTile(GameStats.Sum s, string one, Action<int> shift, Action<int> pick, Action other)
    {
        bool own = _settings.GameSpan == "own";
        Button Arrow(string glyph, string tip, int by, bool can) { var b = NoteTool(glyph, tip, () => shift(by), 26); b.FontSize = 10; b.IsEnabled = can; b.Opacity = can ? 1 : 0.3; b.VerticalAlignment = VerticalAlignment.Center; return b; }
        var days = new TextBlock { Text = DaysWords(s.From, s.To, DateTime.Today), Style = (Style)FindResource("Caption"), VerticalAlignment = VerticalAlignment.Center };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(own ? 0 : -8, 0, 0, 0) };
        if (!own) head.Children.Add(Arrow("\uE76B", L.T("Раньше"), 1, s.Since is { } first && first < s.From));
        head.Children.Add(days);
        if (!own) head.Children.Add(Arrow("\uE76C", L.T("Позже"), -1, _statBack > 0));
        else head.Children.Add(NoteLink(_statPick ? L.T("Скрыть календарь") : L.T("Другие даты"), other, new Thickness(8, 0, 0, 0)));

        var total = new TextBlock { Text = s.Seconds < 60 ? L.T("0 мин") : DayUsage.Spell(s.Seconds), FontSize = 28, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)FindResource("DisplayFont"), Margin = new Thickness(0, 1, 0, 1) };
        total.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        var under = new List<string>();
        if (s.Seconds >= 60 && s.Days > 1) under.Add(L.F("в среднем {0} в день", DayUsage.Spell(s.PerDay)));
        if (s.Before is { } before && (before >= 60 || s.Seconds >= 60))
            under.Add(before < 60 ? L.T("до этого столько же дней не играли") : Math.Abs(s.Seconds - before) < before * 0.02 ? L.T("столько же, сколько за такое же время до этого")
                : s.Seconds > before ? L.F("на {0} больше, чем за такое же время до этого", DayUsage.Spell(s.Seconds - before)) : L.F("на {0} меньше, чем за такое же время до этого", DayUsage.Spell(before - s.Seconds)));
        var words = new TextBlock { Style = (Style)FindResource("Muted"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Text = s.Seconds < 60 ? L.T("За это время ничего не сыграно") : string.Join(" · ", under), Margin = new Thickness(0, 0, 0, 10) };

        var chart = new StackBars { Short = v => v < 3600 ? L.F("{0} м", (int)(v / 60)) : L.F("{0} ч", (int)(v / 3600)), Long = v => DayUsage.Spell((int)v), Columns = StatColumns(s, one) };
        if (s.Step != "day") { chart.Cursor = Cursors.Hand; chart.Picked += pick; }
        System.Windows.Automation.AutomationProperties.SetName(chart, L.F("Время в играх, {0}: всего {1}", days.Text, total.Text));
        // whose colours these are (one game alone needs no telling)
        var legend = new WrapPanel { Margin = new Thickness(40, 6, 0, 0) };
        foreach (var (name, ink) in one.Length > 0 || s.Games.Count == 0 ? [] : s.Games.Where(g => _statInks.ContainsKey(g.Game.Id)).OrderBy(g => _statInks[g.Game.Id]).Select(g => (g.Game.Name, StatInk(g.Game.Id))).Concat(s.Games.Count > StatDark.Length ? [(L.T("остальные"), StatInk(""))] : []))
        {
            var t = new TextBlock { Text = name, FontSize = 11, MaxWidth = 170, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
            legend.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 14, 0), Children = { new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(2.5), Background = ink, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center }, t } });
        }
        var all = new StackPanel { Children = { head, total, words, chart, legend } };
        Panel.SetZIndex(chart, 1);   // its words lie over what is under it
        return new Border { Style = (Style)FindResource("Tile"), Child = all };
    }

    private List<StackBars.Column> StatColumns(GameStats.Sum s, string one)
    {
        var today = DateTime.Today;
        string Under(GameStats.Column c) => s.Step switch
        {
            "day" => s.Columns.Count <= 14 ? c.From.ToString("ddd", Loc.Culture).ToLower(Loc.Culture) + (s.Columns.Count <= 7 ? " " + c.From.Day : "") : c.From.Day == 1 ? c.From.ToString("d MMM", Loc.Culture).TrimEnd('.') : c.From.Day.ToString(Loc.Culture),
            "week" => c.From.ToString("d MMM", Loc.Culture).TrimEnd('.'), "month" => c.From.ToString(c.From.Month == 1 || c == s.Columns[0] ? "MMM yy" : "MMM", Loc.Culture).Replace(".", ""), _ => c.From.Year.ToString(Loc.Culture),
        };
        string Title(GameStats.Column c) => s.Step switch { "day" => c.From.ToString("dddd, d MMMM", Loc.Culture), "month" when c.From.Day == 1 && c.To == c.From.AddMonths(1).AddDays(-1) => c.From.ToString("MMMM yyyy", Loc.Culture), _ => DaysWords(c.From, c.To, today) };
        // the first five from the ground up, each always at its place; the rest of them together on top
        var first = s.Games.Where(g => _statInks.ContainsKey(g.Game.Id)).OrderBy(g => _statInks[g.Game.Id]).ToList();
        return s.Columns.ConvertAll(c =>
        {
            var parts = first.Select(g => new StackBars.Part(g.Game.Name, StatInk(g.Game.Id), c.Parts.GetValueOrDefault(g.Game.Id))).ToList();
            double left = c.Seconds - parts.Sum(p => p.Value);
            if (left > 0) parts.Add(new(L.T("остальные"), StatInk(""), left));
            return new StackBars.Column(Under(c), Title(c), c.From <= today && c.To >= today, parts);
        });
    }

    /// <summary>Four things worth knowing, side by side.</summary>
    private FrameworkElement StatFacts(GameStats.Sum s, bool one)
    {
        var row = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(0, 10, -8, 0) };
        void Fact(string caption, string number, string words)
        {
            var big = new TextBlock { Text = number, FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 1) };
            big.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            row.Children.Add(new Border { Style = (Style)FindResource("Tile"), Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(13, 10, 10, 10), Child = new StackPanel { Children = {
                new TextBlock { Text = caption, Style = (Style)FindResource("Muted"), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis }, big,
                new TextBlock { Text = words, Style = (Style)FindResource("Muted"), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = words } } } });
        }
        string Short(DateTime d) => d.ToString(d.Year == DateTime.Today.Year ? "d MMMM" : "d MMM yyyy", Loc.Culture);
        Fact(L.T("Дней с играми"), s.Played.ToString(Loc.Culture), L.F("из {0}", s.Days));
        Fact(L.T("Сеансов"), s.Sessions == 0 ? "–" : s.Sessions.ToString(Loc.Culture), s.Sessions == 0 ? "" : L.F("в среднем {0}", DayUsage.Spell(s.Seconds / s.Sessions)));
        Fact(L.T("Самый долгий сеанс"), s.Longest is { } l ? DayUsage.Spell(l.Session.Seconds) : "–", s.Longest is { } l2 ? Short(l2.Session.Start) + (one ? "" : ", " + l2.Game.Name) : "");
        Fact(L.T("Больше всего за день"), s.Best is { } b ? DayUsage.Spell(b.Seconds) : "–", s.Best is { } b2 ? Short(b2.Day) : "");
        if (s.Finished.Count == 0 || one) return row;
        var done = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 10, 6, 0) };
        done.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        done.Text = L.F("Пройдено за это время: {0}", string.Join(", ", s.Finished.Select(g => g.Name)));
        return new StackPanel { Children = { row, done } };
    }

    private int _statRows = 6;

    /// <summary>Each game's part of it, the most first: the chart in words.</summary>
    private Border StatGames(GameStats.Sum s)
    {
        var rows = new StackPanel();
        var tile = SettingsTile(L.F("ИГРЫ: {0}", s.Games.Count), rows);
        tile.Margin = new Thickness(0, 10, 0, 0);
        int most = s.Games[0].Seconds;
        void Fill()
        {
            rows.Children.Clear();
            foreach (var g in s.Games.Take(_statRows))
            {
                var game = g.Game;
                TextBlock Cell(string text, double width, string ink, double size = 12) { var t = new TextBlock { Text = text, Width = width, FontSize = size, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center }; t.SetResourceReference(TextBlock.ForegroundProperty, ink); return t; }
                var ink = new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2.5), Background = StatInk(game.Id), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 11, 0) };
                var cover = Thumb(game.Cover, GameFaceOf(game, 26), 26, 36, 5);
                var name = new TextBlock { Text = game.Name, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
                name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
                var track = new Grid { Height = 4, Margin = new Thickness(0, 6, 0, 0) };
                var part = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = StatInk(game.Id), HorizontalAlignment = HorizontalAlignment.Left };
                track.SizeChanged += (_, _) => part.Width = Math.Max(3, track.ActualWidth * g.Seconds / most);
                track.Children.Add(part);
                var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 14, 0), Children = { name, track } };
                var time = Cell(DayUsage.Spell(g.Seconds), 88, "Fg", 12.5);
                time.FontWeight = FontWeights.SemiBold;
                var line = new DockPanel { Margin = new Thickness(6, 5, 8, 5) };
                foreach (var left in new FrameworkElement[] { ink, cover }) { DockPanel.SetDock(left, Dock.Left); line.Children.Add(left); }
                foreach (var right in new[] { Cell(L.F("{0} %", Math.Max(1, (int)Math.Round(100.0 * g.Seconds / Math.Max(1, s.Seconds)))), 44, "Fg3"), time, Cell(L.F("дней: {0}", g.Days), 62, "Fg3", 11) }) { DockPanel.SetDock(right, Dock.Right); line.Children.Add(right); }
                line.Children.Add(words);
                var light = Hovered(10);
                var row = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = L.F("{0}: статистика только по ней", game.Name), Children = { light, line } };
                System.Windows.Automation.AutomationProperties.SetName(row, $"{game.Name}, {DayUsage.Spell(g.Seconds)}");
                UnderPointer(row, light);
                GiveTitleMenu(row, game.Id);
                row.MouseLeftButtonUp += (_, _) => { if (!_justDragged) GoFun(StatsView + ":" + game.Id); };
                rows.Children.Add(row);
            }
            if (s.Games.Count > _statRows) rows.Children.Add(NoteLink(L.F("Показать ещё ({0})", s.Games.Count - _statRows), () => { _statRows += 12; Fill(); }, new Thickness(0, 6, 0, 0)));
            Remeasure();
        }
        Fill();
        return tile;
    }

    // ================================================================ kept and shown

    /// <summary>The buttons beside the page's title.</summary>
    private UIElement StatsTools(string one)
    {
        var picture = new Button { Style = (Style)FindResource("ToolChip"), Content = L.T("Картинкой"), ToolTip = L.T("Сохранить, скопировать или отправить друзьям"), Focusable = false, Margin = new Thickness(0, 0, 6, 0) };
        picture.Click += (_, _) => { (_shareStats, _shareStatsOne) = (true, one); _settings.Share.Games = "period"; GoFun(ShareView); };
        var table = new Button { Style = (Style)FindResource("ToolChip"), Content = L.T("Таблицей"), ToolTip = L.T("Файл по дням и играм: открывается в Excel и других таблицах"), Focusable = false };
        table.Click += (_, _) => SaveStatsTable(one);
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { picture, table } };
    }

    /// <summary>Where the tables go: «Документы\Atoll».</summary>
    private static string StatsFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Atoll");

    private string? SaveStatsTable(string one)
    {
        var s = StatSum(one);
        try
        {
            Directory.CreateDirectory(StatsFolder);
            string start = Path.Combine(StatsFolder, $"{L.T("Игры")} {s.From:yyyy-MM-dd} - {s.To:yyyy-MM-dd}"), file = start + ".csv";
            for (int i = 2; File.Exists(file) && i < 1000; i++) file = $"{start} ({i}).csv";
            // (with the mark of UTF-8: without it Excel takes Russian letters for something else)
            File.WriteAllText(file, GameStats.Table(s, CultureInfo.CurrentCulture, L.T("День"), L.T("Всего, ч")), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            ShowToast("\uE74E", L.T("Таблица сохранена в «Документы»"), Path.GetFileName(file), () => SafeShell.ShowInFolder(file), ms: 5000);
            return file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Log.Write("stats: " + ex.GetType().Name + ": " + ex.Message);
            ShowToast("\uE783", L.T("Не получилось сохранить таблицу"), ex.Message, ms: 4000);
            return null;
        }
    }

    /// <summary>The same as a picture for friends.</summary>
    private async Task<ShareSheet> PeriodSheet()
    {
        string one = _shareStats ? _shareStatsOne : "";
        var s = StatSum(one);
        var game = one.Length > 0 ? Games.Games.Find(g => g.Id == one) : null;
        var sheet = new ShareSheet { Heading = _shareHeads.GetValueOrDefault("games|period") ?? (game != null ? game.Name : ShareHeading(true, "period")), Under = DaysWords(s.From, s.To, DateTime.Today) };
        sheet.Facts.Add(new(s.Seconds < 60 ? "0" : PlayShort(s.Seconds), L.T("в играх")));
        if (game == null) sheet.Facts.Add(new(s.Games.Count.ToString(Loc.Culture), L.T("разных игр")));
        sheet.Facts.Add(new(s.Played.ToString(Loc.Culture), L.F("дней из {0}", s.Days)));
        sheet.Facts.Add(s.Best is { } best ? new(PlayShort(best.Seconds), L.F("рекорд, {0}", best.Day.ToString("d MMM", Loc.Culture).TrimEnd('.'))) : new(PlayShort(s.PerDay), L.T("в среднем за день")));
        if (game != null) sheet.Facts.Add(new(s.Sessions.ToString(Loc.Culture), L.T("сеансов")));
        if (s.Games.Count > 0) sheet.Top = new(game != null ? L.T("Игра") : L.T("Больше всего времени"), "", [.. await Task.WhenAll(s.Games.Take(game != null ? 1 : 10).Select(g => ShareTitleOf(g.Game, PlayShort(g.Seconds), g.Seconds)))]);
        if (s.Seconds > 0 && s.Columns.Count > 1)
            sheet.Weeks = new(s.Step switch { "day" => L.T("По дням"), "week" => L.T("По неделям"), "month" => L.T("По месяцам"), _ => L.T("По годам") }, s.Columns.ConvertAll(c => (double)c.Seconds),
                s.From.ToString("d MMM", Loc.Culture), s.To == DateTime.Today ? L.T("сегодня") : s.To.ToString("d MMM", Loc.Culture), PlayShort(s.Columns.Max(c => c.Seconds)));
        return sheet;
    }
}
