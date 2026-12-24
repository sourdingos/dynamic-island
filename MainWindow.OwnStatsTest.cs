#if DEBUG   // a look at the statistics of games: not in the release build
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; stats": a made-up year of playing: every span of the statistics, days picked by hand, one game alone, the picture and the table.</summary>
public partial class MainWindow
{
    private async Task OwnStatsAsync(string folder, Action<string, bool> check)
    {
        var home = Path.Combine(folder, "stats-data");
        Directory.CreateDirectory(home);
        CoverArt.Folder = Path.Combine(home, "covers");
        string Cover(int n) { var f = Path.Combine(home, $"cover{n}.png"); File.WriteAllBytes(f, MadeUpCover(n)); return f; }
        void Press(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        var today = DateTime.Today;
        _games = new GameShelf(Path.Combine(home, "games.json"));
        _settings.FunPart = "games"; _funView = ""; _settings.GameSpan = "week"; _statBack = 0;
        _pinnedOpen = true;
        TabFun.IsChecked = true; Expand();
        GoFun(StatsView);
        await Task.Delay(1200);
        Snap(folder, "stats-empty");
        check("nothing counted yet: said so, nothing breaks", FindAll<TextBlock>(_funBody).Any(t => t.Text.Contains(L.T("Остров ещё не насчитал ни минуты"))) || FindAll<TextBlock>(_funBody).Any(t => t.Text.StartsWith("Остров ещё")));

        (string Name, int From, int To, int Every, int Hours)[] made = [("Пепельный рыцарь", 400, 0, 3, 3), ("Станция «Заря»", 120, 20, 2, 2), ("Долина ветров 2", 340, 150, 2, 4), ("Гонки по крышам", 60, 0, 4, 1), ("Ферма на Луне", 300, 0, 9, 2), ("Орбитальный трамвай", 25, 0, 2, 2), ("Последний маяк", 12, 0, 3, 1)];
        var rnd = new Random(11);
        long whole = 0;
        for (int i = 0; i < made.Length; i++)
        {
            var (name, from, to, every, hours) = made[i];
            var g = new Game { Name = name, Shop = "steam", Cover = i == 5 ? "" : Cover(i + 1), State = "playing", Before = i == 0 ? 3000 : 0 };
            for (int d = from; d >= to; d -= 1 + rnd.Next(every * 2 - 1))
            {
                int s = 600 + rnd.Next(hours * 5400);
                g.Days[GameShelf.KeyOf(today.AddDays(-d))] = s;
                g.Sessions.Insert(0, new GameSession { Start = today.AddDays(-d).AddHours(20), Seconds = s });
                whole += s;
            }
            g.Last = today.AddDays(-to);
            _games.Games.Add(g);
        }
        _games.Games[2].State = "finished"; _games.Games[2].Finished = today.AddDays(-150);
        RadioButton SpanOf(string id) => FindAll<RadioButton>(_funBody).First(r => r.GroupName == "GameSpan" && (string)r.Tag == id);
        StackBars Chart() => FindAll<StackBars>(_funBody).First();
        RenderFun();
        FunPage.UpdateLayout();
        var colours = new Dictionary<string, List<string>>();
        foreach (var id in GameStats.Spans)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            if (SpanOf(id).IsChecked != true) SpanOf(id).IsChecked = true;
            FunPage.UpdateLayout();
            long took = watch.ElapsedMilliseconds;
            await Task.Delay(500);
            Snap(folder, "stats-" + id);
            var (from, to) = StatDays;
            var s = StatSum("");
            long sure = _games.Games.Sum(g => g.Days.Where(d => string.CompareOrdinal(d.Key, GameShelf.KeyOf(from)) >= 0 && string.CompareOrdinal(d.Key, GameShelf.KeyOf(to)) <= 0).Sum(d => (long)d.Value));
            foreach (var g in s.Games.Take(5)) (colours.TryGetValue(g.Game.Name, out var had) ? had : colours[g.Game.Name] = []).Add(((System.Windows.Media.SolidColorBrush)StatInk(g.Game.Id)).Color.ToString());
            check($"{id}: {DaysWords(from, to, today)}, {DayUsage.Spell(s.Seconds)}, {s.Games.Count} games, {s.Columns.Count} columns by the {s.Step}, there in {took} ms", s.Seconds == sure && s.Columns.Sum(c => c.Seconds) == sure && s.Games.Sum(g => g.Seconds) == sure && Chart().Columns.Count == s.Columns.Count && Chart().Columns.Count <= 31);
        }
        check($"a game that stays among the first five keeps its colour ({string.Join("; ", colours.Where(c => c.Value.Count > 1).Select(c => c.Key + " " + string.Join(" ", c.Value.Distinct())))})", colours.Values.All(c => c.Zip(c.Skip(1)).All(p => p.First == p.Second) || c.Count < GameStats.Spans.Length) && _statInks.Values.Distinct().Count() == _statInks.Count);

        // ---- under the pointer
        SpanOf("month").IsChecked = true;
        await Task.Delay(400);
        var chart = Chart();
        int full = chart.Columns.FindIndex(c => c.Parts.Count(p => p.Value > 0) >= 3);
        chart.Light(full);
        await Task.Delay(300);
        Snap(folder, "stats-tip");
        check($"column {full} tells of itself ({chart.Columns[full].Title}: {string.Join(", ", chart.Columns[full].Parts.Where(p => p.Value > 0).Select(p => p.Name))})", chart.Over == full);
        chart.Light(-1);
        check($"the scale is of round times ({chart.Ticks.Step / 3600:0.##} h up to {chart.Ticks.Top / 3600:0.##} h)", chart.Ticks.Top >= chart.Columns.Max(c => c.All) && chart.Ticks.Top / chart.Ticks.Step <= 3);

        // ---- earlier, and back
        var now = StatDays;
        Press(FindAll<Button>(_funBody).First(b => b.ToolTip as string == L.T("Раньше")));
        await Task.Delay(200);
        check($"a month earlier: {DaysWords(StatDays.From, StatDays.To, today)}, right before {DaysWords(now.From, now.To, today)}", StatDays.To == now.From.AddDays(-1));
        Press(FindAll<Button>(_funBody).First(b => b.ToolTip as string == L.T("Позже")));
        check("and back", StatDays == now);

        // ---- a click on a week of the chart, days picked by hand
        SpanOf("quarter").IsChecked = true;
        await Task.Delay(300);
        var week = StatSum("").Columns[5];
        Chart().Light(5);
        Chart().RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
        await Task.Delay(500);
        Snap(folder, "stats-into");
        check($"a click on a week goes into it ({DaysWords(StatDays.From, StatDays.To, today)})", _settings.GameSpan == "own" && StatDays == (week.From, week.To) && SpanOf("own").IsChecked == true);
        check("the months are out of the way till they are asked for", !FindAll<RangePicker>(_funBody).First().IsVisible);
        Press(FindAll<Button>(_funBody).First(x => (x.Content as TextBlock)?.Text == L.T("Другие даты")));
        await Task.Delay(200);
        var picker = FindAll<RangePicker>(_funBody).First();
        DateTime a = today.AddDays(-40), b = today.AddDays(-12);
        picker.Click(b);
        await Task.Delay(300);
        Snap(folder, "stats-pick");
        check("one end chosen: the months wait for the other", picker.IsVisible && StatDays == (b, b));
        picker.Click(a);
        await Task.Delay(500);
        Snap(folder, "stats-own");
        check("both chosen: the months go, the chart is there", !picker.IsVisible);
        check($"two clicks, the last day first: {DaysWords(StatDays.From, StatDays.To, today)}", StatDays == (a, b) && StatSum("").Days == 29);
        picker.Click(today.AddDays(3));
        check("a day that hasn't come can't be picked", StatDays == (a, b));
        Press(FindAll<Button>(_funBody).First(x => x.Content as string == L.T("Всё время")));
        await Task.Delay(300);
        check($"all of it: {DaysWords(StatDays.From, StatDays.To, today)}, {DayUsage.Spell(StatSum("").Seconds)}, by the {StatSum("").Step}", StatSum("").Seconds == whole);
        Snap(folder, "stats-all");

        // ---- one game alone
        SpanOf("year").IsChecked = true;
        await Task.Delay(300);
        var best = StatSum("").Games[0].Game;
        GoFun(StatsView + ":" + best.Id);
        await Task.Delay(700);
        Snap(folder, "stats-one");
        check($"one game alone: {best.Name}, {DayUsage.Spell(StatSum(best.Id).Seconds)}", StatSum(best.Id).Games.Count == 1 && FindAll<StackBars>(_funBody).Any());
        Press(_funBack!);
        check("back from it to all of them", _funView == StatsView);

        // ---- the table and the picture
        var kept = StatsFolder;
        StatsFolder = Path.Combine(home, "tables");
        _settings.GameSpan = "month"; RenderFun();
        var file = SaveStatsTable("");
        var lines = file == null ? [] : File.ReadAllLines(file);
        check($"the table: {lines.Length} lines, begins with {(lines.Length > 0 ? lines[0] : "")}", file != null && lines.Length == StatSum("").Days + 2 && File.ReadAllBytes(file)[0] == 0xEF);
        StatsFolder = kept;
        Press(FindAll<Button>(_funEnd).First(x => x.Content as string == L.T("Картинкой")));
        for (int i = 0; i < 80 && _shared == null; i++) await Task.Delay(50);
        await Task.Delay(900);
        Snap(folder, "stats-share");
        if (_shared is var (picture, _)) File.WriteAllBytes(Path.Combine(folder, "stats-picture.png"), SharePicture.Png(picture));
        check("a picture of the span", _shared != null && IsShare(_funView) && _settings.Share.Games == "period");
        Press(_funBack!);
        await Task.Delay(300);
        check("back from the picture to the statistics", _funView == StatsView);

        // as it was
        TabHome.IsChecked = true;
        _games = new GameShelf(Path.Combine(home, "none.json"));
        _funView = ""; _settings.GameSpan = "week"; _settings.Share.Games = "all"; _shared = null;
        await Task.Delay(300);
    }
}
#endif
