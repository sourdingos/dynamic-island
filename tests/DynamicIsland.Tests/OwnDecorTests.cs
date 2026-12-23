using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;
using DynamicIsland.Views;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>What hangs round the pill and what moves inside the island.</summary>
public class OwnDecorTests
{
    private static void Sta(Action body)
    {
        Exception? wrong = null;
        var t = new Thread(() => { try { body(); } catch (Exception e) { wrong = e; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (wrong != null) throw new InvalidOperationException(wrong.Message, wrong);
    }

    /// <summary>Hung round a pill of this size, as the island hangs it. The pill in its coordinates starts at (30, 14).</summary>
    private static GarlandView Hung(string kind, double width, double height, bool docked = false, bool noRoom = false, double corner = 1000)
    {
        var v = new GarlandView { Margin = new Thickness(-30, -14, -30, -72), Kind = kind, Docked = docked, NoStrands = noRoom, Corner = corner };
        v.Round(new Size(width, height));
        v.Measure(new Size(width, height));
        v.Arrange(new Rect(0, 0, width, height));
        v.UpdateLayout();
        return v;
    }

    [Fact]
    public void Every_day_of_the_year_has_a_decoration_there_is()
    {
        var had = new HashSet<string>();
        for (var d = new DateTime(2028, 1, 1); d.Year == 2028; d = d.AddDays(1))   // a leap year
        {
            var kind = DecorDays.For(d);
            Assert.True(kind == DecorDays.NewYearGarland || GarlandView.Decors.Contains(kind), $"{d:d}: {kind}");
            Assert.Equal(NewYear.InSeason(d), kind == DecorDays.NewYearGarland);
            had.Add(kind);
        }
        Assert.Equal("hearts", DecorDays.For(new DateTime(2027, 2, 14)));
        Assert.Equal("halloween", DecorDays.For(new DateTime(2027, 10, 31)));
        Assert.Equal(7, had.Count);
    }

    [Fact]
    public void Nothing_that_moves_goes_over_the_pills_words() => Sta(() =>
    {
        foreach (var kind in GarlandView.Decors)
            foreach (var (w, h, docked, noRoom) in new[] { (180.0, 36.0, false, false), (180, 36, true, false), (180, 36, false, true), (118, 30, false, false), (520, 36, false, false), (420, 56, true, false) })
            {
                var v = Hung(kind, w, h, docked, noRoom);
                var pill = new Rect(30, 14, w, h);
                var words = pill;
                words.Inflate(-8, -5);   // the letters are nowhere nearer to the rim
                Assert.True(v.Builds > 0, kind);
                foreach (var m in v.Movers)
                {
                    Assert.InRange(m.Phase, 0, 1);
                    Assert.InRange(m.Seconds, 0.5, 30);
                    for (double u = 0; u < 1; u += 0.013)
                    {
                        var p = m.Way(u);
                        Assert.True(p.Strength is >= -0.001 and <= 1.001, $"{kind}: strength {p.Strength} at {u}");
                        if (p.Strength > 0.05) Assert.False(words.Contains(p.X, p.Y), $"{kind} {w}x{h} docked {docked} no room {noRoom}: over the words at {p.X:0},{p.Y:0} (the pill is {pill})");
                        Assert.InRange(p.Y, -20, h + 14 + 80);
                        Assert.InRange(p.X, -10, w + 70);
                    }
                }
                foreach (var g in v.Glows) Assert.False(words.Contains(g.At), $"{kind}: a light over the words");
            }
    });

    [Fact]
    public void What_goes_round_and_round_never_jumps_in_sight() => Sta(() =>
    {
        foreach (var kind in GarlandView.Decors)
            foreach (var docked in new[] { false, true })
                foreach (var m in Hung(kind, 200, 36, docked).Movers)
                {
                    var (end, start) = (m.Way(1), m.Way(0));
                    bool same = Math.Abs(end.X - start.X) < 4 && Math.Abs(end.Y - start.Y) < 4 && Math.Abs(end.Strength - start.Strength) < 0.1;
                    Assert.True(same || end.Strength < 0.03 && start.Strength < 0.03, $"{kind} docked {docked}: from {end} to {start}");
                }
    });

    [Fact]
    public void Squarer_corners_have_their_garland_round_them() => Sta(() =>
    {
        // the lights keep to the rim of the shape that is there, not of a pill
        foreach (var kind in GarlandView.Kinds)
        {
            var v = Hung(kind, 200, 40, corner: 6);
            var rim = new RectangleGeometry(new Rect(30, 14, 200, 40), 6, 6);
            foreach (var g in v.Glows.Where(g => g.At.Y < 54))   // …and those on its strands lower
                Assert.False(rim.FillContains(g.At, -3, ToleranceType.Absolute), $"{kind}: a light inside the island at {g.At}");
        }
    });

    [Fact]
    public void The_colours_can_be_chosen_for_what_is_made_of_light() => Sta(() =>
    {
        var red = Colors.Red;
        foreach (var kind in GarlandView.Decors)
        {
            var v = Hung(kind, 200, 36);
            int built = v.Builds;
            v.Tint = [red];
            v.UpdateLayout();
            Assert.True(v.Builds > built, kind);
            if (!GarlandView.Tinted(kind)) continue;
            var colours = v.Glows.Select(g => g.Color).Concat(v.Bars.Select(b => b.Color)).Concat(v.Movers.SelectMany(m => m.Picture).Where(b => b.Form == GarlandView.Form.Light).Select(b => b.Color)).ToList();
            if (kind != "bubbles") Assert.NotEmpty(colours);
            foreach (var c in colours) Assert.True(c.R > 200 && c.R >= c.G && c.R >= c.B, $"{kind}: {c}");   // red, or red gone white in the middle
        }
    });

    [Fact]
    public void The_bars_are_as_long_as_the_sound_is_loud() => Sta(() =>
    {
        var v = Hung("music", 200, 36);
        Assert.NotEmpty(v.Bars);
        Assert.All(v.Bars, b => Assert.Equal(GarlandView.BarLeast, v.BarLength(b)));   // silence
        v.Sound = [1, 0.5f, 0, 0];
        Assert.All(v.Bars, b => Assert.InRange(v.BarLength(b), GarlandView.BarLeast, GarlandView.BarMost));
        Assert.Equal(GarlandView.BarMost, v.Bars.Max(v.BarLength));                   // the bass is in the middle…
        Assert.InRange(v.Bars.MaxBy(v.BarLength).At.X, 80, 180);
    });

    [Fact]
    public void Every_background_draws_something_and_keeps_the_middle_readable() => Sta(() =>
    {
        foreach (var kind in SeasonView.Scenes)
        {
            Assert.True(SeasonView.Known(kind));
            var v = new SeasonView { Kind = kind, Width = 400, Height = 300, Level = 0.5 };
            v.Measure(new Size(400, 300));
            v.Arrange(new Rect(0, 0, 400, 300));
            for (int i = 0; i < 30; i++) v.Step(0.05);
            v.UpdateLayout();
            var bmp = new RenderTargetBitmap(400, 300, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(v);
            var px = new byte[400 * 300 * 4];
            bmp.CopyPixels(px, 1600, 0);
            long seen = 0, light = 0;
            for (int i = 0; i < px.Length; i += 4) { if (px[i + 3] > 12) seen++; if (px[i] + px[i + 1] + px[i + 2] > 3 * 190) light++; }
            Assert.True(seen > 1500, $"{kind}: {seen} points drawn");
            Assert.True(light < px.Length / 4 * 0.06, $"{kind}: {light} points too light for white letters");   // on a black island
        }
        Assert.False(SeasonView.Known("no such thing"));
    });

    [Fact]
    public void A_colours_kin_are_near_it()
    {
        foreach (var hex in new uint[] { 0xFF375F, 0x30D158, 0x0A84FF, 0xFFD60A, 0x808080, 0x000000, 0xFFFFFF, 0x9A6324 })
        {
            var c = Color.FromRgb((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);
            var (h, s, v) = ColorTools.ToHsv(c);
            Assert.InRange(h, 0, 360);
            var back = ColorTools.FromHsv(h, s, v);
            Assert.True(Math.Abs(back.R - c.R) <= 1 && Math.Abs(back.G - c.G) <= 1 && Math.Abs(back.B - c.B) <= 1, $"{c} came back as {back}");
            var kin = ColorTools.Kin(c);
            Assert.Equal(3, kin.Length);
            Assert.Equal(c, kin[0]);
            if (s < 0.2) continue;
            foreach (var other in kin) { double far = Math.Abs(ColorTools.ToHsv(other).H - h); Assert.InRange(Math.Min(far, 360 - far), 0, 45); }
        }
        Assert.Equal(7, ColorTools.Rainbow.Distinct().Count());
    }

    [Theory]
    [InlineData("\"on\"", YandexLike.Answer.On)]
    [InlineData("\"off\"", YandexLike.Answer.Off)]
    [InlineData("\"none\"", YandexLike.Answer.NoButton)]
    [InlineData("null", YandexLike.Answer.NoButton)]
    [InlineData(null, YandexLike.Answer.NoButton)]
    public void The_players_answer_is_read(string? json, YandexLike.Answer answer) => Assert.Equal(answer, YandexLike.Read(json));
}
