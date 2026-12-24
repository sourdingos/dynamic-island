using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// Own: days from one to another, picked with the mouse on two months side by side: a click on the first one, a click on the last (or
/// the other way round); one click alone is one day. Days that haven't come yet can't be picked, days with something on them have a dot.
/// </summary>
public sealed class RangePicker : StackPanel
{
    private const double DaySize = 31;
    private readonly UniformGrid[] _days = [new() { Columns = 7 }, new() { Columns = 7 }];
    private readonly UniformGrid[] _names = [new() { Rows = 1 }, new() { Rows = 1 }];
    private readonly TextBlock[] _titles = [new(), new()];
    private readonly Button _back, _next;
    private DateTime _right;            // the month on the right
    private DateTime? _first, _over;    // clicked, waiting for the other end; the day under the pointer meanwhile

    public DateTime From { get; private set; } = DateTime.Today;
    public DateTime To { get; private set; } = DateTime.Today;
    /// <summary>The last day there is.</summary>
    public DateTime Last { get; set; } = DateTime.Today;
    /// <summary>Is there something on this day?</summary>
    public Func<DateTime, bool>? Busy { get; set; }

    /// <summary>The user has chosen: one day so far, or (true) both ends.</summary>
    public event Action<DateTime, DateTime, bool>? Changed;

    public RangePicker()
    {
        Orientation = Orientation.Horizontal;
        _back = Arrow("\uE76B", L.T("Предыдущий месяц"), -1);
        _next = Arrow("\uE76C", L.T("Следующий месяц"), 1);
        for (int i = 0; i < 2; i++)
        {
            _titles[i].FontSize = 13; _titles[i].FontWeight = FontWeights.SemiBold;
            _titles[i].HorizontalAlignment = HorizontalAlignment.Center; _titles[i].VerticalAlignment = VerticalAlignment.Center;
            _titles[i].SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            var arrow = i == 0 ? _back : _next;
            arrow.HorizontalAlignment = i == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            Children.Add(new StackPanel { Width = DaySize * 7, Margin = new Thickness(i == 0 ? 0 : 26, 0, 0, 0), Children = { new Grid { Height = 28, Margin = new Thickness(0, 0, 0, 4), Children = { _titles[i], arrow } }, _names[i], _days[i] } });
        }
        MouseWheel += (_, e) => { e.Handled = true; Page(e.Delta < 0 ? 1 : -1); };
        MouseLeave += (_, _) => { if (_first == null || _over == null) return; _over = null; Render(); };
        Set(DateTime.Today.AddDays(-6), DateTime.Today);
    }

    /// <summary>Shown as chosen, without a word of it.</summary>
    public void Set(DateTime from, DateTime to)
    {
        (From, To) = from <= to ? (from.Date, to.Date) : (to.Date, from.Date);
        _first = null;
        _right = new DateTime(To.Year, To.Month, 1);
        Render();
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
        var to = _right.AddMonths(by);
        if (to > new DateTime(Last.Year, Last.Month, 1) || to.Year < 2000) return;
        _right = to;
        Render();
    }

    internal void Click(DateTime day)
    {
        if (day > Last) return;
        bool both = _first != null;
        if (_first is { } first) { (From, To) = first <= day ? (first, day) : (day, first); _first = _over = null; }
        else { (From, To) = (day, day); _first = day; }
        Render();
        Changed?.Invoke(From, To, both);
    }

    public void Render()
    {
        var today = DateTime.Today;
        _next.IsEnabled = _right < new DateTime(Last.Year, Last.Month, 1);
        _next.Opacity = _next.IsEnabled ? 1 : 0.3;
        var (from, to) = _first is { } f && _over is { } o ? f <= o ? (f, o) : (o, f) : (From, To);
        int monday = Loc.Culture.DateTimeFormat.FirstDayOfWeek == DayOfWeek.Sunday ? 0 : 1;
        for (int side = 0; side < 2; side++)
        {
            var month = _right.AddMonths(side - 1);
            var name = month.ToString("MMMM yyyy", Loc.Culture);
            _titles[side].Text = char.ToUpper(name[0], Loc.Culture) + name[1..];
            var grid = _days[side];
            grid.Children.Clear();
            _names[side].Children.Clear();
            for (int d = 0; d < 7; d++)
            {
                var t = new TextBlock { Text = Loc.Culture.DateTimeFormat.GetShortestDayName((DayOfWeek)((d + monday) % 7)), FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 3) };
                t.SetResourceReference(TextBlock.ForegroundProperty, "Fg3");
                _names[side].Children.Add(t);
            }
            int lead = ((int)month.DayOfWeek - monday + 7) % 7, days = DateTime.DaysInMonth(month.Year, month.Month);
            for (int i = 0; i < 42; i++)
            {
                int n = i - lead + 1;
                if (n < 1 || n > days) { grid.Children.Add(new Border { Height = DaySize - 2 }); continue; }   // six rows always: turned over, the months don't jump
                var day = month.AddDays(n - 1);
                grid.Children.Add(DayOf(day, day >= from && day <= to, day == from, day == to, day == today));
            }
        }
    }

    private FrameworkElement DayOf(DateTime day, bool inside, bool first, bool last, bool today)
    {
        bool can = day <= Last;
        var number = new TextBlock { Text = day.Day.ToString(Loc.Culture), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontWeight = today || first || last ? FontWeights.SemiBold : FontWeights.Normal };
        if (first || last) number.Foreground = Brushes.White; else number.SetResourceReference(TextBlock.ForegroundProperty, can ? "Fg" : "Fg3");
        if (!can) number.Opacity = 0.45;
        var cell = new Grid { Height = DaySize - 3, Margin = new Thickness(0, 1, 0, 0), Background = Brushes.Transparent, Cursor = can ? Cursors.Hand : null };
        if (inside)
        {
            // one band from the first to the last, round at its ends
            var band = new Border { CornerRadius = new CornerRadius(first ? 14 : 0, last ? 14 : 0, last ? 14 : 0, first ? 14 : 0), Opacity = 0.28 };
            band.SetResourceReference(Border.BackgroundProperty, "AccentBlue");
            cell.Children.Add(band);
        }
        if (first || last)
        {
            var end = new Border { Width = DaySize - 3, Height = DaySize - 3, CornerRadius = new CornerRadius((DaySize - 3) / 2) };
            end.SetResourceReference(Border.BackgroundProperty, "AccentBlue");
            cell.Children.Add(end);
        }
        cell.Children.Add(number);
        if (can && Busy?.Invoke(day) == true)
        {
            var dot = new System.Windows.Shapes.Ellipse { Width = 3.5, Height = 3.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 2) };
            if (first || last) dot.Fill = Brushes.White; else dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Accent");
            cell.Children.Add(dot);
        }
        AutomationProperties.SetName(cell, day.ToString("d MMMM yyyy", Loc.Culture));
        cell.Tag = day;
        if (!can) return cell;
        cell.MouseLeftButtonUp += (_, e) => { e.Handled = true; Click(day); };
        cell.MouseEnter += (_, _) => { if (_first == null || _over == day) return; _over = day; Dispatcher.BeginInvoke(Render, System.Windows.Threading.DispatcherPriority.Input); };
        return cell;
    }
}
