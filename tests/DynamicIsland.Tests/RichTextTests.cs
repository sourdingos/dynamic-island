using DynamicIsland.Services;
using Xunit;
using static DynamicIsland.Services.RichText;

namespace DynamicIsland.Tests;

/// <summary>Own: a text and how its letters look: kept, changed, taken off again.</summary>
public class RichTextTests
{
    [Fact]
    public void Looks_are_kept_in_a_few_words()
    {
        const string format = "b0+5 b8+2 i3+6 h6+2 a6+4=https://ya.ru/?q=1";
        var t = Of("очень важно", format);
        Assert.Equal(format, t.Format);
        Assert.Equal((Looks.Bold | Looks.Italic, null), (t.LookAt(4), t.LinkAt(4)));
        Assert.Equal((Looks.Italic | Looks.Hidden, "https://ya.ru/?q=1"), (t.LookAt(6), t.LinkAt(6)));
        Assert.Equal("", Of("просто").Format);
        // outside the text, not understood, not to be opened: left out
        Assert.Equal("b2+2", Of("абвг", "b2+40 i9+3 z0+2 чушь b a0+2=file:///c:/x.exe a0+2=javascript:1 a0+2").Format);
        // line ends of Windows: the letters keep their looks
        Assert.Equal(("а\nбв", "b2+1"), (Of("а\r\nбв", "b3+1").Text, Of("а\r\nбв", "b3+1").Format));
    }

    [Fact]
    public void A_look_is_put_on_and_taken_off()
    {
        var t = Of("☐ очень важно\n\nи это");
        var b = t.Make(0, t.Length, Looks.Bold, true);
        Assert.Equal("b2+11 b15+5", b.Format);   // not the box, not the line ends
        Assert.True(b.Is(0, 13, Looks.Bold) == false && b.Is(2, 11, Looks.Bold));
        Assert.Equal("b2+6 b15+5", b.Make(8, 5, Looks.Bold, false).Format);
        var two = b.Make(8, 5, Looks.Italic, true).Make(8, 5, Looks.Under, true);
        Assert.Equal("b2+11 b15+5 i8+5 u8+5", two.Format);
        var plain = two.Bare(8, 5);
        Assert.Equal(("b2+6 b15+5", 8, 5), (plain.Text.Format, plain.Start, plain.Length));
        // plain takes a heading's and a quote's sign away too, a box stays
        plain = Of("# Заголовок\n> цитата\n☐ дело", "b4+3").Bare(4, 16);
        Assert.Equal(("Заголовок\nцитата\n☐ дело", "", 2, 14), (plain.Text.Text, plain.Text.Format, plain.Start, plain.Length));
    }

    [Fact]
    public void Looks_move_with_their_letters()
    {
        var t = Of("один два три", "b5+3 a9+3=https://ya.ru");
        Assert.Equal("b7+3 a11+3=https://ya.ru", t.Put(0, 0, "и ").Format);
        Assert.Equal("b5+1 b8+2 a11+3=https://ya.ru", t.Put(6, 0, "--").Format);
        Assert.Equal("a5+3=https://ya.ru", t.Put(5, 4, "").Format);
        Assert.Equal("b0+2", t.Slice(5, 2).Format);
        Assert.Equal(t.Format, Join(t.Lines()).Format);
        var lines = Of("раз\nдва\nтри", "b0+3 i4+3 u8+3").Lines();
        Assert.Equal(["b0+3", "i0+3", "u0+3"], lines.Select(l => l.Format));
        Assert.Equal(("раз\nтри", "b0+3 u4+3"), (Join([lines[0], lines[2]]).Text, Join([lines[0], lines[2]]).Format));
    }

    [Fact]
    public void Links()
    {
        var t = Of("см. наш сайт").Link(4, 8, "https://ya.ru");
        Assert.Equal("a4+8=https://ya.ru", t.Format);
        Assert.Equal((4, 8), t.LinkAround(6));
        Assert.Equal((4, 8), t.LinkAround(12));   // right behind it
        Assert.Equal(0, t.LinkAround(1).Length);
        Assert.Equal("", t.Link(4, 8, null).Format);
        Assert.Equal("https://ya.ru", Address(" ya.ru "));
        Assert.Equal("https://ya.ru/a%20b", Address("https://ya.ru/a b"));
        Assert.Equal("http://localhost:8080/x", Address("http://localhost:8080/x"));
        foreach (var bad in new[] { "", "просто слова", "слово", "file:///c:/x.exe", "javascript:alert(1)", "ms-settings:display" }) Assert.Null(Address(bad));
    }

    [Theory]
    [InlineData("**жирный** и *курсив*, ~~нет~~", "жирный и курсив, нет", "b0+6 i9+6 s17+3")]
    [InlineData("**~~оба~~**", "оба", "b0+3 s0+3")]
    [InlineData("***оба***", "оба", "b0+3 i0+3")]
    [InlineData("**раз** и **два**, ~~три~~ ~~четыре~~", "раз и два, три четыре", "b0+3 b6+3 s11+3 s15+6")]
    [InlineData("**а\nб**", "**а\nб**", "")]                                    // not over a line's end
    [InlineData("2 * 3 * 4 и ** пусто **", "2 * 3 * 4 и ** пусто **", "")]
    [InlineData("https://ya.ru/*a*/~~b~~", "https://ya.ru/*a*/~~b~~", "")]     // an address is left whole
    public void Old_marks_become_looks(string old, string text, string format)
    {
        var t = Of(old).Modern();
        Assert.Equal((text, format), (t.Text, t.Format));
        Assert.True(t.Same(t.Modern()));
    }

    [Fact]
    public void Program_text_keeps_its_stars()
    {
        var t = Of("a**b**c и **это**", "m0+7");
        Assert.Equal(("a**b**c и это", "b10+3 m0+7"), (t.Modern().Text, t.Modern().Format));
    }

    [Fact]
    public void The_word_there()
    {
        var t = Of("очень важно");
        Assert.Equal((6, 5), t.WordAt(8));
        Assert.Equal(0, t.WordAt(5).Length);        // at its edge a look is for what is typed next
        Assert.Equal((0, 5), t.WordAt(5, edges: true));
        Assert.Equal((6, 5), t.WordAt(6, edges: true));
        Assert.Equal(0, Of("").WordAt(0, edges: true).Length);
    }

    [Fact]
    public void For_other_programs()
    {
        var t = Of("# План\n☐ хлеб & соль\n> сказано", "b8+7 a24+3=https://ya.ru/?a=1&b=2");
        Assert.Equal(string.Join(Environment.NewLine, "План", "☐ хлеб & соль", "сказано"), t.Bare());
        Assert.Equal("<h3>План</h3><div>☐<b> хлеб &amp;</b> соль</div><blockquote>с<a href=\"https://ya.ru/?a=1&amp;b=2\">каз</a>ано</blockquote>", t.Html());
        var clip = ForClipboard("<b>да</b>");
        int At(string name) => int.Parse(clip[(clip.IndexOf(name + ":", StringComparison.Ordinal) + name.Length + 1)..][..10]);
        var bytes = System.Text.Encoding.UTF8.GetBytes(clip);
        Assert.Equal("<b>да</b>", System.Text.Encoding.UTF8.GetString(bytes[At("StartFragment")..At("EndFragment")]));
        Assert.True(System.Text.Encoding.UTF8.GetString(bytes[At("StartHTML")..]).StartsWith("<html>", StringComparison.Ordinal));
        Assert.Equal(bytes.Length, At("EndHTML"));
    }
}
