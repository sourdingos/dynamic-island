using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// Own: a field a text with looks is typed in, as in a messenger: what is bold is seen bold, no signs around it. A line is a paragraph;
/// headings and quotes look so (their "# " and "> " are out of sight), boxes and list dots are letters. Its keys: Ctrl+B, I, U,
/// Ctrl+Shift+X struck, M program text, P spoiler, N plain, "." quote, Ctrl+K a link. Enter goes on with a list, "[] " and "- " become marks,
/// a click on a box ticks it. What it holds goes in and out as <see cref="RichText"/>, and every change but plain typing is made there:
/// the text is read, changed by a pure function, and the lines that differ are written again, one step for Ctrl+Z.
/// </summary>
public sealed class FormatBox : RichTextBox
{
    public const int Most = 100_000;
    /// <summary>From its left edge to its first letter: taken off by a margin where the words are to stand in line with others.</summary>
    public const double Edge = 5;
    internal static readonly FontFamily MonoFace = new("Cascadia Mono, Consolas, Courier New");
    /// <summary>Under a spoiler while it is written: also what it is known by.</summary>
    private static readonly SolidColorBrush Covered = Frozen(Color.FromArgb(0x5C, 0x8E, 0x8E, 0x9A));
    private static readonly DependencyProperty UrlProperty = DependencyProperty.RegisterAttached("Url", typeof(string), typeof(FormatBox), new PropertyMetadata(null));
    private const string OwnFormat = "Atoll.RichText";

    /// <summary>More than one line may be written (else Enter is <see cref="Entered"/>'s alone, and what is pasted is put into one).</summary>
    public bool ManyLines { get; init; } = true;
    /// <summary>Enter on an ordinary line does this instead of beginning a new one (Shift+Enter begins one).</summary>
    public Action? Entered { get; set; }
    /// <summary>Changed by the user, not by <see cref="Value"/> being set.</summary>
    public event Action? Edited;
    /// <summary>Ctrl+K: an address is to be asked for (<see cref="SetLink"/> takes it).</summary>
    public Action? LinkAsked { get; set; }
    /// <summary>Asked before something is pasted: true, it was dealt with (a picture).</summary>
    public Func<bool>? Pasting { get; set; }

    private bool _own, _filling;

    private static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    public FormatBox()
    {
        (Background, BorderThickness, Padding) = (Brushes.Transparent, default, default);
        (AcceptsTab, AllowDrop, UndoLimit, AutoWordSelection) = (false, false, 300, false);   // (letters are chosen, not whole words)
        (VerticalScrollBarVisibility, HorizontalScrollBarVisibility) = (ScrollBarVisibility.Hidden, ScrollBarVisibility.Disabled);
        this.SetResourceReference(SelectionBrushProperty, "AccentBlue");
        var doc = new FlowDocument { PagePadding = new Thickness(2, 0, 2, 0), TextAlignment = TextAlignment.Left, IsOptimalParagraphEnabled = false, IsHyphenationEnabled = false };
        var plain = new Style(typeof(Paragraph));
        plain.Setters.Add(new Setter(Block.MarginProperty, new Thickness(0)));   // Windows would put a line between any two
        doc.Resources[typeof(Paragraph)] = plain;
        doc.Blocks.Add(new Paragraph());
        Document = doc;

        // its own ways instead of Windows' (which make other looks: sizes, places, lists of another kind)
        void Do(RoutedUICommand command, Action act) => CommandBindings.Add(new CommandBinding(command, (_, e) => { e.Handled = true; act(); }));
        Do(EditingCommands.ToggleBold, () => Toggle(Looks.Bold));
        Do(EditingCommands.ToggleItalic, () => Toggle(Looks.Italic));
        Do(EditingCommands.ToggleUnderline, () => Toggle(Looks.Under));
        Do(ApplicationCommands.Copy, () => Take(cut: false));
        Do(ApplicationCommands.Cut, () => Take(cut: true));
        Do(ApplicationCommands.Paste, PasteHere);
        foreach (var no in new[]
        {
            EditingCommands.AlignCenter, EditingCommands.AlignJustify, EditingCommands.AlignLeft, EditingCommands.AlignRight, EditingCommands.IncreaseFontSize, EditingCommands.DecreaseFontSize,
            EditingCommands.IncreaseIndentation, EditingCommands.DecreaseIndentation, EditingCommands.ToggleBullets, EditingCommands.ToggleNumbering, EditingCommands.ToggleSubscript,
            EditingCommands.ToggleSuperscript, EditingCommands.ToggleInsert, EditingCommands.EnterLineBreak, EditingCommands.EnterParagraphBreak,
        }) CommandBindings.Add(new CommandBinding(no, (_, e) => e.Handled = true, (_, e) => { e.CanExecute = false; e.Handled = true; }));

        // ☐ and ☑ of one face: left to Windows they come from two, and the ticked one is larger
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && Window.GetWindow(this)?.FontFamily.Source is { } face && !face.Contains("Segoe UI Symbol")) FontFamily = new FontFamily(face + ", Segoe UI Symbol");
        };
    }

    // ---------------------------------------------------------------- letters on their way

    /// <summary>
    /// Letters typed into a field like this one are written in a moment later, all that have come by then at once. Before the text is read
    /// or changed they must be in it: "привет" and Enter right behind it would lose the "т" to the next line. WPF does that at each of its
    /// own keys, by a method it doesn't show; it comes with the program, so it is always the same one (tests see that it is there).
    /// </summary>
    private static readonly (System.Reflection.PropertyInfo? Editor, System.Reflection.MethodInfo? Write) Late = (
        typeof(System.Windows.Controls.Primitives.TextBoxBase).GetProperty("TextEditor", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic),
        typeof(RichTextBox).Assembly.GetType("System.Windows.Documents.TextEditorTyping")?.GetMethod("_FlushPendingInputItems", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic));

    internal static bool WritesLate => Late is { Editor: not null, Write: not null };

    private bool _telling;   // told of a change this moment: the letters are being written

    private void WriteLate()
    {
        if (_telling || _own || _filling || !WritesLate || Late.Editor!.GetValue(this) is not { } editor) return;
        Late.Write!.Invoke(null, [editor]);
    }

    // both are asked for by every button of the menu with every move of the caret: worked out once, till something changes
    private RichText? _value;
    private (int Start, int Length)? _chosen;

    protected override void OnTextChanged(TextChangedEventArgs e)
    {
        (_value, _chosen) = (null, null);
        bool was = _telling;
        _telling = true;
        try { base.OnTextChanged(e); Typed(e); }
        finally { _telling = was; }
    }

    protected override void OnSelectionChanged(RoutedEventArgs e)
    {
        _chosen = null;
        bool was = _telling;
        _telling = true;
        try { base.OnSelectionChanged(e); }
        finally { _telling = was; }
    }

    // ================================================================ what it holds

    /// <summary>The text as it stands; set: another one, with nothing to undo.</summary>
    public RichText Value
    {
        get
        {
            WriteLate();
            if (_value != null) return _value;
            var all = new RichText.Builder();
            bool first = true;
            foreach (var p in Paragraphs)
            {
                if (!first) all.Add("\n");
                first = false;
                all.Add(SignOf(p));
                foreach (var r in Pieces(p.Inlines)) all.Add(r is Run run ? run.Text : "\n", LookOf(r, p), r.GetValue(UrlProperty) as string);
            }
            return _value = all.Made();
        }
        set
        {
            _filling = true;
            IsUndoEnabled = false;
            Document.Blocks.Clear();
            foreach (var line in value.Modern().Lines()) { var p = new Paragraph(); Fill(p, line); Document.Blocks.Add(p); }
            IsUndoEnabled = true;
            _filling = false;
            (_value, _chosen) = (null, null);
        }
    }

    /// <summary>Nothing is written: no letters, or signs alone.</summary>
    public bool Empty => Paragraphs.All(p => Pieces(p.Inlines).All(r => r is Run { Text: var t } && t.Trim().Length == 0)) || NoteText.Lines(Value.Text).All(l => NoteText.Read(l).Text.Trim().Length == 0);

    /// <summary>Not one letter, not even a sign: where a hint can stand.</summary>
    public bool Blank => Document.Blocks.Count <= 1 && Paragraphs.All(p => SignOf(p).Length == 0 && Pieces(p.Inlines).All(r => r is Run { Text.Length: 0 }));

    public int Start => Choice.Start;
    public int Chosen => Choice.Length;
    private (int Start, int Length) Choice
    {
        get
        {
            if (_chosen is { } known) return known;
            int start = OffsetOf(Selection.Start);
            (int, int) now = (start, Selection.IsEmpty ? 0 : OffsetOf(Selection.End) - start);
            _chosen = now;
            return now;
        }
    }

    public void Select(int start, int length)
    {
        WriteLate();   // (else a letter on its way would land where the caret goes)
        var from = PointerAt(start);
        Selection.Select(from, length > 0 ? PointerAt(start + length) : from);
    }

    public void ToEnd() => CaretPosition = Document.ContentEnd;

    private IEnumerable<Paragraph> Paragraphs => Document.Blocks.OfType<Paragraph>();

    private static IEnumerable<Inline> Pieces(InlineCollection inlines)
    {
        foreach (var i in inlines)
            if (i is Span s) { foreach (var inner in Pieces(s.Inlines)) yield return inner; }
            else if (i is Run or LineBreak) yield return i;
    }

    // ---------------------------------------------------------------- lines as paragraphs

    /// <summary>What stands before the paragraph's words, unseen. (A heading and a quote are known by how they look: that is what undoing brings back.)</summary>
    private static string SignOf(Paragraph p) => p.BorderThickness.Left > 0 ? "> " : p.ReadLocalValue(TextElement.FontSizeProperty) != DependencyProperty.UnsetValue ? "# " : "";

    /// <summary>…and what should stand there for a line of this kind.</summary>
    private static string Unseen(NoteText.Kind kind) => kind == NoteText.Kind.Heading ? "# " : kind == NoteText.Kind.Quote ? "> " : "";

    private void Fill(Paragraph p, RichText line)
    {
        var read = NoteText.Read(line.Text);
        bool head = read.Kind == NoteText.Kind.Heading, quote = read.Kind == NoteText.Kind.Quote;
        if (SignOf(p) != Unseen(read.Kind))
        {
            foreach (var look in new[] { TextElement.FontSizeProperty, TextElement.FontWeightProperty, Block.MarginProperty, Block.PaddingProperty, Block.BorderThicknessProperty, Block.BorderBrushProperty }) p.ClearValue(look);
            if (head) (p.FontSize, p.FontWeight, p.Margin) = (Math.Round(FontSize * 1.16), FontWeights.SemiBold, new Thickness(0, 2, 0, 2));
            if (quote)
            {
                (p.BorderThickness, p.Padding, p.Margin) = (new Thickness(2.5, 0, 0, 0), new Thickness(9, 0, 0, 0), new Thickness(1, 0, 0, 0));
                p.SetResourceReference(Block.BorderBrushProperty, "Accent");
            }
        }
        p.Inlines.Clear();
        foreach (var (start, length, look, link) in line.Runs(head || quote ? read.Mark.Length : 0)) p.Inlines.Add(Piece(line.Text.Substring(start, length), look, link));
    }

    private static Run Piece(string text, Looks look, string? link)
    {
        var r = new Run(text);
        if ((look & Looks.Bold) != 0) r.FontWeight = FontWeights.Bold;
        if ((look & Looks.Italic) != 0) r.FontStyle = FontStyles.Italic;
        if ((look & Looks.Mono) != 0) r.FontFamily = MonoFace;
        if ((look & Looks.Hidden) != 0) r.Background = Covered;
        if ((look & (Looks.Under | Looks.Struck)) != 0) r.TextDecorations = Lines(look);
        if (link != null) { r.SetValue(UrlProperty, link); r.SetResourceReference(TextElement.ForegroundProperty, "Accent"); }
        return r;
    }

    private static TextDecorationCollection Lines(Looks look)
    {
        var all = new TextDecorationCollection();
        if ((look & Looks.Under) != 0) all.Add(TextDecorations.Underline);
        if ((look & Looks.Struck) != 0) all.Add(TextDecorations.Strikethrough);
        return all;
    }

    private static Looks LookOf(Inline r, Paragraph p)
    {
        // what isn't handed down by itself is looked for in all it is in
        TextDecorationCollection? lines = null;
        bool covered = false;
        for (DependencyObject? d = r; d is Inline i && !ReferenceEquals(d, p); d = i.Parent)
        {
            if (lines == null && i.ReadLocalValue(Inline.TextDecorationsProperty) != DependencyProperty.UnsetValue) lines = i.TextDecorations;
            covered |= i.Background is SolidColorBrush b && b.Color == Covered.Color;
        }
        return LookOf(r.FontWeight, r.FontStyle, r.FontFamily, lines, covered);
    }

    private static Looks LookOf(FontWeight weight, FontStyle style, FontFamily face, TextDecorationCollection? lines, bool covered) =>
        (weight.ToOpenTypeWeight() >= 700 ? Looks.Bold : 0) | (style == FontStyles.Italic ? Looks.Italic : 0) | (face.Source == MonoFace.Source ? Looks.Mono : 0) | (covered ? Looks.Hidden : 0)
        | (lines?.Any(l => l.Location == TextDecorationLocation.Underline) == true ? Looks.Under : 0) | (lines?.Any(l => l.Location == TextDecorationLocation.Strikethrough) == true ? Looks.Struck : 0);

    // ---------------------------------------------------------------- places

    private static int LengthOf(Paragraph p) => Pieces(p.Inlines).Sum(r => r is Run run ? run.Text.Length : 1);

    private TextPointer PointerAt(int offset)
    {
        foreach (var p in Paragraphs)
        {
            int sign = SignOf(p).Length, length = LengthOf(p);
            if (offset > sign + length) { offset -= sign + length + 1; continue; }
            int left = Math.Max(0, offset - sign);
            foreach (var r in Pieces(p.Inlines))
            {
                int n = r is Run run ? run.Text.Length : 1;
                if (left <= n) return r is Run ? r.ContentStart.GetPositionAtOffset(left) ?? r.ContentEnd : left == 0 ? r.ElementStart : r.ElementEnd;
                left -= n;
            }
            return p.ContentEnd;
        }
        return Document.ContentEnd;
    }

    private int OffsetOf(TextPointer at)
    {
        int offset = 0;
        foreach (var p in Paragraphs)
        {
            int sign = SignOf(p).Length;
            if (at.CompareTo(p.ContentStart) <= 0) return offset + sign;
            if (at.CompareTo(p.ContentEnd) > 0) { offset += sign + LengthOf(p) + 1; continue; }
            offset += sign;
            foreach (var r in Pieces(p.Inlines))
            {
                if (at.CompareTo(r.ContentStart) <= 0) break;
                if (r is not Run run) { offset++; continue; }
                if (at.CompareTo(r.ContentEnd) >= 0) { offset += run.Text.Length; continue; }
                return offset + r.ContentStart.GetOffsetToPosition(at);
            }
            return offset;
        }
        return Math.Max(0, offset - 1);
    }

    // ================================================================ changing it

    /// <summary>The text becomes this one: the lines that differ are written again.</summary>
    private void Apply(RichText next, int start, int length = 0)
    {
        if (next.Length > Most) return;
        var now = Value.Lines();
        var then = next.Lines();
        var blocks = Paragraphs.ToList();
        // ("# " just typed is letters yet: the same text, and still to become a heading)
        bool Stands(int i, RichText line) => now[i].Same(line) && SignOf(blocks[i]) == Unseen(NoteText.Read(line.Text).Kind);
        _own = true;
        BeginChange();
        try
        {
            if (blocks.Count != now.Length || blocks.Count != Document.Blocks.Count) { Document.Blocks.Clear(); (blocks, now) = ([], []); }   // something of another kind has got in
            int top = 0, tail = 0, least = Math.Min(now.Length, then.Length);
            while (top < least && Stands(top, then[top])) top++;
            while (tail < least - top && Stands(now.Length - tail - 1, then[^(tail + 1)])) tail++;
            int old = now.Length - tail, made = then.Length - tail;
            for (int i = top; i < made; i++)
            {
                if (i < old) { Fill(blocks[i], then[i]); continue; }
                var p = new Paragraph();
                Fill(p, then[i]);
                if (i > 0 && blocks.Count >= i) Document.Blocks.InsertAfter(blocks[i - 1], p); else Document.Blocks.Add(p);
                blocks.Insert(i, p);
            }
            for (int i = Math.Max(top, made); i < old; i++) Document.Blocks.Remove(blocks[i]);
            Select(start, length);
        }
        finally { EndChange(); _own = false; (_value, _chosen) = (null, null); }
        Edited?.Invoke();
        if (IsLoaded) Dispatcher.BeginInvoke(() => { if (IsKeyboardFocusWithin) Selection.Start.Paragraph?.BringIntoView(); }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>What a look is for: what is chosen, or the word the caret is in; nothing: what is typed next.</summary>
    private (int Start, int Length) Meant(RichText t)
    {
        int start = Start, length = Chosen;
        return length > 0 ? (start, length) : t.WordAt(start);
    }

    public bool Has(Looks look)
    {
        var t = Value;
        var (start, length) = Meant(t);
        return length > 0 ? t.Is(start, length, look) : (Next & look) != 0;
    }

    /// <summary>What is chosen gets this look, or loses it if all of it has it.</summary>
    public void Toggle(Looks look)
    {
        var t = Value;
        var (start, length) = Meant(t);
        if (length == 0) { Next ^= look; return; }
        bool kept = Chosen > 0;
        int caret = Start;
        Apply(t.Make(start, length, look, !t.Is(start, length, look)), kept ? start : caret, kept ? length : 0);
    }

    /// <summary>How what is typed next will look.</summary>
    private Looks Next
    {
        get
        {
            // letters of several looks are chosen: they have none in common, WPF says so with a value of no kind at all
            T Common<T>(DependencyProperty of, T else_) => Selection.GetPropertyValue(of) is T all ? all : else_;
            return LookOf(Common(TextElement.FontWeightProperty, FontWeights.Normal), Common(TextElement.FontStyleProperty, FontStyles.Normal), Common(TextElement.FontFamilyProperty, FontFamily),
                Selection.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection, Selection.GetPropertyValue(TextElement.BackgroundProperty) is SolidColorBrush b && b.Color == Covered.Color);
        }
        set
        {
            var change = Next ^ value;
            if ((change & Looks.Bold) != 0) Selection.ApplyPropertyValue(TextElement.FontWeightProperty, (value & Looks.Bold) != 0 ? FontWeights.Bold : Selection.Start.Paragraph?.FontWeight ?? FontWeights.Normal);
            if ((change & Looks.Italic) != 0) Selection.ApplyPropertyValue(TextElement.FontStyleProperty, (value & Looks.Italic) != 0 ? FontStyles.Italic : FontStyles.Normal);
            if ((change & Looks.Mono) != 0) Selection.ApplyPropertyValue(TextElement.FontFamilyProperty, (value & Looks.Mono) != 0 ? MonoFace : FontFamily);
            if ((change & Looks.Hidden) != 0) Selection.ApplyPropertyValue(TextElement.BackgroundProperty, (value & Looks.Hidden) != 0 ? Covered : null);
            if ((change & (Looks.Under | Looks.Struck)) != 0) Selection.ApplyPropertyValue(Inline.TextDecorationsProperty, Lines(value));
        }
    }

    /// <summary>Plain again: what is chosen, or the word there.</summary>
    public void Plain()
    {
        var t = Value;
        var (start, length) = Meant(t);
        if (length == 0) { Next = Looks.Plain; if (NoteText.Read(LineHere(t).Text).Kind is not (NoteText.Kind.Heading or NoteText.Kind.Quote)) return; }
        bool kept = Chosen > 0;
        var (made, from, n) = t.Bare(start, length);
        Apply(made, kept ? from : Math.Max(0, Start - (t.Length - made.Length)), kept ? n : 0);
    }

    private (int From, string Text) LineHere(RichText t)
    {
        var (from, to) = NoteText.LineAt(t.Text, Start);
        return (from, t.Text[from..to]);
    }

    public NoteText.Kind KindHere => NoteText.Read(LineHere(Value).Text).Kind;

    /// <summary>The lines there become items of this kind, or ordinary ones again.</summary>
    public void Mark(NoteText.Kind kind)
    {
        var (text, start, length) = NoteText.Mark(Value, Start, Chosen, kind);
        Apply(text, start, length);
    }

    /// <summary>A few words written in at the caret, with a space around them.</summary>
    public void Insert(string words)
    {
        var (text, at) = NoteText.Insert(Value, Start, words);
        Apply(text, at);
    }

    /// <summary>The address what is chosen leads to ("": to none), or the link the caret is in.</summary>
    public string LinkHere
    {
        get
        {
            var t = Value;
            int start = Start, length = Chosen;
            if (length == 0) (start, length) = t.LinkAround(start);
            return length > 0 ? t.LinkAt(start) ?? t.LinkAt(start + length - 1) ?? "" : "";
        }
    }

    /// <summary>What is chosen (or the link, the word there) leads to this address; null: nowhere any more. With nothing there the address itself is written in.</summary>
    public void SetLink(string? url)
    {
        var t = Value;
        int caret = Start, start = caret, length = Chosen;
        if (length == 0) (start, length) = t.LinkAround(caret) is { Length: > 0 } l ? l : t.WordAt(caret, edges: true);
        if (length == 0) { if (url != null) Apply(t.Put(caret, 0, RichText.Of(url, $"a0+{url.Length}={url}")), caret + url.Length); return; }
        Apply(t.Link(start, length, url), start + length);
    }

    // ================================================================ keys and the mouse

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled) return;
        var mods = Keyboard.Modifiers;
        bool ctrl = mods.HasFlag(ModifierKeys.Control), shift = mods.HasFlag(ModifierKeys.Shift);
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.Enter or Key.Back or Key.Space || ctrl) { WriteLate(); TurnSign(); }
        if (key == Key.Enter && !ctrl)
        {
            e.Handled = true;
            if (!ManyLines) { Entered?.Invoke(); return; }
            var t = Value;
            if (!shift && Entered != null && Chosen == 0 && NoteText.Read(LineHere(t).Text).Kind == NoteText.Kind.Text) { Entered(); return; }
            var next = Next;
            var (text, at) = NoteText.Enter(t, Start, Chosen);
            Apply(text, at);
            if (next != Looks.Plain && NoteText.LineAt(text.Text, at) is var (_, end) && end == at) Next = next;   // bold goes on in the new line
            return;
        }
        if (key == Key.Back && mods == ModifierKeys.None && Selection.IsEmpty)
        {
            // right behind a sign: it goes as a whole, and the line is an ordinary one
            var t = Value;
            var (from, line) = LineHere(t);
            int mark = NoteText.Read(line).Mark.Length;
            if (mark > 0 && Start == from + mark) { e.Handled = true; Apply(t.Put(from, mark, ""), from); }
            return;
        }
        if (key == Key.Space && !ctrl && BehindLink) { e.Handled = true; TypePlain(" "); return; }
        if (!ctrl || mods.HasFlag(ModifierKeys.Alt)) return;
        Action? act = (key, shift) switch
        {
            (Key.X, true) => () => Toggle(Looks.Struck), (Key.M, true) => () => Toggle(Looks.Mono), (Key.P, true) => () => Toggle(Looks.Hidden), (Key.N, true) => Plain,
            (Key.OemPeriod, true) when ManyLines => () => Mark(NoteText.Kind.Quote), (Key.K, false) => () => LinkAsked?.Invoke(), _ => null,
        };
        if (act == null) return;
        e.Handled = true;
        act();
    }

    /// <summary>The caret stands at the end of a link: what is typed there is no part of it.</summary>
    private bool BehindLink => Selection.IsEmpty && CaretPosition is { Parent: Run r } at && r.GetValue(UrlProperty) is string url && at.GetTextRunLength(LogicalDirection.Forward) == 0
        && (r.NextInline as Run)?.GetValue(UrlProperty) as string != url;

    private void TypePlain(string s)
    {
        var t = Value;
        int at = Start;
        Apply(t.Put(at, 0, s), at + s.Length);
    }

    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        base.OnPreviewTextInput(e);
        if (e.Handled || e.Text.Length == 0 || e.Text.Any(char.IsControl) || !BehindLink) return;
        e.Handled = true;
        TypePlain(e.Text);
    }

    /// <summary>A sign that has just been completed ("[] ", "- "), with what stands before it on its line, and where that line begins.</summary>
    private (int From, string Sign)? _sign;

    /// <summary>
    /// After a letter, or after several: on a busy computer all that was typed meanwhile comes in one piece, the space that completes a sign
    /// with the word behind it. The sign becomes what it stands for a moment later, not in the middle of the change that is told of.
    /// </summary>
    private void Typed(TextChangedEventArgs e)
    {
        if (_own || _filling) return;
        if (ManyLines && Selection.IsEmpty && e.UndoAction is not (UndoAction.Undo or UndoAction.Redo) && e.Changes.Count == 1 && e.Changes.First() is { AddedLength: > 0 } added
            && Document.ContentStart.GetPositionAtOffset(added.Offset) is { } first)
        {
            var t = Value;
            int at = Start, typed = OffsetOf(first);
            var (from, line) = LineHere(t);
            for (int end = Math.Max(typed - from, 0) + 1; end <= Math.Min(at - from, 11); end++)
                if (line[end - 1] == ' ' && NoteText.Typed(t, from + end) != null)
                {
                    _sign = (from, line[..end]);
                    Dispatcher.BeginInvoke(TurnSign, System.Windows.Threading.DispatcherPriority.Input);
                    break;
                }
        }
        Edited?.Invoke();
    }

    private void TurnSign()
    {
        if (_sign is not var (from, sign)) return;
        _sign = null;
        var t = Value;
        int end = from + sign.Length, caret = Start;
        if (caret < end || Chosen > 0 || string.CompareOrdinal(t.Text, from, sign, 0, sign.Length) != 0 || NoteText.Typed(t, end) is not { } made) return;   // changed meanwhile
        Apply(made.Text, made.At + caret - end);
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        if (e.Handled || BoxUnder(e.GetPosition(this)) is not { } box) return;
        e.Handled = true;
        var t = Value;
        int caret = Start;
        Apply(t.Put(box, 1, t.Text[box] == NoteText.Open ? NoteText.Done.ToString() : NoteText.Open.ToString()), caret);
    }

    /// <summary>The box under the pointer, if there is one.</summary>
    private int? BoxUnder(Point at)
    {
        if (GetPositionFromPoint(at, true) is not { } near) return null;
        var t = Value;
        if (NoteText.BoxAt(t.Text, OffsetOf(near)) is not { } box) return null;
        var left = PointerAt(box).GetCharacterRect(LogicalDirection.Forward);
        var right = PointerAt(box + 1).GetCharacterRect(LogicalDirection.Backward);
        return at.X >= left.X - 3 && at.X <= right.X + 3 && at.Y >= left.Top - 2 && at.Y <= left.Bottom + 2 ? box : null;
    }

    /// <summary>The right button chooses the word it is on, unless it is on what is chosen: what the menu then does is for that.</summary>
    protected override void OnPreviewMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseRightButtonDown(e);
        ChooseAt(e.GetPosition(this));
    }

    public void ChooseAt(Point p)
    {
        if (GetPositionFromPoint(p, true) is not { } at || !Selection.IsEmpty && Selection.Contains(at)) return;
        int offset = OffsetOf(at);
        var (start, length) = Value.WordAt(offset, edges: true);
        Select(length > 0 ? start : offset, length);
    }

    /// <summary>The caret where the pointer is.</summary>
    public void CaretTo(Point p) { if (GetPositionFromPoint(p, true) is { } at) CaretPosition = at; }

    // ================================================================ the clipboard

    /// <summary>Onto the clipboard: plain for any program, with its looks for those that take them, and as it is for a field like this one.</summary>
    public static bool Copy(RichText t)
    {
        t = t.Modern();
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, t.Bare());
        if (t.Format.Length > 0) data.SetData(DataFormats.Html, RichText.ForClipboard(t.Html()));
        data.SetData(OwnFormat, new MemoryStream(Encoding.UTF8.GetBytes(t.Format + "\n" + t.Text)));
        try { Clipboard.SetDataObject(data, copy: true); return true; }
        catch (Exception ex) when (ex is COMException or ExternalException) { Log.Write("copy: " + ex.Message); return false; }   // another program holds it this moment
    }

    private void Take(bool cut)
    {
        int start = Start, length = Chosen;
        if (length == 0) return;
        var t = Value;
        if (Copy(t.Slice(start, length)) && cut) Apply(t.Put(start, length, ""), start);
    }

    private void PasteHere()
    {
        if (Pasting?.Invoke() == true) return;
        RichText piece;
        try
        {
            if (Clipboard.GetDataObject() is not { } data) return;
            if (data.GetDataPresent(OwnFormat) && data.GetData(OwnFormat) is Stream own)
            {
                using var reader = new StreamReader(own, Encoding.UTF8);
                var both = reader.ReadToEnd().TrimEnd('\0');
                int end = both.IndexOf('\n');
                piece = end < 0 ? RichText.Of(both) : RichText.Of(both[(end + 1)..], both[..end]);
            }
            else if (data.GetData(DataFormats.UnicodeText) is string text) piece = RichText.Of(text);
            else return;
        }
        catch (Exception ex) when (ex is COMException or ExternalException or OutOfMemoryException) { Log.Write("paste: " + ex.Message); return; }
        Put(piece);
    }

    /// <summary>Written in place of what is chosen.</summary>
    public void Put(RichText piece)
    {
        if (!ManyLines && piece.Text.Contains('\n'))
        {
            var one = new RichText.Builder();
            foreach (var line in piece.Lines().Where(l => l.Text.Trim().Length > 0)) { if (one.Made().Length > 0) one.Add(" "); one.Add(line); }
            piece = one.Made();
        }
        var t = Value;
        int start = Start, length = Chosen, room = Most - (t.Length - length);
        if (piece.Length > room) piece = piece.Slice(0, Math.Max(0, room));
        Apply(t.Put(start, length, piece), start + piece.Length);
    }
}
