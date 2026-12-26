using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: what the right button offers in a field with looks (<see cref="FormatBox"/>), as in a messenger: bold, italic, underlined, struck,
/// program text, a spoiler, a link, and all of it off again; in notes also what the line is: a box to tick, a list, a heading, a quote.
/// </summary>
public partial class MainWindow
{
    /// <summary>A sign, its name, what it does to the field, does the field have it there.</summary>
    private sealed record FormatTool(string Glyph, string Letter, string Name, Action<FormatBox> Do, Func<FormatBox, bool> Has, Action<TextBlock>? Style = null);

    private static FormatTool ForLook(string glyph, string letter, string name, Looks look, Action<TextBlock>? style = null) => new(glyph, letter, name, b => b.Toggle(look), b => b.Has(look), style);
    private static FormatTool ForLine(string glyph, string letter, string name, NoteText.Kind kind, Action<TextBlock>? style = null) =>
        new(glyph, letter, name, b => b.Mark(kind), b => b.KindHere == kind || kind == NoteText.Kind.Todo && b.KindHere == NoteText.Kind.Done, style);

    private static readonly FormatTool[] FormatLooks =
    [
        ForLook("", L.T("Ж"), L.T("Жирный (Ctrl+B)"), Looks.Bold, t => t.FontWeight = FontWeights.Bold),
        ForLook("", L.T("К"), L.T("Курсив (Ctrl+I)"), Looks.Italic, t => t.FontStyle = FontStyles.Italic),
        ForLook("", L.T("Ч"), L.T("Подчёркнутый (Ctrl+U)"), Looks.Under, t => t.TextDecorations = TextDecorations.Underline),
        ForLook("", L.T("З"), L.T("Зачёркнутый (Ctrl+Shift+X)"), Looks.Struck, t => t.TextDecorations = TextDecorations.Strikethrough),
        ForLook("\uE943", "", L.T("Моноширинный (Ctrl+Shift+M)"), Looks.Mono),
        ForLook("\uED1A", "", L.T("Скрытый: виден после нажатия (Ctrl+Shift+P)"), Looks.Hidden),
    ];

    private static readonly FormatTool[] FormatLines =
    [
        ForLine("\uE9D5", "", L.T("Галочки"), NoteText.Kind.Todo),
        ForLine("\uE8FD", "", L.T("Список"), NoteText.Kind.Bullet),
        ForLine("", "1.", L.T("Нумерованный список"), NoteText.Kind.Number),
        ForLine("", L.T("Т"), L.T("Заголовок"), NoteText.Kind.Heading, t => { t.FontSize = 16; t.FontWeight = FontWeights.SemiBold; }),
        ForLine("\uE9B1", "", L.T("Цитата (Ctrl+Shift+.)"), NoteText.Kind.Quote),
    ];

    private TextBlock FormatSign(FormatTool t)
    {
        var sign = new TextBlock { Text = t.Glyph.Length > 0 ? t.Glyph : t.Letter, FontSize = t.Glyph.Length > 0 ? 13 : 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (t.Glyph.Length > 0) sign.FontFamily = (FontFamily)FindResource("IconFont"); else sign.FontFamily = FontFamily;
        t.Style?.Invoke(sign);
        return sign;
    }

    /// <summary>The right button in this field, and Ctrl+K. (<paramref name="under"/>: the place below it where an address is asked for.)</summary>
    private void GiveFormatMenu(FormatBox box, Panel under)
    {
        box.LinkAsked = () => AskLink(box, under);
        box.ContextMenu = new ContextMenu();
        box.ContextMenuOpening += (_, _) => FillFormatMenu(box.ContextMenu, box);
    }

    /// <summary>Opened by us, at the pointer: the text was only read as the button was pressed.</summary>
    private void OpenFormatMenu(FormatBox box)
    {
        FillFormatMenu(box.ContextMenu, box);
        (box.ContextMenu.PlacementTarget, box.ContextMenu.Placement) = (box, PlacementMode.MousePoint);
        box.ContextMenu.IsOpen = true;
    }

    private void FillFormatMenu(ContextMenu menu, FormatBox box)
    {
        menu.Items.Clear();
        MenuItem Way(string text, string glyph, string keys, Action act, bool can = true)
        {
            var row = MenuRow(text, glyph, act);
            row.InputGestureText = keys;
            row.IsEnabled = can;
            if (!can) row.Opacity = 0.45;
            return row;
        }
        bool chosen = box.Chosen > 0;
        menu.Items.Add(FormatRow(box, FormatLooks));
        if (box.ManyLines) menu.Items.Add(FormatRow(box, FormatLines));
        bool linked = box.LinkHere.Length > 0;
        menu.Items.Add(Way(linked ? L.T("Изменить ссылку…") : L.T("Сделать ссылкой…"), "\uE71B", "Ctrl+K", () => box.LinkAsked?.Invoke()));
        if (linked) menu.Items.Add(Way(L.T("Убрать ссылку"), "\uE711", "", () => box.SetLink(null)));
        menu.Items.Add(Way(L.T("Убрать форматирование"), "\uE75C", "Ctrl+Shift+N", box.Plain));
        menu.Items.Add(new Separator());
        menu.Items.Add(Way(L.T("Вырезать"), "\uE8C6", "Ctrl+X", () => ApplicationCommands.Cut.Execute(null, box), chosen));
        menu.Items.Add(Way(L.T("Копировать"), "\uE8C8", "Ctrl+C", () => ApplicationCommands.Copy.Execute(null, box), chosen));
        menu.Items.Add(Way(L.T("Вставить"), "\uE77F", "Ctrl+V", () => ApplicationCommands.Paste.Execute(null, box)));
        menu.Items.Add(Way(L.T("Выделить всё"), "\uE8B3", "Ctrl+A", () => { box.Focus(); box.SelectAll(); }, !box.Blank));
    }

    /// <summary>A row of signs in a menu; it stays open: bold and italic are two clicks.</summary>
    private MenuItem FormatRow(FormatBox box, FormatTool[] tools)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-30, 0, -8, 0) };
        var all = new List<Action>();
        foreach (var t in tools)
        {
            var sign = FormatSign(t);
            var key = new Border { Width = 36, Height = 28, CornerRadius = new CornerRadius(8), Child = sign, ToolTip = t.Name, Cursor = Cursors.Hand, Margin = new Thickness(1, 0, 1, 0) };
            System.Windows.Automation.AutomationProperties.SetName(key, t.Name);
            void Show(bool over = false) => key.Background = t.Has(box) ? new SolidColorBrush(Color.FromArgb(0x60, 0x0A, 0x84, 0xFF)) : new SolidColorBrush(Color.FromArgb((byte)(over ? 0x30 : 0x14), 0xFF, 0xFF, 0xFF));
            Show();
            all.Add(() => Show());
            key.MouseEnter += (_, _) => Show(true);
            key.MouseLeave += (_, _) => Show();
            key.MouseLeftButtonUp += (_, e) => { e.Handled = true; t.Do(box); foreach (var a in all) a(); };
            row.Children.Add(key);
        }
        return new MenuItem { StaysOpenOnClick = true, Header = row, Focusable = false };
    }

    /// <summary>Something opened under a field: the same once more closes it, another thing takes its place. Null: closed.</summary>
    private FrameworkElement? OpenUnder(Panel under, string what, Func<FrameworkElement> make)
    {
        bool same = under.Children.Count > 0 && under.Children[0] is FrameworkElement { Uid: var was } && was == what;
        under.Children.Clear();
        FrameworkElement? made = null;
        if (!same) { made = make(); made.Uid = what; under.Children.Add(made); }
        Remeasure();
        if (made != null) Dispatcher.BeginInvoke(() => made.BringIntoView(), System.Windows.Threading.DispatcherPriority.Background);
        return made;
    }

    /// <summary>Where the chosen words are to lead: asked for right under them.</summary>
    private void AskLink(FormatBox box, Panel under)
    {
        var (start, length) = (box.Start, box.Chosen);
        var was = box.LinkHere;
        TextBox? field = null;
        var opened = OpenUnder(under, "link", () =>
        {
            field = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 30, MaxLength = 2000, Text = was };
            System.Windows.Automation.AutomationProperties.SetName(field, L.T("Адрес ссылки"));
            var set = new Button { Style = (Style)FindResource("AccentPill"), Content = L.T("Готово"), Padding = new Thickness(13, 6, 13, 6), Margin = new Thickness(6, 0, 0, 0), Focusable = false };
            void Close() { under.Children.Clear(); Remeasure(); box.Focus(); Keyboard.Focus(box); }
            void Set()
            {
                var typed = field.Text.Trim();
                var url = typed.Length > 0 ? RichText.Address(typed) : null;
                if (typed.Length > 0 && url == null) { field.SetResourceReference(ForegroundProperty, "Danger"); return; }   // not an address
                box.Select(start, length);
                box.SetLink(url);
                Close();
            }
            set.Click += (_, _) => Set();
            field.TextChanged += (_, _) => field.SetResourceReference(ForegroundProperty, "Fg");
            field.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; Set(); }
                else if (e.Key == Key.Escape) { e.Handled = true; Close(); }
            };
            var row = new DockPanel { Margin = new Thickness(0, 6, 6, 2) };
            DockPanel.SetDock(set, Dock.Right);
            row.Children.Add(set);
            row.Children.Add(AtelierPlaceholder(field, L.T("Адрес: site.ru или https://…")));
            return row;
        });
        if (opened == null) { box.Focus(); return; }
        Dispatcher.BeginInvoke(() => { field!.Focus(); Keyboard.Focus(field); field.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input);
    }
}
