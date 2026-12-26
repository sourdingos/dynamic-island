using DynamicIsland.Services;
using Xunit;
using static DynamicIsland.Services.NoteText;

namespace DynamicIsland.Tests;

/// <summary>Own: lines to tick off, lists, days and links in a note's plain text.</summary>
public class NoteTextTests
{
    [Theory]
    [InlineData("☐ хлеб", Kind.Todo, "хлеб")]
    [InlineData("☑ молоко", Kind.Done, "молоко")]
    [InlineData("  • вложенный", Kind.Bullet, "вложенный")]
    [InlineData("12. двенадцатый", Kind.Number, "двенадцатый")]
    [InlineData("# План", Kind.Heading, "План")]
    [InlineData("> так сказано", Kind.Quote, "так сказано")]
    [InlineData(">5 штук", Kind.Text, ">5 штук")]
    [InlineData("☐ ", Kind.Todo, "")]
    [InlineData("обычная строка", Kind.Text, "обычная строка")]
    [InlineData("#тег не заголовок", Kind.Text, "#тег не заголовок")]
    [InlineData("2.5 кг муки", Kind.Text, "2.5 кг муки")]
    public void A_line_is_known_by_its_mark(string line, Kind kind, string text)
    {
        var l = Read(line);
        Assert.Equal((kind, text), (l.Kind, l.Text));
        Assert.Equal(line, l.Mark + l.Text);
    }

    [Fact]
    public void Ticking_changes_one_box_and_nothing_else()
    {
        const string note = "Купить\r\n☐ хлеб\r\n☑ молоко ☐\r\nконец";
        Assert.Equal("Купить\r\n☑ хлеб\r\n☑ молоко ☐\r\nконец", Tick(note, 1));
        Assert.Equal("Купить\r\n☐ хлеб\r\n☐ молоко ☐\r\nконец", Tick(note, 2));
        Assert.Equal(note, Tick(note, 0));    // no box there
        Assert.Equal(note, Tick(note, 9));    // no such line
        Assert.Equal((1, 2), Progress(note));
        Assert.Equal((0, 0), Progress("просто текст"));
        Assert.Null(BoxAt("текст ☐ посередине", 7));   // a box in the middle of words is not a line's own
        Assert.Equal(2, BoxAt("  ☐ внутри", 7));
    }

    private static (string, int) Enter(string text, int at, int length = 0) => NoteText.Enter(RichText.Of(text), at, length) is var (t, to) ? (t.Text, to) : default;

    [Fact]
    public void Enter_goes_on_with_the_list_and_ends_it()
    {
        Assert.Equal(("☐ хлеб\n☐ ", 9), Enter("☐ хлеб", 6));
        Assert.Equal(("☑ хлеб\n☐ ", 9), Enter("☑ хлеб", 6));   // the next one is still to do
        Assert.Equal(("9. а\n10. ", 9), Enter("9. а", 4));
        Assert.Equal(("• аб\n• вг", 7), Enter("• абвг", 4));    // in the middle: split in two
        Assert.Equal(("☐ хлеб\n", 7), Enter("☐ хлеб\r\n☐ ", 9));  // an empty one: the list is over
        Assert.Equal(("обычная\n", 8), Enter("обычная", 7));
        Assert.Equal(("\n☐ хлеб", 1), Enter("☐ хлеб", 0));      // before the mark: a line above it
        Assert.Equal(("# План\n", 7), Enter("# План", 6));      // after a heading come ordinary words
        Assert.Equal(("# Пл\n# ан", 7), Enter("# План", 4));
        Assert.Equal(("> раз\n> ", 8), Enter("> раз", 5));       // a quote goes on till an empty line
        Assert.Equal(("> раз\n", 6), Enter("> раз\n> ", 8));
        Assert.Equal(("☐ х\n☐ б", 6), Enter("☐ хлеб", 3, 2));   // what is chosen goes
    }

    [Theory]
    [InlineData("[] ", "☐ ")]
    [InlineData("[ ] ", "☐ ")]
    [InlineData("[x] ", "☑ ")]
    [InlineData("- [ ] ", "☐ ")]
    [InlineData("- ", "• ")]
    [InlineData("* ", "• ")]
    [InlineData("# ", "# ")]
    [InlineData("> ", "> ")]
    [InlineData("текст - ", null)]
    [InlineData("-- ", null)]
    public void What_is_typed_becomes_a_mark(string typed, string? mark)
    {
        var got = Typed(RichText.Of("первая\n" + typed), 7 + typed.Length);
        if (mark == null) Assert.Null(got); else Assert.Equal(("первая\n" + mark, 7 + mark.Length), (got!.Value.Text.Text, got.Value.At));
    }

    private static (string Text, int Start, int Length) Mark(string text, int start, int length, Kind kind) => NoteText.Mark(RichText.Of(text), start, length, kind) is var (t, from, n) ? (t.Text, from, n) : default;

    [Fact]
    public void A_button_marks_every_line_chosen_and_takes_the_marks_off_again()
    {
        const string three = "раз\nдва\n\nтри";
        var a = Mark(three, 0, three.Length, Kind.Todo);
        Assert.Equal("☐ раз\n☐ два\n\n☐ три", a.Text);
        Assert.Equal(three, Mark(a.Text, a.Start, a.Length, Kind.Todo).Text);
        Assert.Equal("1. раз\n2. два\n\n3. три", Mark(a.Text, a.Start, a.Length, Kind.Number).Text);
        Assert.Equal("> раз\n> два\n\n> три", Mark(a.Text, a.Start, a.Length, Kind.Quote).Text);
        // one line, the caret in it: it stays between the same letters, and what is chosen stays chosen
        var b = Mark("раз\nдва", 5, 0, Kind.Todo);
        Assert.Equal(("раз\n☐ два", 7, 0), b);
        Assert.Equal(("раз\nдва", 5, 0), Mark(b.Text, b.Start, b.Length, Kind.Todo));
        Assert.Equal(("# важно", 4, 3), Mark("важно", 2, 3, Kind.Heading));
        // a ticked one among them stays ticked
        Assert.Equal("☑ а\n☐ б", Mark("☑ а\nб", 0, 5, Kind.Todo).Text);
        Assert.Equal("☐ ", Mark("", 0, 0, Kind.Todo).Text);
    }

    [Fact]
    public void A_line_is_drawn_in_pieces()
    {
        var s = Spans(RichText.Of("Сдать **отчёт** до 24.12.2026 18:30, см. https://ya.ru/a?b=1. И *вот* ~~так~~"));
        Assert.Equal(["Сдать ", "отчёт", " до ", "24.12.2026 18:30", ", см. ", "https://ya.ru/a?b=1", ". И ", "вот", " ", "так"], s.Select(x => x.Text));
        Assert.Equal((Looks.Bold, Looks.Italic, Looks.Struck), (s[1].Look, s[7].Look, s[9].Look));
        Assert.Equal((new DateTime(2026, 12, 24, 18, 30, 0), true), (s[3].When!.Value, s[3].Timed));
        Assert.Equal("https://ya.ru/a?b=1", s[5].Link);
        Assert.Equal("Сдать отчёт до 24.12.2026", Plain("☐ Сдать **отчёт** до 24.12.2026"));
        // a link partly bold is still that link; in program text there are neither links nor days
        s = Spans(RichText.Of("на https://ya.ru/a и 24.12.2026", "b0+10 m20+10"));
        Assert.Equal([("на ", null), ("https:/", "https://ya.ru/a"), ("/ya.ru/a", "https://ya.ru/a"), (" и", null), (" 24.12.202", null), ("6", null)], s.Select(x => (x.Text, x.Link)));
        Assert.DoesNotContain(s, x => x.When != null);
        // words with a link of their own
        s = Spans(RichText.Of("наш сайт", "a4+4=https://ya.ru"));
        Assert.Equal([new Span("наш "), new Span("сайт", Link: "https://ya.ru")], s);
    }

    [Theory]
    [InlineData("версия 2.10 вышла")]
    [InlineData("в 2.5 раза")]
    [InlineData("31.02.2026")]
    [InlineData("адрес 10.12.2026.1")]
    [InlineData("2 * 3 * 4")]
    [InlineData("**")]
    public void What_only_looks_like_a_day_or_a_style_is_left_alone(string text) => Assert.Equal([new Span(text)], Spans(RichText.Of(text)));

    [Fact]
    public void A_day_written_in_is_found_again()
    {
        var when = new DateTime(2027, 1, 5, 9, 5, 0);
        var (text, at) = Insert(RichText.Of("☐ врач"), 6, DayText(when, true));
        Assert.Equal("☐ врач 05.01.2027 09:05 ", text.Text);
        Assert.Equal(text.Length, at);
        Assert.Equal(when, Spans(text).First(s => s.When != null).When);
        Assert.False(Spans(RichText.Of(DayText(when, false)))[0].Timed);
    }
}
