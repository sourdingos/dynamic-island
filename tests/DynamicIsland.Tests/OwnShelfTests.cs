using DynamicIsland;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>How covers stand in a widget, whatever room it is given.</summary>
public class OwnShelfTests
{
    [Fact]
    public void Everything_seen_is_inside_in_any_room()
    {
        foreach (var w in new[] { 40.0, 90, 113, 180, 257, 330, 544, 900 })
            foreach (var h in new[] { 40.0, 64, 116, 180, 260, 420, 700 })
                foreach (var n in new[] { 0, 1, 2, 3, 5, 9, 26, 200 })
                    foreach (var under in new[] { 0.0, 18 })
                    {
                        var (rows, cols, wide, named) = MainWindow.ShelfLayout(w, h, n, under);
                        Assert.True(rows >= 1 && cols >= 1 && wide > 0, $"{w}×{h}, {n}");
                        Assert.True(cols * wide + (cols - 1) * 8 <= w + 0.01, $"{w}×{h}, {n}: {cols} of {wide} are too wide");
                        Assert.True(rows * (wide * 1.3 + (named ? under : 0)) + (rows - 1) * 8 <= h + 0.01, $"{w}×{h}, {n}: {rows} rows of {wide} are too high");
                        Assert.False(named && under == 0);
                    }
    }

    [Fact]
    public void Few_are_large_many_are_never_tiny()
    {
        var few = MainWindow.ShelfLayout(544, 190, 3, 18);
        var many = MainWindow.ShelfLayout(544, 190, 200, 18);
        Assert.True(few is { Rows: 1, Cols: 3, Named: true } && few.Wide > 1.5 * many.Wide);
        Assert.True(many.Wide >= 46 && many.Rows * many.Cols >= 12);
        Assert.True(MainWindow.ShelfLayout(544, 190, 5, 18) is { Rows: 1, Cols: 5, Named: true });
        Assert.True(MainWindow.ShelfLayout(257, 260, 5, 18) is { Rows: 2, Cols: 3, Named: true });
        // the chapter was asked for under each: fewer of them then, but with it
        Assert.True(MainWindow.ShelfLayout(257, 260, 12, 18) is { Named: false } && MainWindow.ShelfLayout(257, 260, 12, 18, must: true) is { Named: true, Rows: 2 });
        Assert.False(MainWindow.ShelfLayout(548, 48, 40, 18, must: true).Named);
        // a low strip: one row, all along it, no names
        Assert.True(MainWindow.ShelfLayout(548, 48, 40, 18) is { Rows: 1, Cols: >= 11, Named: false });
    }

    [Fact]
    public void A_few_titles_are_all_there()
    {
        foreach (var (w, h) in new[] { (257.0, 116.0), (544, 116), (544, 190), (113, 260), (257, 260), (185, 260), (400, 260) })
        {
            int before = 0;
            for (int n = 1; n < 60; n++)
            {
                var (rows, cols, _, _) = MainWindow.ShelfLayout(w, h, n, 18);
                int seen = Math.Min(n, rows * cols);
                if (n <= 4) Assert.True(seen == n, $"{w}×{h}: {n} titles show {seen}");
                Assert.True(seen >= before * 0.6, $"{w}×{h}: {n} titles show {seen}, one less showed {before}");
                before = seen;
            }
        }
    }
}
