using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: the to-do list opened: the list and the history, by weeks (each can be folded) or by days. In both a thing can be written in on the
/// spot and given pictures; the history keeps them.
/// </summary>
public partial class MainWindow
{
    /// <summary>One thing, whether it stands on the list or in the history: its words and pictures as they are now, and how a change is kept.</summary>
    private sealed record TodoThing(object Of, Func<RichText> Words, Func<List<string>> Pictures, Action<RichText?, List<string>?> Change);

    /// <summary>Weeks folded or unfolded by hand (else the last two are open).</summary>
    private readonly Dictionary<DateTime, bool> _todoWeeks = [];

    private Action TodoOpened(Grid body)
    {
        var accent = Acc(0x30, 0xD1, 0x58);
        bool history = false;
        int most = 150;                      // rows of the days at once
        Action? writing = null;              // a row is being written in: ends that
        var begin = new Dictionary<object, Action<Point, bool>>();   // each row's way to be written in
        var chips = new DockPanel { LastChildFill = false };
        var (field, input, under) = RichField(L.T("Новое дело — Enter, чтобы добавить"));
        var fresh = new WrapPanel();         // the new one's pictures
        Border clip = null!;
        clip = WKey(Glyph("\uE723", 13, Dim), Brushes.Transparent, null, () => OpenPictureMenu(clip, Give, body), 34, 34, name: L.T("Добавить картинку"));
        clip.Margin = new Thickness(4, 0, 0, 0); clip.VerticalAlignment = VerticalAlignment.Top;
        var top = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        DockPanel.SetDock(clip, Dock.Right); DockPanel.SetDock(fresh, Dock.Bottom);
        top.Children.Add(fresh); top.Children.Add(clip); top.Children.Add(field);
        TypingOn(body, input, under: under);
        input.Value = _todoNew.Text;

        var list = new StackPanel();
        var scroll = new ClipScroll { Child = list, Margin = new Thickness(-6, 12, -6, 0), VerticalAlignment = VerticalAlignment.Top };
        var foot = new Grid { Height = 30, Margin = new Thickness(0, 10, 0, 0) };
        var root = new Grid();
        foreach (var h in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) root.RowDefinitions.Add(new RowDefinition { Height = h });
        Grid.SetRow(top, 1); Grid.SetRow(scroll, 2); Grid.SetRow(foot, 3);
        root.Children.Add(chips); root.Children.Add(top); root.Children.Add(scroll); root.Children.Add(foot);
        body.Children.Add(root);

        string last = "-";
        bool sure = false;
        Action refresh = () => { };
        void Again() { last = "-"; refresh(); }

        // ---- the new one
        void ShowFresh()
        {
            fresh.Children.Clear();
            if (_todoNew.Pictures.Count > 0) fresh.Children.Add(TodoPictures(new(_todoWeeks, () => _todoNew.Text, () => _todoNew.Pictures, (_, p) => { if (p != null) _todoNew.Pictures = p; ShowFresh(); })));
        }
        async void Add()
        {
            await _pictureComes;   // (Enter right behind Ctrl+V: the picture is still on its way into its file)
            AddTodo(input.Value, _todoNew.Pictures);
            _todoNew = (RichText.Empty, []);
            input.Value = RichText.Empty;
            ShowFresh();
        }
        void Give(string picture) { _todoNew.Pictures = [.. _todoNew.Pictures, picture]; ShowFresh(); }
        input.Entered = Add;
        input.Edited += () => _todoNew.Text = input.Value;
        input.Pasting = () => TakeFromClipboard(Give);
        ShowFresh();

        // ================================================================ a row

        TextBlock Quiet(string text) { var t = W(text, 11.5, null, Dim); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(10, 0, 0, 0); return t; }

        Border Line(UIElement first, TextBlock text, TodoThing thing, string when, string? tip, params (string Glyph, string Name, Action Do)[] ways)
        {
            var row = new DockPanel();
            if (first is FrameworkElement f) (f.VerticalAlignment, f.Margin) = (VerticalAlignment.Top, f.Margin with { Top = Math.Max(3, f.Margin.Top) });
            row.Children.Add(first);
            var keys = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            void Take(string p) { thing.Change(null, [.. thing.Pictures(), p]); Again(); }
            Border clipKey = null!;
            clipKey = WKey(Glyph("\uE723", 11, Dim), Brushes.Transparent, null, () => OpenPictureMenu(clipKey, Take, body), 26, 24, name: L.T("Добавить картинку"));
            keys.Children.Add(clipKey);
            foreach (var (glyph, name, act) in ways) keys.Children.Add(WKey(Glyph(glyph, 10, Dim), Brushes.Transparent, null, act, 26, 24, name: name));
            var said = Quiet(when);
            var right = new Grid { Children = { said, keys }, VerticalAlignment = VerticalAlignment.Top, Height = 24 };
            DockPanel.SetDock(right, Dock.Right);
            row.Children.Add(right);
            text.TextWrapping = TextWrapping.Wrap; text.TextTrimming = TextTrimming.CharacterEllipsis; text.MaxHeight = 58; text.VerticalAlignment = VerticalAlignment.Top; text.Margin = new Thickness(0, 2, 0, 0);
            // pressed in its words it is written in, on the spot
            var words = new Grid { Background = Brushes.Transparent, Cursor = Cursors.IBeam, MinHeight = 24, Children = { text }, ToolTip = tip };
            var asks = new StackPanel();
            begin[thing.Of] = (at, menu) => Write(words, text, asks, thing, at, menu);
            void Begin(Point at, bool menu) { writing?.Invoke(); if (begin.TryGetValue(thing.Of, out var go)) go(at, menu); }   // (another one ended, the rows are new ones)
            words.MouseLeftButtonDown += (_, e) => { if (_widgetsEditing) return; e.Handled = true; if (words.Children.Count == 1) Begin(e.GetPosition(text), menu: false); };
            words.MouseRightButtonDown += (_, e) => { if (!_widgetsEditing) e.Handled = true; };
            words.MouseRightButtonUp += (_, e) => { if (_widgetsEditing || words.Children.Count > 1) return; e.Handled = true; Begin(e.GetPosition(text), menu: true); };
            var inside = new StackPanel { Children = { words, asks } };
            if (thing.Pictures().Count > 0) inside.Children.Add(TodoPictures(thing with { Change = (t, p) => { thing.Change(t, p); Again(); } }));
            row.Children.Add(inside);
            var line = new Border { Child = row, Background = Brushes.Transparent, CornerRadius = new CornerRadius(10), Padding = new Thickness(6, 4, 4, 4), MinHeight = 32 };
            line.MouseEnter += (_, _) => { line.SetResourceReference(Border.BackgroundProperty, "WFill"); keys.Visibility = Visibility.Visible; said.Visibility = Visibility.Hidden; };
            line.MouseLeave += (_, _) => { line.Background = Brushes.Transparent; keys.Visibility = Visibility.Collapsed; said.Visibility = Visibility.Visible; };
            return line;
        }

        void Write(Grid words, TextBlock shown, StackPanel asks, TodoThing thing, Point at, bool menu)
        {
            var box = new FormatBox { ManyLines = false, FontSize = shown.FontSize, MaxHeight = 180, Margin = new Thickness(-FormatBox.Edge, 2, 0, 0), ToolTip = null };
            box.SetResourceReference(ForegroundProperty, "WFg");
            box.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "WFg");
            System.Windows.Automation.AutomationProperties.SetName(box, L.T("Текст дела"));
            box.Value = thing.Words();
            var before = box.Value;
            GiveFormatMenu(box, asks);
            bool over = false;
            void End(bool keep)
            {
                if (over) return;
                over = true;
                writing = null;
                var now = TodoStore.Words(box.Value);
                if (keep && !now.Same(before) && (now.Length > 0 || thing.Pictures().Count > 0)) thing.Change(now, null);
                Again();
            }
            writing = () => End(true);
            box.Entered = () => End(true);
            box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; End(false); } };
            box.Pasting = () => TakeFromClipboard(p =>
            {
                // (Enter may have been quicker than the picture: then the words are in already)
                var now = over ? null : TodoStore.Words(box.Value);
                over = true; writing = null;
                thing.Change(now, [.. thing.Pictures(), p]);
                Again();
            });
            box.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(() =>
            {
                if (!box.IsKeyboardFocusWithin && box.ContextMenu is not { IsOpen: true } && !asks.IsKeyboardFocusWithin) End(true);
            }, DispatcherPriority.Background);
            shown.Visibility = Visibility.Collapsed;
            words.Children.Add(box);
            if (Window.GetWindow(body) is DesktopWidgetWindow h) h.Raised = true; else if (!IsActive) Activate();
            Dispatcher.BeginInvoke(() =>
            {
                if (over) return;
                box.Focus();
                Keyboard.Focus(box);
                box.UpdateLayout();
                if (menu) { box.ChooseAt(at); OpenFormatMenu(box); return; }
                box.CaretTo(at);
                if (Mouse.LeftButton == MouseButtonState.Pressed && box.IsMouseOver) box.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = MouseDownEvent, Source = box });
            }, DispatcherPriority.Input);
        }

        // ================================================================ the head and the foot

        Border Chip(string label, bool on, Action pick, double size = 12.5)
        {
            var word = new TextBlock { Text = label, FontSize = size, FontWeight = FontWeights.SemiBold };
            if (on) word.Foreground = Brushes.White; else word.SetResourceReference(TextBlock.ForegroundProperty, "WFg");
            var chip = new Border { CornerRadius = new CornerRadius(13), Padding = new Thickness(13, 5, 13, 6), Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand, Child = word };
            if (on) chip.Background = accent; else chip.SetResourceReference(Border.BackgroundProperty, "WFill");
            System.Windows.Automation.AutomationProperties.SetName(chip, label);
            chip.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (!on) pick(); };
            return chip;
        }

        void Chips()
        {
            chips.Children.Clear();
            void To(bool past) { history = past; sure = false; most = 150; scroll.ScrollTo(0, now: true); Again(); }
            chips.Children.Add(Chip(L.T("Дела"), !history, () => To(false)));
            chips.Children.Add(Chip(L.T("История"), history, () => To(true)));
            if (!history) return;
            void By(bool days) { _settings.TodoByDays = days; _settings.Save(); scroll.ScrollTo(0, now: true); Again(); }
            // (from the right edge inwards)
            foreach (var (label, days) in new[] { (L.T("По дням"), true), (L.T("По неделям"), false) })
            {
                bool on = _settings.TodoByDays == days;
                var word = W(label, 12, on ? FontWeights.SemiBold : FontWeights.Normal, on ? accent : Dim);
                var key = new Border { Child = word, Background = Brushes.Transparent, Padding = new Thickness(7, 6, 4, 6), Cursor = Cursors.Hand };
                System.Windows.Automation.AutomationProperties.SetName(key, label);
                key.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (!on) By(days); };
                DockPanel.SetDock(key, Dock.Right);
                chips.Children.Add(key);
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
            if (writing != null) return;   // not under the user's fingers
            var now = DateTime.Now;
            var key = now.Date.Ticks + "|" + history + sure + _settings.TodoByDays + "|" + (history ? TodoStore.History.Count + "|" + TodoStore.History.FirstOrDefault()?.Done.Ticks : string.Join("|", Todos.Select(t => t.Text + t.Format + t.Done + PicturesKey(t.Pictures))));
            if (key == last) return;
            last = key;
            Chips();
            top.Visibility = history ? Visibility.Collapsed : Visibility.Visible;
            list.Children.Clear();
            foot.Children.Clear();
            begin.Clear();
            if (history) ShowHistory(now); else ShowList(now);
        };

        void ShowList(DateTime now)
        {
            var items = Todos;
            if (items.Count == 0) { var none = W(L.T("Пока пусто"), 13, null, Dim); none.Margin = new Thickness(6, 0, 0, 0); list.Children.Add(none); }
            foreach (var item in items.OrderBy(t => t.Done).ToList())
            {
                var text = TodoWords(item.Text, item.Format, 14, item.Done);
                list.Children.Add(Line(TodoDot(item, accent, 18, done => Strike(text, done)), text, new(item, () => RichText.Of(item.Text, item.Format), () => item.Pictures, (t, p) => { TodoStore.Change(item, t, p); TodosChanged(); }), TodoDate(item, now), TodoTip(item),
                    ("\uE711", L.T("Удалить"), () => { _settings.WidgetTodos.Remove(item); TodosChanged(); })));
            }
            if (items.Any(t => t.Done)) Foot(L.T("Убрать сделанные"), () => { _settings.WidgetTodos.RemoveAll(t => t.Done); TodosChanged(); });
        }

        // ================================================================ the history

        Border DoneLine(DoneTodo item, string when)
        {
            var tick = Glyph("\uE73E", 11, accent); tick.Margin = new Thickness(3, 5, 12, 0);
            return Line(tick, TodoWords(item.Text, item.Format, 14, false), new(item, () => RichText.Of(item.Text, item.Format), () => item.Pictures, (t, p) => TodosChanged(save: TodoStore.Change(item, _settings.WidgetTodos, t, p))), when,
                RichText.Of(item.Text).Bare() + "\n" + (item.Created is { } c ? L.F("Записано {0}", c.ToString("d MMMM, HH:mm", Loc.Culture)) + "\n" : "") + L.F("Сделано {0}", item.Done.ToString("d MMMM, HH:mm", Loc.Culture)),
                ("\uE7A7", L.T("Вернуть в дела"), () => { TodoStore.Return(item, _settings.WidgetTodos); TodosChanged(); }),
                ("\uE711", L.T("Удалить из истории"), () => { TodoStore.Remove(item); TodosChanged(save: false); Again(); }));
        }

        void ShowHistory(DateTime now)
        {
            var done = TodoStore.History;
            if (done.Count == 0) { var none = W(L.T("Здесь появится то, что вы отметите сделанным"), 13, null, Dim); none.TextWrapping = TextWrapping.Wrap; none.Margin = new Thickness(6, 0, 6, 0); list.Children.Add(none); }
            if (_settings.TodoByDays) ByDays(done, now); else ByWeeks(done, now);
            if (done.Count > 0) Foot(sure ? L.F("Точно удалить всё ({0})?", done.Count) : L.T("Очистить историю"), () => { if (sure) TodoStore.Clear(); sure = !sure; Again(); });
        }

        void ByDays(List<DoneTodo> done, DateTime now)
        {
            foreach (var day in done.Take(most).GroupBy(d => d.Done.Date))
            {
                var name = day.Key == now.Date ? L.T("Сегодня") : day.Key == now.Date.AddDays(-1) ? L.T("Вчера") : day.Key.ToString(day.Key.Year == now.Year ? "d MMMM, dddd" : "d MMMM yyyy", Loc.Culture);
                var said = W(name, 11.5, FontWeights.SemiBold, accent);
                said.Margin = new Thickness(6, list.Children.Count > 0 ? 10 : 0, 0, 3);
                list.Children.Add(said);
                foreach (var one in day) list.Children.Add(DoneLine(one, one.Done.ToString("HH:mm")));
            }
            if (done.Count <= most) return;
            var more = Pill(L.F("Показать ещё {0}", Math.Min(150, done.Count - most)), () => { most += 150; Again(); }, null, double.NaN, 28);
            more.Padding = new Thickness(14, 0, 14, 0); more.HorizontalAlignment = HorizontalAlignment.Left; more.Margin = new Thickness(6, 8, 0, 4);
            list.Children.Add(more);
        }

        void ByWeeks(List<DoneTodo> done, DateTime now)
        {
            int n = 0;
            foreach (var week in done.GroupBy(d => TodoStore.WeekOf(d.Done)))
            {
                var first = week.Key;
                bool open = _todoWeeks.TryGetValue(first, out var by) ? by : n < 2;
                var arrow = Glyph(open ? "\uE70D" : "\uE76C", 9, accent); arrow.Width = 14; arrow.VerticalAlignment = VerticalAlignment.Center;
                var name = W(TodoStore.WeekName(first, now), 12.5, FontWeights.SemiBold, accent); name.VerticalAlignment = VerticalAlignment.Center; name.Margin = new Thickness(4, 0, 0, 1);
                var days = W(n < 2 && first >= TodoStore.WeekOf(now).AddDays(-7) ? TodoStore.WeekDays(first, now) : "", 11.5, null, Dim); days.VerticalAlignment = VerticalAlignment.Center; days.Margin = new Thickness(8, 0, 0, 0);
                var count = Quiet(week.Count().ToString()); count.Margin = new Thickness(10, 0, 8, 0);
                DockPanel.SetDock(count, Dock.Right);
                var head = new Border { Child = new DockPanel { LastChildFill = false, Children = { arrow, name, days, count } }, Background = Brushes.Transparent, CornerRadius = new CornerRadius(10), Padding = new Thickness(6, 5, 0, 5), Margin = new Thickness(0, n > 0 ? 6 : 0, 0, 1), Cursor = Cursors.Hand, Uid = "week:" + first.ToString("yyyy-MM-dd") };
                System.Windows.Automation.AutomationProperties.SetName(head, name.Text);
                head.MouseEnter += (_, _) => head.SetResourceReference(Border.BackgroundProperty, "WFill");
                head.MouseLeave += (_, _) => head.Background = Brushes.Transparent;
                head.MouseLeftButtonDown += (_, e) => e.Handled = true;
                head.MouseLeftButtonUp += (_, e) => { e.Handled = true; _todoWeeks[first] = !open; Again(); };
                list.Children.Add(head);
                if (open) foreach (var one in week) list.Children.Add(DoneLine(one, one.Done.ToString("ddd, HH:mm", Loc.Culture)));
                n++;
            }
        }
        return refresh;
    }

    // ================================================================ pictures

    /// <summary>A thing's pictures, small, side by side: a click shows one large, the right button copies, saves or takes it away.</summary>
    private FrameworkElement TodoPictures(TodoThing thing)
    {
        var all = new WrapPanel { Margin = new Thickness(0, 5, 0, 3) };
        foreach (var name in thing.Pictures().ToList())
        {
            var frame = new Border { Width = 76, Height = 50, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 6, 6), Cursor = Cursors.Hand, Uid = "picture:" + name, ToolTip = L.T("Нажмите, чтобы посмотреть") };
            frame.SetResourceReference(Border.BackgroundProperty, "WFill");
            System.Windows.Automation.AutomationProperties.SetName(frame, L.T("Картинка"));
            _ = Fetch();
            async Task Fetch()
            {
                var small = await Task.Run(() => PictureStore.Read(name, 200));
                if (small != null) frame.Background = new ImageBrush(small) { Stretch = Stretch.UniformToFill };
                else frame.Child = Glyph("\uE783", 14, Dim);
            }
            void TakeAway(string gone) => thing.Change(null, thing.Pictures().Where(p => p != gone).ToList());
            void Open() => new PictureViewer(thing.Pictures(), thing.Pictures().IndexOf(name), TakeAway).OpenOn(Window.GetWindow(frame) is { } on ? new System.Windows.Interop.WindowInteropHelper(on).Handle : _hwnd);
            frame.MouseLeftButtonDown += (_, e) => e.Handled = true;
            frame.MouseLeftButtonUp += (_, e) => { e.Handled = true; Open(); };
            frame.ContextMenu = new ContextMenu();
            frame.ContextMenuOpening += (_, _) =>
            {
                var menu = frame.ContextMenu;
                menu.Items.Clear();
                menu.Items.Add(MenuRow(L.T("Открыть"), "\uE740", Open));
                menu.Items.Add(MenuRow(L.T("Копировать"), "\uE8C8", () =>
                {
                    if (PictureStore.Read(name) is not { } whole) return;
                    try { Clipboard.SetImage(whole); } catch (Exception ex) when (ex is COMException or ExternalException) { Log.Write("picture: copy: " + ex.Message); }
                }));
                menu.Items.Add(MenuRow(L.T("Сохранить как…"), "\uE74E", () => PictureViewer.SaveAs(name, this)));
                menu.Items.Add(new Separator());
                menu.Items.Add(MenuRow(L.T("Убрать картинку"), "\uE74D", () => TakeAway(name)));
            };
            all.Children.Add(frame);
        }
        return all;
    }

    /// <summary>A picture on the clipboard: as png, if the program that put it there did (then it has what is see-through); a plain one of Windows says nothing sensible about that.</summary>
    private static BitmapSource? ClipboardPicture()
    {
        if (Clipboard.GetDataObject() is { } data && data.GetDataPresent("PNG") && data.GetData("PNG") is System.IO.Stream png)
            try
            {
                var own = new BitmapImage();
                own.BeginInit(); own.CacheOption = BitmapCacheOption.OnLoad; own.StreamSource = png; own.EndInit(); own.Freeze();
                return own;
            }
            catch (Exception ex) when (ex is NotSupportedException or System.IO.FileFormatException or COMException) { /* called so, but isn't: the other way */ }
        if (Clipboard.GetImage() is not { } picture) return null;
        var plain = new FormatConvertedBitmap(picture, PixelFormats.Bgr24, null, 0);
        plain.Freeze();
        return plain;
    }

    /// <summary>What is on the clipboard is a picture (or a file with one): true, and it is kept and given over. With words beside it (a table, say) it is the words that are meant.</summary>
    private bool TakeFromClipboard(Action<string> take)
    {
        try
        {
            if (Clipboard.ContainsText()) return false;
            if (Clipboard.ContainsFileDropList())
            {
                var files = Clipboard.GetFileDropList().Cast<string>().Where(f => PictureStore.Kinds.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant())).ToList();
                if (files.Count > 0) _pictureComes = KeepPictures(files, take);
                return files.Count > 0;
            }
            if (!Clipboard.ContainsImage() || ClipboardPicture() is not { } picture) return false;
            _pictureComes = KeepPicture(picture, take);
            return true;
        }
        catch (Exception ex) when (ex is COMException or ExternalException or OutOfMemoryException) { Log.Write("picture: clipboard: " + ex.Message); return false; }
    }

    /// <summary>The last picture pasted, till it is in its file.</summary>
    private Task _pictureComes = Task.CompletedTask;

    /// <summary>Written into its file aside (a whole screen as png takes a while), then given over.</summary>
    private async Task KeepPicture(Func<string?> add, string called, Action<string> take)
    {
        string? kept = null;
        try { kept = await Task.Run(add); }
        catch (Exception ex) { Log.Write("picture: " + ex.Message); }
        if (kept != null) take(kept); else ShowToast("\uE783", L.T("Эту картинку не прочитать"), called, ms: 3500);
    }

    private Task KeepPicture(BitmapSource picture, Action<string> take)
    {
        picture.Freeze();
        return KeepPicture(() => PictureStore.Add(picture), "", take);
    }

    private async Task KeepPictures(IEnumerable<string> files, Action<string> take)
    {
        foreach (var file in files) await KeepPicture(() => PictureStore.AddFile(file), System.IO.Path.GetFileName(file), take);
    }

    /// <summary>From where a picture comes: a part of the screen, the clipboard, a file.</summary>
    private void OpenPictureMenu(FrameworkElement at, Action<string> take, FrameworkElement body)
    {
        var menu = new ContextMenu { PlacementTarget = at, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        menu.Items.Add(MenuRow(L.T("Снимок области экрана"), "\uE7A8", () => _ = Shoot()));
        bool has = false;
        try { has = Clipboard.ContainsImage() || Clipboard.ContainsFileDropList(); } catch (Exception ex) when (ex is COMException or ExternalException) { /* another program holds it */ }
        var paste = MenuRow(L.T("Из буфера обмена"), "\uE77F", () => { if (!TakeFromClipboard(take)) ShowToast("\uE783", L.T("В буфере нет картинки"), L.T("Скопируйте её и попробуйте снова"), ms: 3500); });
        paste.IsEnabled = has;
        if (!has) paste.Opacity = 0.45;
        menu.Items.Add(paste);
        menu.Items.Add(MenuRow(L.T("Выбрать файл…"), "\uE8E5", () =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = L.T("Картинка к делу"), Multiselect = true, Filter = L.T("Картинки") + "|" + string.Join(";", PictureStore.Kinds.Select(k => "*" + k)) };
            if (dlg.ShowDialog(this) == true) _ = KeepPictures(dlg.FileNames, take);
        }));
        menu.IsOpen = true;

        async Task Shoot()
        {
            var widget = Window.GetWindow(body) as DesktopWidgetWindow;
            BitmapSource? picture = null;
            try { picture = await PickRegionAsync(); }
            catch (Exception ex) { Log.Error("to-do: screenshot", ex); }
            if (picture != null) await KeepPicture(picture, take);
            // the island has folded for it: the list is shown again, with what has come
            if (widget != null) ExpandWidget(widget.Id); else { _pinnedOpen = false; OpenHomePart("todo"); }
        }
    }
}
