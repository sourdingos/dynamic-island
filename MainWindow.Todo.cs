using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: the to-do list. Every thing keeps the day it was written down; what is ticked is struck out till the day is over and
/// then goes into the history by itself, with the time it was done. A new one is typed right on the widget ("+"); opened, it
/// has the list and the history, a day after a day, and anything can be brought back from there.
/// </summary>
public partial class MainWindow
{
    private static readonly List<WidgetTodo> DemoTodos =
    [
        new() { Text = L.T("Отправить отчёт"), Created = DateTime.Now.AddDays(-1) }, new() { Text = L.T("Купить подарок"), Created = DateTime.Now.AddDays(-3) },
        new() { Text = L.T("Записаться к врачу"), Done = true, Created = DateTime.Now.AddDays(-1), DoneAt = DateTime.Now }, new() { Text = L.T("Полить цветы"), Created = DateTime.Now },
    ];

    private List<WidgetTodo> Todos => Settings.ReadOnly && _settings.WidgetTodos.Count == 0 ? DemoTodos : _settings.WidgetTodos;

    /// <summary>The day the list was last tidied for: what was done before it has left the list.</summary>
    private DateTime _todoDay;

    /// <summary>At the start and when a new day begins.</summary>
    private void TidyTodos(DateTime now)
    {
        if (_todoDay == now.Date) return;
        _todoDay = now.Date;
        if (!Settings.ReadOnly && TodoStore.Tidy(_settings.WidgetTodos, now)) _settings.Save();
    }

    /// <summary>What shows the list shows it as it is now.</summary>
    private void TodosChanged(bool save = true)
    {
        if (save) _settings.Save();
        TickWidgets();
        if (HomePage.IsVisible) TickHome();
    }

    private void AddTodo(string text)
    {
        if (text.Trim().Length == 0) return;
        _settings.WidgetTodos.Insert(0, TodoStore.New(text, DateTime.Now));
        TodosChanged();
    }

    /// <summary>
    /// A text field on a widget. On the island the keyboard comes by itself; a desktop widget is a window that never takes
    /// it, so it is lifted for as long as something is typed. Returns: start typing.
    /// </summary>
    private Action TypingOn(FrameworkElement body, Control box, Action? ended = null, Panel? under = null)
    {
        DesktopWidgetWindow? Host() => Window.GetWindow(body) as DesktopWidgetWindow;
        // its menu, and what is asked for under it, are part of the typing
        bool Still() => box.IsKeyboardFocusWithin || box.ContextMenu is { IsOpen: true } || under is { IsKeyboardFocusWithin: true };
        bool on = false;
        void Start()
        {
            if (_widgetsEditing) return;
            on = true;
            if (Host() is { } h) h.Raised = true; else Activate();
            Dispatcher.BeginInvoke(() => { box.Focus(); Keyboard.Focus(box); }, DispatcherPriority.Input);
        }
        void End()
        {
            if (!on) return;
            on = false;
            if (Host() is { } h && !_openWidgets.ContainsKey(h.Id)) h.Raised = false;
            Keyboard.ClearFocus();
            ended?.Invoke();
        }
        box.PreviewMouseLeftButtonDown += (_, _) => { if (!on) Start(); };
        box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && on) { e.Handled = true; End(); } };
        bool hooked = false;
        body.Loaded += (_, _) =>
        {
            if (hooked || Host() is not { } h) return;
            hooked = true;
            h.Deactivated += (_, _) => { if (!Still()) End(); };
        };
        box.LostKeyboardFocus += (_, _) => { if (Host() == null) Dispatcher.BeginInvoke(() => { if (!Still()) End(); }, DispatcherPriority.Background); };
        return Start;
    }

    private Action TodoWidget(Grid body, bool compact) => compact ? TodoCard(body) : TodoOpened(body);

    /// <summary>The round tick box of one thing.</summary>
    private Border TodoDot(WidgetTodo item, Brush accent, double size, Action<bool> changed) => TickBox(item.Text, accent, size, () => item.Done, () =>
    {
        if (Settings.ReadOnly && !_settings.WidgetTodos.Contains(item)) item.Done = !item.Done;   // the made-up list has no history
        else TodoStore.Tick(item, !item.Done, DateTime.Now);
        changed(item.Done);
        // the list sorts itself again once the little jump is over
        Dispatcher.BeginInvoke(() => TodosChanged(), DispatcherPriority.Background);
    });

    /// <summary>A round box to tick; press: what a click does, ticked: what it shows then.</summary>
    private Border TickBox(string name, Brush accent, double size, Func<bool> ticked, Action press)
    {
        var tick = Glyph("\uE73E", size / 2, Brushes.White);
        tick.HorizontalAlignment = HorizontalAlignment.Center;
        var dot = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), BorderThickness = new Thickness(1.6), BorderBrush = accent, Child = tick, Cursor = Cursors.Hand,
            Margin = new Thickness(0, 0, size / 2, 0), VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = new Point(0.5, 0.5),
        };
        System.Windows.Automation.AutomationProperties.SetName(dot, name);
        void Show() { dot.Background = ticked() ? accent : Brushes.Transparent; tick.Visibility = ticked() ? Visibility.Visible : Visibility.Collapsed; }
        Show();
        dot.MouseLeftButtonDown += (_, e) => { if (!_widgetsEditing) e.Handled = true; };
        dot.MouseLeftButtonUp += (_, e) =>
        {
            if (_widgetsEditing) return;
            e.Handled = true;
            press();
            Show();
            if (!Motion.Reduced)
            {
                var s = new ScaleTransform(1, 1); dot.RenderTransform = s;
                var a = new DoubleAnimation(1.35, 1, TimeSpan.FromMilliseconds(380)) { EasingFunction = new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut } };
                s.BeginAnimation(ScaleTransform.ScaleXProperty, a); s.BeginAnimation(ScaleTransform.ScaleYProperty, a);
            }
        };
        return dot;
    }

    private static void Strike(TextBlock text, bool done)
    {
        text.TextDecorations = done ? TextDecorations.Strikethrough : null;
        text.Opacity = done ? 0.5 : 1;
    }

    /// <summary>"вчера", or for a done one the time it was done.</summary>
    private static string TodoDate(WidgetTodo t, DateTime now) =>
        t.Done ? t.DoneAt?.ToString("HH:mm") ?? "" : t.Created is { } c ? TodoStore.Day(c, now) : "";

    private static string? TodoTip(WidgetTodo t) =>
        t.Created is { } c ? t.Text + "\n" + L.F("Записано {0}", c.ToString("d MMMM, HH:mm", Loc.Culture)) + (t.DoneAt is { } d ? "\n" + L.F("Сделано {0}", d.ToString("d MMMM, HH:mm", Loc.Culture)) : "") : t.Text;

    // ---------------------------------------------------------------- the widget

    private Action TodoCard(Grid body)
    {
        var accent = Acc(0x30, 0xD1, 0x58);
        bool small = _buildSize == WidgetSize.Small, many = _buildBig || _buildShape == WidgetSize.Tall, narrow = small || _buildShape == WidgetSize.Tall;
        int room = MoreRows(many ? 9 : small ? 3 : 4, 23);

        var (box, input) = Field(L.T("Новое дело"), 13);
        box.Padding = new Thickness(10, 4, 10, 4);
        box.Margin = new Thickness(0, 6, 0, 0);
        box.Visibility = Visibility.Collapsed;
        var type = TypingOn(body, input, ended: () => { if (input.Text.Trim().Length > 0) AddTodo(input.Text); input.Text = ""; box.Visibility = Visibility.Collapsed; TickWidgets(); });
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; AddTodo(input.Text); input.Text = ""; } };   // and the next one

        var head = new DockPanel();
        var add = WKey(Glyph("\uE710", 10, accent), null, null, () => { box.Visibility = Visibility.Visible; type(); }, 24, 24, 12, name: L.T("Новое дело"));
        add.Margin = new Thickness(8, -3, -2, 0); add.VerticalAlignment = VerticalAlignment.Top;
        var left = W("", 22, FontWeights.Light, accent, big: true); left.Margin = new Thickness(0, -6, 0, 0);
        DockPanel.SetDock(add, Dock.Right); DockPanel.SetDock(left, Dock.Right);
        head.Children.Add(add); head.Children.Add(left); head.Children.Add(Caption("\uE762", narrow ? L.T("Дела") : L.T("Список дел"), accent));
        var list = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        body.Children.Add(new StackPanel { Children = { head, box, list } });

        string last = "-";
        return () =>
        {
            input.IsHitTestVisible = !_widgetsEditing;
            var now = DateTime.Now;
            var items = Todos;
            bool typing = box.Visibility == Visibility.Visible;
            var key = now.Date.Ticks + "|" + typing + "|" + string.Join("|", items.Select(t => t.Text + t.Done));
            if (key == last) return;
            last = key;
            left.Text = items.Count(t => !t.Done).ToString();
            list.Children.Clear();
            if (items.Count == 0 && !typing) { var none = W(L.T("Нажмите +, чтобы добавить"), 13, null, Dim); none.TextWrapping = TextWrapping.Wrap; list.Children.Add(none); }
            foreach (var item in items.OrderBy(t => t.Done).Take(room - (typing ? 1 : 0)).ToList())
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5), Background = Brushes.Transparent, ToolTip = TodoTip(item) };
                var text = W(item.Text, 13); text.VerticalAlignment = VerticalAlignment.Center;
                Strike(text, item.Done);
                var dot = TodoDot(item, accent, 18, done => Strike(text, done));
                row.Children.Add(dot);
                if (!narrow)
                {
                    var when = W(TodoDate(item, now), 11, null, Dim); when.Margin = new Thickness(8, 0, 0, 0); when.VerticalAlignment = VerticalAlignment.Center;
                    DockPanel.SetDock(when, Dock.Right);
                    row.Children.Add(when);
                }
                row.Children.Add(text);
                list.Children.Add(row);
            }
        };
    }

    // ---------------------------------------------------------------- opened: the list and the history

    private Action TodoOpened(Grid body)
    {
        var accent = Acc(0x30, 0xD1, 0x58);
        bool history = false;
        var chips = new StackPanel { Orientation = Orientation.Horizontal };
        var (box, input) = Field(L.T("Новое дело — Enter, чтобы добавить"));
        box.Margin = new Thickness(0, 12, 0, 0);
        TypingOn(body, input);
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; AddTodo(input.Text); input.Text = ""; } };
        var list = new StackPanel();
        var scroll = new ClipScroll { Child = list, Margin = new Thickness(-6, 12, -6, 0), VerticalAlignment = VerticalAlignment.Top };
        var foot = new Grid { Height = 30, Margin = new Thickness(0, 10, 0, 0) };
        var root = new Grid();
        foreach (var h in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) root.RowDefinitions.Add(new RowDefinition { Height = h });
        Grid.SetRow(box, 1); Grid.SetRow(scroll, 2); Grid.SetRow(foot, 3);
        root.Children.Add(chips); root.Children.Add(box); root.Children.Add(scroll); root.Children.Add(foot);
        body.Children.Add(root);

        string last = "-";
        bool sure = false;
        Action refresh = () => { };

        TextBlock Quiet(string text) { var t = W(text, 11.5, null, Dim); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(10, 0, 0, 0); return t; }

        Border Line(UIElement first, TextBlock text, string when, string? tip, params (string Glyph, string Name, Action Do)[] ways)
        {
            var row = new DockPanel();
            row.Children.Add(first);
            var keys = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            foreach (var (glyph, name, act) in ways) keys.Children.Add(WKey(Glyph(glyph, 10, Dim), Brushes.Transparent, null, act, 26, 24, name: name));
            var said = Quiet(when);
            var right = new Grid { Children = { said, keys } };
            DockPanel.SetDock(right, Dock.Right);
            row.Children.Add(right);
            text.TextWrapping = TextWrapping.Wrap; text.TextTrimming = TextTrimming.CharacterEllipsis; text.MaxHeight = 38; text.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(text);
            var line = new Border { Child = row, Background = Brushes.Transparent, CornerRadius = new CornerRadius(10), Padding = new Thickness(6, 5, 4, 5), MinHeight = 34, ToolTip = tip };
            line.MouseEnter += (_, _) => { line.SetResourceReference(Border.BackgroundProperty, "WFill"); keys.Visibility = Visibility.Visible; said.Visibility = Visibility.Hidden; };
            line.MouseLeave += (_, _) => { line.Background = Brushes.Transparent; keys.Visibility = Visibility.Collapsed; said.Visibility = Visibility.Visible; };
            return line;
        }

        void Chips()
        {
            chips.Children.Clear();
            foreach (var (label, on) in new[] { (L.T("Дела"), !history), (L.T("История"), history) })
            {
                bool to = label == L.T("История");
                var word = new TextBlock { Text = label, FontSize = 12.5, FontWeight = FontWeights.SemiBold };
                if (on) word.Foreground = Brushes.White; else word.SetResourceReference(TextBlock.ForegroundProperty, "WFg");
                var chip = new Border { CornerRadius = new CornerRadius(13), Padding = new Thickness(13, 5, 13, 6), Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand, Child = word };
                if (on) chip.Background = accent; else chip.SetResourceReference(Border.BackgroundProperty, "WFill");
                System.Windows.Automation.AutomationProperties.SetName(chip, label);
                chip.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (history == to) return; history = to; sure = false; last = "-"; scroll.ScrollTo(0, now: true); refresh(); };
                chips.Children.Add(chip);
            }
        }

        void Foot(string text, Action act)
        {
            var p = Pill(text, act, null, double.NaN, 30);
            p.Padding = new Thickness(14, 0, 14, 0); p.HorizontalAlignment = HorizontalAlignment.Left;
            foot.Children.Add(p);
        }

        refresh = () =>
        {
            var now = DateTime.Now;
            var key = now.Date.Ticks + "|" + history + sure + "|" + (history ? TodoStore.History.Count + "|" + TodoStore.History.FirstOrDefault()?.Done.Ticks : string.Join("|", Todos.Select(t => t.Text + t.Done)));
            if (key == last) return;
            last = key;
            Chips();
            box.Visibility = history ? Visibility.Collapsed : Visibility.Visible;
            list.Children.Clear();
            foot.Children.Clear();
            if (history) ShowHistory(now); else ShowList(now);
        };

        void ShowList(DateTime now)
        {
            var items = Todos;
            if (items.Count == 0) { var none = W(L.T("Пока пусто"), 13, null, Dim); none.Margin = new Thickness(6, 0, 0, 0); list.Children.Add(none); }
            foreach (var item in items.OrderBy(t => t.Done).ToList())
            {
                var text = W(item.Text, 14);
                Strike(text, item.Done);
                list.Children.Add(Line(TodoDot(item, accent, 18, done => Strike(text, done)), text, TodoDate(item, now), TodoTip(item),
                    ("\uE711", L.T("Удалить"), () => { _settings.WidgetTodos.Remove(item); TodosChanged(); })));
            }
            if (items.Any(t => t.Done)) Foot(L.T("Убрать сделанные"), () => { _settings.WidgetTodos.RemoveAll(t => t.Done); TodosChanged(); });
        }

        void ShowHistory(DateTime now)
        {
            var done = TodoStore.History;
            if (done.Count == 0) { var none = W(L.T("Здесь появится то, что вы отметите сделанным"), 13, null, Dim); none.TextWrapping = TextWrapping.Wrap; none.Margin = new Thickness(6, 0, 6, 0); list.Children.Add(none); }
            foreach (var day in done.Take(300).GroupBy(d => d.Done.Date))
            {
                var name = day.Key == now.Date ? L.T("Сегодня") : day.Key == now.Date.AddDays(-1) ? L.T("Вчера") : day.Key.ToString(day.Key.Year == now.Year ? "d MMMM, dddd" : "d MMMM yyyy", Loc.Culture);
                var said = W(name, 11.5, FontWeights.SemiBold, accent);
                said.Margin = new Thickness(6, list.Children.Count > 0 ? 10 : 0, 0, 3);
                list.Children.Add(said);
                foreach (var one in day)
                {
                    var item = one;
                    var tick = Glyph("\uE73E", 11, accent); tick.Margin = new Thickness(3, 0, 12, 0);
                    list.Children.Add(Line(tick, W(item.Text, 14), item.Done.ToString("HH:mm"),
                        item.Text + (item.Created is { } c ? "\n" + L.F("Записано {0}", c.ToString("d MMMM, HH:mm", Loc.Culture)) : ""),
                        ("\uE7A7", L.T("Вернуть в дела"), () => { TodoStore.Return(item, _settings.WidgetTodos); TodosChanged(); }),
                        ("\uE711", L.T("Удалить из истории"), () => { TodoStore.Remove(item); TodosChanged(save: false); })));
                }
            }
            if (done.Count > 0) Foot(sure ? L.F("Точно удалить всё ({0})?", done.Count) : L.T("Очистить историю"), () => { if (sure) TodoStore.Clear(); sure = !sure; last = "-"; refresh(); });
        }
        return refresh;
    }
}
