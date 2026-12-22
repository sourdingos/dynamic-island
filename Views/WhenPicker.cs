using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// Own: a day and a time picked with the mouse. A month (days that are over can't be picked, days with something on them
/// have a dot), the hours and minutes on drums, and a few ready times.
/// </summary>
public sealed class WhenPicker : Grid
{
    private readonly UniformGrid _days = new() { Columns = 7 };
    private readonly TextBlock _title = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
    private readonly Button _back;
    private readonly NumberWheel _h = new() { Maximum = 23 }, _m = new() { Maximum = 59, Step = 5 };
    private readonly WrapPanel _times = new() { Margin = new Thickness(0, 12, 0, 0) };
    /// <summary>What goes beside the drums (times ready to click), and under all of it (the repeat of a reminder).</summary>
    public StackPanel Ready { get; } = new() { Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    public StackPanel More { get; } = new() { Margin = new Thickness(0, 5, 0, 0) };
    private DateTime _when, _month;
    private bool _setting;

    /// <summary>The user changed it.</summary>
    public event Action<DateTime>? Changed;
    public event Action? Entered;
    /// <summary>Is there something on this day? (a dot under it)</summary>
    public Func<DateTime, bool>? Busy { get; set; }
    /// <summary>Now, for tests.</summary>
    internal Func<DateTime> Clock { get; set; } = () => DateTime.Now;

    private const double DaySize = 31;

    public WhenPicker()
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _title.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        _back = Arrow("\uE76B", L.T("Предыдущий месяц"), -1);
        var next = Arrow("\uE76C", L.T("Следующий месяц"), 1);
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(next, Dock.Right); DockPanel.SetDock(_back, Dock.Right);
        head.Children.Add(next); head.Children.Add(_back); head.Children.Add(_title);
        var month = new StackPanel { Width = DaySize * 7, Children = { head, _days } };
        // the wheel over the month turns its pages
        month.MouseWheel += (_, e) =>
        {
            if (Environment.TickCount64 - ClipScroll.LastScrolled < 350) return;
            e.Handled = true;
            Page(e.Delta < 0 ? 1 : -1);
        };
        Children.Add(month);

        foreach (var (w, name) in new[] { (_h, L.T("часы")), (_m, L.T("минуты")) })
        {
            w.Digits = 30;
            AutomationProperties.SetName(w, name);
            w.ValueChanged += (_, _) => { if (!_setting) Pick(_when.Date.AddHours(_h.Number).AddMinutes(_m.Number)); };
        }
        _m.ToolTip = L.T("Колёсико: по 5 минут, с Ctrl — по одной. Можно набрать цифрами");
        _h.ToolTip = L.T("Крутите колёсиком, тяните или наберите цифрами");
        _h.Leave += by => { if (by > 0) Keyboard.Focus(_m); };
        _m.Leave += by => { if (by < 0) Keyboard.Focus(_h); };
        var dots = new TextBlock { Text = ":", FontSize = 26, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 5, 4) };
        dots.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        var clock = new StackPanel { Orientation = Orientation.Horizontal, Children = { _h, dots, _m, Ready } };
        foreach (int hour in new[] { 9, 12, 15, 18, 21 })
        {
            var chip = new Button { Content = $"{hour}:00", Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 5, 5) };
            chip.SetResourceReference(StyleProperty, "ToolChip");
            chip.Click += (_, _) => Pick(_when.Date.AddHours(hour), now: true);
            _times.Children.Add(chip);
        }
        var right = new StackPanel { Margin = new Thickness(22, 0, 0, 0), Children = { clock, _times, More } };
        SetColumn(right, 1);
        Children.Add(right);

        KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Entered?.Invoke(); } };
        IsVisibleChanged += (_, _) => { if (IsVisible) Render(); };   // the day may have turned meanwhile
        When = NextHour(DateTime.Now);
    }

    /// <summary>The next whole hour, at least a quarter of an hour away: what the picker starts from.</summary>
    internal static DateTime NextHour(DateTime now)
    {
        var at = now.AddMinutes(15);
        return at.Date.AddHours(at.Hour + (at.Minute > 0 || at.Second > 0 ? 1 : 0));
    }

    public DateTime When
    {
        get => _when;
        set
        {
            _setting = true;
            _when = new DateTime(value.Year, value.Month, value.Day, value.Hour, value.Minute, 0);
            _month = new DateTime(_when.Year, _when.Month, 1);
            _h.Number = _when.Hour; _m.Number = _when.Minute;
            _setting = false;
            Render();
        }
    }

    /// <summary>A ready time beside the drums.</summary>
    public void AddReady(string label, Func<DateTime> when)
    {
        var chip = new Button { Content = label, Padding = new Thickness(11, 5, 11, 5), Margin = new Thickness(0, 0, 0, 5), HorizontalContentAlignment = HorizontalAlignment.Left };
        chip.SetResourceReference(StyleProperty, "ToolChip");
        chip.Click += (_, _) => Pick(when(), now: true);
        Ready.Children.Add(chip);
    }

    /// <summary>Chosen by hand; now: the drums turn to it (a day or a ready time was clicked).</summary>
    private void Pick(DateTime when, bool now = false)
    {
        if (now) When = when;
        else { _when = when; Render(); }
        Changed?.Invoke(_when);
    }

    private Button Arrow(string glyph, string name, int by)
    {
        var b = new Button { Content = glyph, Width = 28, Height = 28, FontSize = 11, ToolTip = name };
        b.SetResourceReference(StyleProperty, "IconButton");
        AutomationProperties.SetName(b, name);
        b.Click += (_, _) => Page(by);
        return b;
    }

    private void Page(int by)
    {
        var to = _month.AddMonths(by);
        var first = Clock().Date;
        if (to < new DateTime(first.Year, first.Month, 1) || to.Year > first.Year + 20) return;
        _month = to;
        Render();
    }

    /// <summary>The month again (its dots too).</summary>
    public void Render()
    {
        var today = Clock().Date;
        var name = _month.ToString("MMMM yyyy", Loc.Culture);
        _title.Text = char.ToUpper(name[0], Loc.Culture) + name[1..];
        _back.IsEnabled = _month > new DateTime(today.Year, today.Month, 1);
        _back.Opacity = _back.IsEnabled ? 1 : 0.3;
        _days.Children.Clear();
        var monday = new DateTime(2024, 1, 1);
        for (int i = 0; i < 7; i++)
        {
            var d = new TextBlock { Text = DayName(monday.AddDays(i).DayOfWeek), FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 3) };
            d.SetResourceReference(TextBlock.ForegroundProperty, "Fg3");
            _days.Children.Add(d);
        }
        for (int i = 0; i < ((int)_month.DayOfWeek + 6) % 7; i++) _days.Children.Add(new Border());
        int days = DateTime.DaysInMonth(_month.Year, _month.Month);
        for (int n = 1; n <= days; n++) _days.Children.Add(Day(_month.AddDays(n - 1), today));
        // always six weeks high: the page under it doesn't jump from month to month
        for (int i = _days.Children.Count; i < 49; i++) _days.Children.Add(new Border { Height = DaySize - 4 });
    }

    /// <summary>"пн": Windows' shortest name is one letter ("П", and Friday the same).</summary>
    internal static string DayName(DayOfWeek day)
    {
        var f = Loc.Culture.DateTimeFormat;
        string shortest = f.GetShortestDayName(day), usual = f.GetAbbreviatedDayName(day).TrimEnd('.');
        return shortest.Length < 2 && usual.Length <= 3 ? usual : shortest;
    }

    private Border Day(DateTime day, DateTime today)
    {
        bool chosen = day == _when.Date, gone = day < today;
        var text = new TextBlock { Text = day.Day.ToString(), FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (chosen || day == today) text.FontWeight = FontWeights.SemiBold;
        if (chosen) text.Foreground = Brushes.White;
        else text.SetResourceReference(TextBlock.ForegroundProperty, day == today ? "AccentBlue" : gone ? "Fg3" : "Fg");
        var inside = new Grid { Children = { text } };
        if (!gone && Busy?.Invoke(day) == true)
        {
            var dot = new System.Windows.Shapes.Ellipse { Width = 4, Height = 4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 2) };
            if (chosen) dot.Fill = Brushes.White; else dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Warm");
            inside.Children.Add(dot);
        }
        var cell = new Border { Width = DaySize - 3, Height = DaySize - 4, CornerRadius = new CornerRadius((DaySize - 4) / 2), Child = inside, Background = Brushes.Transparent, Opacity = gone ? 0.45 : 1 };
        AutomationProperties.SetName(cell, day.ToString("d MMMM", Loc.Culture));
        if (chosen) cell.SetResourceReference(Border.BackgroundProperty, "AccentBlue");
        if (gone) return cell;
        cell.Cursor = Cursors.Hand;
        if (!chosen)
        {
            cell.MouseEnter += (_, _) => cell.SetResourceReference(Border.BackgroundProperty, "ChipBg");
            cell.MouseLeave += (_, _) => cell.Background = Brushes.Transparent;
        }
        cell.MouseLeftButtonDown += (_, e) => e.Handled = true;   // not a drag of the island
        cell.MouseLeftButtonUp += (_, e) => { e.Handled = true; Pick(day + _when.TimeOfDay, now: true); };
        return cell;
    }

    /// <summary>Tests: a day clicked, a ready time clicked.</summary>
    internal void TestPick(DateTime day) => Pick(day.Date + _when.TimeOfDay, now: true);
    internal (string Month, int Shown, int Picked) TestState => (_title.Text, _days.Children.OfType<Border>().Count(b => b.Child != null), _when.Day);
}
