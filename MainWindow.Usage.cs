using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// «Итоги дня»: the tab with the time spent in each program, hour by hour, and the day's counters. The time is
/// booked once a second while someone is at the computer (<see cref="DayUsage"/>, <see cref="ForegroundApp"/>).
/// </summary>
public partial class MainWindow
{
    /// <summary>No mouse and no keyboard for this long: nobody is at the computer (a full-screen film still counts).</summary>
    private const double AwaySeconds = 180;
    private const int DayRows = 7;   // with "the others" the list is as tall as the numbers beside it

    private DayUsage? _usage;
    private DayUsage Usage => _usage ??= new DayUsage(DayUsage.DefaultFile);

    private DateTime _usageAt = DateTime.Now;
    private double _quietRest;
    private string _songBooked = "", _songHeard = "";
    private double _songHeardFor;
    /// <summary>How many days back the page looks: 0 is today.</summary>
    private int _dayBack;

    private bool CountsUsage => _settings.TrackUsage && !Settings.ReadOnly && !IsToolRun && !_liveDemo && _demoMedia == null;

    /// <summary>Every second (from SlowTick).</summary>
    private void WatchUsage()
    {
        var now = DateTime.Now;
        double passed = (now - _usageAt).TotalSeconds;
        _usageAt = now;
        if (!CountsUsage) return;

        // more than a few seconds between two ticks: the PC slept or the clock was moved, that time is nobody's
        if (passed is > 0 and < 5)
        {
            bool here = _fullscreenFront || Native.IdleSeconds() < AwaySeconds;
            if (here && ForegroundApp.Current() is { } app) Usage.Add(now, app.Key, passed, app.Name, app.Path);

            if (FocusMode.IsOn)
            {
                _quietRest += passed;
                if ((int)_quietRest is > 0 and var whole) { Usage.AddQuiet(now, whole); _quietRest -= whole; }
            }
            HearSong(now, passed);
        }
        if (_slowCount % 60 == 0) Usage.Save();
        if (_slowCount % 10 == 0 && _mode == Mode.Expanded && TabDay.IsChecked == true && _dayBack == 0) RenderDay();
    }

    /// <summary>A song counts after half a minute of playing, once in a row: a skipped one was not listened to.</summary>
    private void HearSong(DateTime now, double passed)
    {
        if (_lastMedia is not { IsPlaying: true } m || m.Title.Length + m.Artist.Length == 0) return;
        var song = m.Artist + "\n" + m.Title;
        if (song != _songHeard) { _songHeard = song; _songHeardFor = 0; }
        _songHeardFor += passed;
        if (_songHeardFor < 30 || _songBooked == song) return;
        _songBooked = song;
        Usage.AddTrack(now);
    }

    private void CountShot() { if (CountsUsage) Usage.AddShot(DateTime.Now); }
    private void CountTimer() { if (CountsUsage) Usage.AddTimer(DateTime.Now); }

    // ================================================================ the page

    private void RenderDay()
    {
        var today = DateTime.Today;
        int oldest = Usage.Oldest is { } first ? Math.Max(0, (today - first).Days) : 0;
        _dayBack = Math.Clamp(_dayBack, 0, oldest);
        var date = today.AddDays(-_dayBack);
        var day = Usage.Of(date);

        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(258) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var left = new StackPanel { Children = { DaySummary(date, day, oldest), DayCounters(day) } };
        columns.Children.Add(left);
        var apps = DayPrograms(date);
        Grid.SetColumn(apps, 1);
        columns.Children.Add(apps);

        DayPage.Children.Clear();
        DayPage.Children.Add(columns);
        DayPage.Children.Add(DayFooter());
        Remeasure();
    }

    private static string DayTitle(DateTime date) =>
        date == DateTime.Today ? L.T("Сегодня")
        : date == DateTime.Today.AddDays(-1) ? L.T("Вчера")
        : date.ToString("ddd, d MMMM", Loc.Culture);

    private Border DaySummary(DateTime date, DayUsage.Day day, int oldest)
    {
        Button Arrow(string glyph, string tip, bool on, int step)
        {
            var b = new Button { Style = (Style)FindResource("IconButton"), Content = glyph, Width = 24, Height = 24, FontSize = 10, ToolTip = tip, IsEnabled = on, Opacity = on ? 1 : 0.3 };
            b.Click += (_, _) => { _dayBack += step; RenderDay(); };
            return b;
        }
        var arrows = new StackPanel { Orientation = Orientation.Horizontal, Children =
        {
            Arrow("\uE76B", L.T("Предыдущий день"), _dayBack < oldest, +1),
            Arrow("\uE76C", L.T("Следующий день"), _dayBack > 0, -1),
        } };
        DockPanel.SetDock(arrows, Dock.Right);
        var head = new DockPanel { Height = 24, Children = { arrows, new TextBlock { Style = (Style)FindResource("Caption"), Text = DayTitle(date), VerticalAlignment = VerticalAlignment.Center } } };

        var total = new TextBlock { Text = DayUsage.Spell(day.Total()), FontSize = 26, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)FindResource("DisplayFont"), Margin = new Thickness(0, 6, 0, 0) };
        total.SetResourceReference(TextBlock.ForegroundProperty, "Fg");

        return new Border
        {
            Style = (Style)FindResource("Tile"),
            Child = new StackPanel { Children = { head, total, new TextBlock { Style = (Style)FindResource("Muted"), Text = UsualDay(date) }, HourBars(day) } },
        };
    }

    /// <summary>"Обычно 5 ч 20 мин": the average of the week before that day, once there are two days to speak of.</summary>
    private string UsualDay(DateTime date)
    {
        var week = Enumerable.Range(1, 7).Select(n => Usage.Of(date.AddDays(-n)).Total()).Where(s => s >= 60).ToList();
        return week.Count >= 2 ? L.F("Обычно {0} в день", DayUsage.Spell((int)week.Average())) : L.T("за компьютером");
    }

    private StackPanel HourBars(DayUsage.Day day)
    {
        const double height = 52;
        var bars = new Grid { Height = height, Margin = new Thickness(0, 12, 0, 0) };
        for (int h = 0; h < 24; h++)
        {
            bars.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int seconds = day.Hours[h];
            var bar = new Border
            {
                Height = seconds > 0 ? Math.Max(4, height * seconds / 3600) : 3,
                VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(2), Margin = new Thickness(1.2, 0, 1.2, 0),
            };
            bar.SetResourceReference(Border.BackgroundProperty, seconds > 0 ? "AccentBlue" : "TrackBg");
            // the whole column answers to the mouse, not only the bar in it
            var column = new Border { Background = Brushes.Transparent, Child = bar, ToolTip = $"{h}:00–{h + 1}:00 · {(seconds > 0 ? DayUsage.Spell(seconds) : L.T("пусто"))}" };
            Grid.SetColumn(column, h);
            bars.Children.Add(column);
        }
        var marks = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        for (int i = 0; i < 4; i++)
        {
            marks.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var mark = new TextBlock { Text = (i * 6).ToString(), FontSize = 10 };
            mark.SetResourceReference(TextBlock.ForegroundProperty, "Fg3");
            Grid.SetColumn(mark, i);
            marks.Children.Add(mark);
        }
        return new StackPanel { Children = { bars, marks } };
    }

    private Border DayCounters(DayUsage.Day day)
    {
        FrameworkElement Counter(string value, string label)
        {
            var number = new TextBlock { Text = value, FontSize = 17, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)FindResource("DisplayFont") };
            number.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            return new StackPanel { Margin = new Thickness(0, 3, 0, 3), Children = { number, new TextBlock { Style = (Style)FindResource("Muted"), Text = label, FontSize = 11 } } };
        }
        return new Border
        {
            Style = (Style)FindResource("Tile"), Margin = new Thickness(0, 10, 0, 0),
            Child = new System.Windows.Controls.Primitives.UniformGrid
            {
                Columns = 2,
                Children =
                {
                    Counter(day.Tracks.ToString(), L.T("Песни")),
                    Counter(day.Shots.ToString(), L.T("Скриншоты")),
                    Counter(day.Timers.ToString(), L.T("Таймеры")),
                    Counter(day.QuietSeconds < 60 ? "0" : DayUsage.Spell(day.QuietSeconds), L.T("Без уведомлений")),
                },
            },
        };
    }

    private Border DayPrograms(DateTime date)
    {
        var rows = new StackPanel();
        rows.Children.Add(new TextBlock { Style = (Style)FindResource("Caption"), Text = L.T("Программы"), Height = 24, Padding = new Thickness(0, 3, 0, 0) });
        var (top, rest) = Usage.Ranking(date, DayRows);
        if (top.Count == 0)
            rows.Children.Add(new TextBlock
            {
                Style = (Style)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
                Text = _settings.TrackUsage ? L.T("Пока пусто. Поработайте пару минут, и здесь появятся программы и время в них.") : L.T("Счёт выключен."),
            });
        int longest = top.Count > 0 ? top[0].Seconds : 1;
        foreach (var (key, name, seconds) in top) rows.Children.Add(ProgramRow(Usage.ProgramOf(key)?.Path ?? "", name, seconds, longest));
        if (rest > 0) rows.Children.Add(ProgramRow("", L.T("Остальные"), rest, longest));
        return new Border { Style = (Style)FindResource("Tile"), Margin = new Thickness(10, 0, 0, 0), Child = rows };
    }

    private Grid ProgramRow(string path, string name, int seconds, int longest)
    {
        var row = new Grid { Margin = new Thickness(0, 5, 0, 5) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var icon = path.Length > 0 ? ShellIcons.Get(path, 32) : null;
        FrameworkElement face;
        if (icon != null) face = new Image { Source = icon, Width = 22, Height = 22 };
        else
        {
            var letter = new TextBlock { Text = path.Length > 0 && name.Length > 0 ? name[..1].ToUpper(Loc.Culture) : "…", FontSize = 11, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            letter.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
            var disc = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(7), Child = letter };
            disc.SetResourceReference(Border.BackgroundProperty, "ChipBg");
            face = disc;
        }
        face.HorizontalAlignment = HorizontalAlignment.Left;
        face.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(face);

        var time = new TextBlock { Style = (Style)FindResource("Muted"), Text = DayUsage.Spell(seconds), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(time, Dock.Right);
        var title = new TextBlock { Text = name, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0), ToolTip = name };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Fg");

        double share = Math.Clamp((double)seconds / Math.Max(1, longest), 0.01, 1);
        var track = new Grid { Height = 4, Margin = new Thickness(0, 4, 0, 0) };
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
        var under = new Border { CornerRadius = new CornerRadius(2) };
        under.SetResourceReference(Border.BackgroundProperty, "TrackBg");
        Grid.SetColumnSpan(under, 2);
        var bar = new Border { CornerRadius = new CornerRadius(2) };
        bar.SetResourceReference(Border.BackgroundProperty, path.Length > 0 ? "AccentBlue" : "Fg3");
        track.Children.Add(under);
        track.Children.Add(bar);

        var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new DockPanel { Children = { time, title } }, track } };
        Grid.SetColumn(body, 1);
        row.Children.Add(body);
        return row;
    }

    private DockPanel DayFooter()
    {
        var clear = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Очистить"), Padding = new Thickness(12, 5, 12, 5), VerticalAlignment = VerticalAlignment.Center };
        bool sure = false;
        clear.Click += (_, _) =>
        {
            if (sure) { Usage.Clear(); Usage.Save(); _dayBack = 0; RenderDay(); return; }
            // a month of numbers is not lost to one stray click: the button asks, and stops asking after a while
            sure = true;
            clear.Content = L.T("Удалить всё?");
            var back = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            back.Tick += (_, _) => { back.Stop(); sure = false; clear.Content = L.T("Очистить"); };
            back.Start();
        };
        DockPanel.SetDock(clear, Dock.Right);

        var on = new CheckBox { Style = (Style)FindResource("Switch"), Content = L.T("Считать время в программах"), IsChecked = _settings.TrackUsage, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
                                ToolTip = L.T("Записываются только названия программ и время. Данные хранятся месяц на этом компьютере и никуда не отправляются.") };
        on.Click += (_, _) => { _settings.TrackUsage = on.IsChecked == true; _settings.Save(); RenderDay(); };
        return new DockPanel { Margin = new Thickness(4, 10, 0, 0), Children = { clear, on } };
    }
}
