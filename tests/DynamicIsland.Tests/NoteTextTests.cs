using DynamicIsland.Services;
using Xunit;
using static DynamicIsland.Services.NoteText;

namespace DynamicIsland.Tests;

/// <summary>Own: lines to tick off, lists, days and a little style in a note's plain text.</summary>
public class NoteTextTests
{
    [Theory]
    [InlineData("☐ хлеб", Kind.Todo, "хлеб")]
    [InlineData("☑ молоко", Kind.Done, "молоко")]
    [InlineData("  • вложенный", Kind.Bullet, "вложенный")]
    [InlineData("12. двенадцатый", Kind.Number, "двенадцатый")]
    [InlineData("# План", Kind.Heading, "План")]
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
        Assert.Null(TickAt("текст ☐ посередине", 7));   // a box in the middle of words is not a line's own
    }

    [Fact]
    public void Enter_goes_on_with_the_list_and_ends_it()
    {
        string nl = Environment.NewLine;
        Assert.Equal(($"☐ хлеб{nl}☐ ", 6 + nl.Length + 2), Enter("☐ хлеб", 6));
        Assert.Equal(($"☑ хлеб{nl}☐ ", 6 + nl.Length + 2), Enter("☑ хлеб", 6));   // the next one is still to do
        Assert.Equal(($"9. а{nl}10. ", 4 + nl.Length + 4), Enter("9. а", 4));
        Assert.Equal(($"• аб{nl}• вг", 4 + nl.Length + 2), Enter("• абвг", 4));    // in the middle: split in two
        Assert.Equal(("☐ хлеб\r\n", 8), Enter("☐ хлеб\r\n☐ ", 10));                // an empty one: the list is over
        Assert.Null(Enter("обычная", 7));
        Assert.Null(Enter("# План", 6));
        Assert.Null(Enter("☐ хлеб", 0));   // before the mark: a line above it
    }

    [Theory]
    [InlineData("[] ", "☐ ")]
    [InlineData("[ ] ", "☐ ")]
    [InlineData("[x] ", "☑ ")]
    [InlineData("- [ ] ", "☐ ")]
    [InlineData("- ", "• ")]
    [InlineData("* ", "• ")]
    [InlineData("текст - ", null)]
    [InlineData("-- ", null)]
    public void What_is_typed_becomes_a_mark(string typed, string? mark)
    {
        var got = Typed("первая\n" + typed, 7 + typed.Length);
        if (mark == null) Assert.Null(got); else Assert.Equal(("первая\n" + mark, 7 + mark.Length), got);
    }

    [Fact]
    public void A_button_marks_every_line_chosen_and_takes_the_marks_off_again()
    {
        const string three = "раз\r\nдва\r\n\r\nтри";
        var a = NoteText.Mark(three, 0, three.Length, Kind.Todo);
        Assert.Equal("☐ раз\r\n☐ два\r\n\r\n☐ три", a.Text);
        Assert.Equal(three, NoteText.Mark(a.Text, a.Start, a.Length, Kind.Todo).Text);
        Assert.Equal("1. раз\r\n2. два\r\n\r\n3. три", NoteText.Mark(a.Text, a.Start, a.Length, Kind.Number).Text);
        // one line, the caret in it: it stays between the same letters
        var b = NoteText.Mark("раз\r\nдва", 6, 0, Kind.Todo);
        Assert.Equal(("раз\r\n☐ два", 8, 0), b);
        Assert.Equal(("раз\r\nдва", 6, 0), NoteText.Mark(b.Text, b.Start, b.Length, Kind.Todo));
        // a ticked one among them stays ticked
        Assert.Equal("☑ а\n☐ б", NoteText.Mark("☑ а\nб", 0, 5, Kind.Todo).Text);
        Assert.Equal("☐ ", NoteText.Mark("", 0, 0, Kind.Todo).Text);
    }

    [Fact]
    public void Style_is_put_round_the_words_and_taken_off()
    {
        var bold = Wrap("очень важно", 6, 5, "**");
        Assert.Equal(("очень **важно**", 8, 5), bold);
        Assert.Equal(("очень важно", 6, 5), Wrap(bold.Text, bold.Start, bold.Length, "**"));
        Assert.Equal("очень **важно**", Wrap("очень важно", 8, 0, "**").Text);   // nothing chosen: the word there
        Assert.Equal("~~а б~~ ", Wrap("а б ", 0, 4, "~~").Text);                 // no space inside the marks
    }

    [Fact]
    public void A_line_is_drawn_in_pieces()
    {
        var s = Spans("Сдать **отчёт** до 24.12.2026 18:30, см. https://ya.ru/a?b=1. И *вот* ~~так~~");
        Assert.Equal(["Сдать ", "отчёт", " до ", "24.12.2026 18:30", ", см. ", "https://ya.ru/a?b=1", ". И ", "вот", " ", "так"], s.Select(x => x.Text));
        Assert.True(s[1].Bold && s[7].Italic && s[9].Struck);
        Assert.Equal((new DateTime(2026, 12, 24, 18, 30, 0), true), (s[3].When!.Value, s[3].Timed));
        Assert.Equal("https://ya.ru/a?b=1", s[5].Link);
        Assert.Equal("Сдать отчёт до 24.12.2026", Plain("☐ Сдать **отчёт** до 24.12.2026"));
    }

    [Theory]
    [InlineData("версия 2.10 вышла")]
    [InlineData("в 2.5 раза")]
    [InlineData("31.02.2026")]
    [InlineData("адрес 10.12.2026.1")]
    [InlineData("2 * 3 * 4")]
    [InlineData("**")]
    public void What_only_looks_like_a_day_or_a_style_is_left_alone(string text) => Assert.Equal([new Span(text)], Spans(text));

    [Fact]
    public void A_day_written_in_is_found_again()
    {
        var when = new DateTime(2027, 1, 5, 9, 5, 0);
        var (text, at) = Insert("☐ врач", 6, DayText(when, true));
        Assert.Equal("☐ врач 05.01.2027 09:05 ", text);
        Assert.Equal(text.Length, at);
        Assert.Equal(when, Spans(Read(text).Text).First(s => s.When != null).When);
        Assert.False(Spans(DayText(when, false))[0].Timed);
    }
}
