using DynamicIsland;
using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>Pictures to share: how the covers stand on them, and the words that go with a number.</summary>
public class OwnShareTests
{
    [Fact]
    public void Covers_stay_on_the_picture()
    {
        static double Under(double wide) => Math.Clamp(wide * 0.108, 17, 29) * 2.57 + 11;
        foreach (var (w, h) in new[] { (960.0, 770.0), (960, 1610), (1800, 830), (400, 300) })
            foreach (int n in new[] { 1, 2, 3, 4, 5, 7, 10, 16, 25, 42, 70, 300 })
            {
                var (cols, wide, seen) = SharePicture.Covers(w, h, n, 26, Under);
                int rows = (seen + cols - 1) / cols;
                Assert.InRange(seen, 1, n);
                Assert.True(cols * wide + (cols - 1) * 26 <= w + 0.01, $"{w}×{h}, {n}: {cols} of {wide:0} are too wide");
                Assert.True(rows * (wide * 1.38 + Under(wide)) + (rows - 1) * 26 <= h + 1.5, $"{w}×{h}, {n}: {rows} rows of {wide:0} are too high");
                Assert.True(wide >= 100 || seen == 1, $"{w}×{h}, {n}: covers of {wide:0} can't be made out");
            }
    }

    [Fact]
    public void With_no_height_set_nobody_is_left_out()
    {
        for (int n = 1; n <= 70; n++)
        {
            var (cols, wide, seen) = SharePicture.Covers(960, 0, n, 26, _ => 70);
            Assert.Equal(n, seen);
            Assert.True(cols * wide + (cols - 1) * 26 <= 960.01 && wide >= 90);
        }
        Assert.Equal(70, SharePicture.Covers(960, 0, 400, 26, _ => 70).Seen);
    }

    [Fact]
    public void Many_rows_make_the_picture_wider_not_a_strip()
    {
        ShareGroup Row(int titles) => new("x", "", [.. Enumerable.Range(0, titles).Select(i => new ShareTitle("t" + i, "", ""))]);
        Assert.Equal((1080, 0), SharePicture.SizeOf(new ShareSheet { Groups = [Row(3), Row(0), Row(2), Row(4)] }));
        Assert.Equal((1350, 0), SharePicture.SizeOf(new ShareSheet { Groups = [Row(3), Row(1), Row(2), Row(4)] }));
        Assert.Equal((1920, 1080), SharePicture.SizeOf(new ShareSheet { Shape = "wide" }));
    }

    [Theory]
    [InlineData(1, "1 игра"), InlineData(2, "2 игры"), InlineData(5, "5 игр"), InlineData(11, "11 игр"), InlineData(12, "12 игр"), InlineData(21, "21 игра"), InlineData(34, "34 игры"), InlineData(111, "111 игр"), InlineData(0, "0 игр")]
    public void A_number_and_its_word(int n, string words) => Assert.Equal(words, MainWindow.Counted(n, "игра", "игры", "игр"));
}
