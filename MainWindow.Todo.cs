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
/// has the list and the history, week after week or day after day, and anything can be brought back from there. Pressed in its words, a
/// thing is written in on the spot, there and in the history, with the looks of a messenger (the right button); it can have pictures:
/// from the clipboard, a part of the screen, a file.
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
        _ = Later();
        async Task Later() { await Task.Delay(TimeSpan.FromMinutes(2)); if (!_shutDown) TidyPictures(); }   // not in the way of the start
    }

    /// <summary>What shows the list shows it as it is now.</summary>
    private void TodosChanged(bool save = true)
    {
        if (save) _settings.Save();
        TickWidgets();
        if (HomePage.IsVisible) TickHome();
    }

    private void AddTodo(string text) => AddTodo(RichText.Of(text), []);

    private void AddTodo(RichText text, List<string> pictures)
    {
        if (text.Text.Trim().Length == 0 && pictures.Count == 0) return;
        _settings.WidgetTodos.Insert(0, TodoStore.New(text, pictures, DateTime.Now));
        TodosChanged();
    }

    /// <summary>The next one as far as it is written: the list can be closed meanwhile (a part of the screen is taken, say).</summary>
    private (RichText Text, List<string> Pictures) _todoNew = (RichText.Empty, []);

    /// <summary>Pictures no thing speaks of any more go. (A while after the start, aside.) Not where the list or the history was lost once: theirs may still be wanted.</summary>
    private void TidyPictures()
    {
        if (Settings.ReadOnly || Settings.Untouchable || KeptFile.Lost(Settings.FilePath) || KeptFile.Lost(TodoStore.FilePath)) return;
        var spoken = _settings.WidgetTodos.SelectMany(t => t.Pictures).Concat(TodoStore.History.SelectMany(h => h.Pictures)).Concat(_todoNew.Pictures).ToList();
        _ = Task.Run(() => { if (PictureStore.Tidy(spoken, DateTime.Now) is > 0 and var n) Log.Write($"pictures: {n} nobody needs, gone"); });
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
        t.Created is { } c ? RichText.Of(t.Text).Bare() + "\n" + L.F("Записано {0}", c.ToString("d MMMM, HH:mm", Loc.Culture)) + (t.DoneAt is { } d ? "\n" + L.F("Сделано {0}", d.ToString("d MMMM, HH:mm", Loc.Culture)) : "") : RichText.Of(t.Text).Bare();

    /// <summary>The words of one thing, with their looks.</summary>
    private static TextBlock TodoWords(string text, string format, double size, bool done, string accent = "AccentBlue")
    {
        var t = W("", size);
        RichInlines.Fill(t, RichText.Of(text, format), accent: accent, cover: "WDim");
        if (text.Trim().Length == 0) { t.Text = L.T("Картинка"); t.Opacity = 0.6; }
        Strike(t, done);
        return t;
    }

    private static string PicturesKey(List<string> p) => p.Count == 0 ? "" : string.Join(",", p);

    // ---------------------------------------------------------------- the widget

    private Action TodoCard(Grid body)
    {
        var accent = Acc(0x30, 0xD1, 0x58);
        bool small = _buildSize == WidgetSize.Small, many = _buildBig || _buildShape == WidgetSize.Tall, narrow = small || _buildShape == WidgetSize.Tall;
        int room = MoreRows(many ? 9 : small ? 3 : 4, 23);

        var (box, input, under) = RichField(L.T("Новое дело"), 13);
        ((Border)box.Children[0]).Padding = new Thickness(10, 4, 10, 4);
        box.Margin = new Thickness(0, 6, 0, 0);
        box.Visibility = Visibility.Collapsed;
        void Add()
        {
            if (!_pictureComes.IsCompleted) return;   // a picture is on its way: the words go where it goes
            AddTodo(input.Value, []);
            input.Value = RichText.Empty;
        }
        var type = TypingOn(body, input, ended: () => { Add(); box.Visibility = Visibility.Collapsed; TickWidgets(); }, under);
        input.Entered = Add;   // and the next one
        input.Pasting = () => TakeFromClipboard(picture =>
        {
            // there is room for it where the list is open
            _todoNew = (input.Blank ? _todoNew.Text : input.Value, [.. _todoNew.Pictures, picture]);
            input.Value = RichText.Empty;
            OpenHomePart("todo");
        });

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
            var key = now.Date.Ticks + "|" + typing + "|" + string.Join("|", items.Select(t => t.Text + t.Format + t.Done + t.Pictures.Count));
            if (key == last) return;
            last = key;
            left.Text = items.Count(t => !t.Done).ToString();
            list.Children.Clear();
            if (items.Count == 0 && !typing) { var none = W(L.T("Нажмите +, чтобы добавить"), 13, null, Dim); none.TextWrapping = TextWrapping.Wrap; list.Children.Add(none); }
            foreach (var item in items.OrderBy(t => t.Done).Take(room - (typing ? 1 : 0)).ToList())
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5), Background = Brushes.Transparent, ToolTip = TodoTip(item) };
                var text = TodoWords(item.Text, item.Format, 13, item.Done); text.VerticalAlignment = VerticalAlignment.Center;
                var dot = TodoDot(item, accent, 18, done => Strike(text, done));
                row.Children.Add(dot);
                if (item.Pictures.Count > 0)
                {
                    var clip = Glyph("\uE723", 10.5, Dim); clip.Margin = new Thickness(6, 1, 0, 0);
                    DockPanel.SetDock(clip, Dock.Right);
                    row.Children.Add(clip);
                }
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
}
