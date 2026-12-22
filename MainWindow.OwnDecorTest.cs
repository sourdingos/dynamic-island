#if DEBUG   // a look at what hangs round the capsule and moves behind it: not in the release build
using System.Windows;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; decor": the garland as the island folds (it flashed round the whole open island).</summary>
public partial class MainWindow
{
    private async Task OwnDecorAsync(string folder, Action<string, bool> check)
    {
        _settings.NewYearMode = "on"; _settings.NewYearSnow = false; _settings.NewYearFrost = false; _settings.NewYearSnowfall = false; _settings.NewYearHats = false;
        foreach (var kind in Views.GarlandView.Kinds)
        {
            _settings.Garland = kind;
            ApplyNewYear();
            _pinnedOpen = false;
            SetMode(Mode.Compact);
            await Task.Delay(1800);
            var folded = Shining();
            TabHome.IsChecked = true;
            _pinnedOpen = true;
            int built = Garland.Builds;
            Expand();
            await Task.Delay(1300);
            var open = Shining();
            // every few milliseconds while it folds: where something of the garland is lit
            var frames = new List<System.Drawing.Bitmap>();
            Rect lit = Rect.Empty;
            _pinnedOpen = false;
            SetMode(Mode.Compact);
            for (long from = Environment.TickCount64; Environment.TickCount64 - from < 1100;)
            {
                lit.Union(Shining());
                if (kind == "lights" && frames.Count < 12) frames.Add(Grab(420));
                await Task.Delay(12);
            }
            if (frames.Count > 0) Sheet(frames, 4).Save(System.IO.Path.Combine(folder, "decor-folding-" + kind + ".png"));
            await Task.Delay(700);
            var back = Shining();
            var room = folded;
            room.Inflate(12, 12);
            check($"{kind}: folding, nothing shines further than round the capsule (folded {Of(folded)}, open {Of(open)}, on the way {Of(lit)}), and it is back", !folded.IsEmpty && open.IsEmpty && room.Contains(lit) && room.Contains(back) && Garland.Opacity > 0.9);
            check($"{kind}: opening and folding it was built {Garland.Builds - built} times", Garland.Builds - built <= 2);
        }
        // a line of text makes the pill longer: the garland goes along, and is made for the new length once
        _settings.PillClock = "custom"; SetLook("clock.format", "HH:mm"); await Task.Delay(2500);
        var before = Shining();
        int was = Garland.Builds;
        SetLook("clock.format", "HH:mm '- something much longer here'");
        double least = 1;
        for (int i = 0; i < 160; i++) { await Task.Delay(12); least = Math.Min(least, Garland.Opacity); }
        await Task.Delay(700);
        check($"the pill gets longer: the garland stays and goes along ({Of(before)} -> {Of(Shining())}, least seen {least:0.00}, built {Garland.Builds - was} times)", Shining().Width > before.Width + 60 && least > 0.9 && Garland.Builds - was is >= 1 and <= 3);
        _settings.PillClock = "time"; SetLook("clock.format", "");
        // seen through (the cursor on a see-through island, a picture of the screen): the lights on the card too
        SetIslandOpacity(0);
        check("a picture of the screen without the island: what Windows draws over it is gone too", _overRoot == null || _overRoot.Opacity == 0);
        SetIslandOpacity(1);
        _settings.Garland = null; _settings.NewYearMode = "off"; ApplyNewYear();
    }

    /// <summary>Where in the window (DIP) the garland is lit now: its lights drawn by Windows, and itself; empty: it isn't seen.</summary>
    private Rect Shining()
    {
        var lit = Rect.Empty;
        if (_glowLayer is { IsVisible: true } layer)
            foreach (var g in layer.Children) lit.Union(new Rect(g.Offset.X / Dpi, g.Offset.Y / Dpi, g.Size.X / Dpi, g.Size.Y / Dpi));
        if (Garland.IsVisible && Garland.Opacity > 0.03) lit.Union(Garland.TransformToAncestor(this).TransformBounds(new Rect(0, 0, Garland.ActualWidth, Garland.ActualHeight)));
        return lit;
    }

    private static string Of(Rect r) => r.IsEmpty ? "nothing" : $"{r.X:0},{r.Y:0} {r.Width:0}x{r.Height:0}";

    /// <summary>The middle of the screen's top, so high.</summary>
    private static System.Drawing.Bitmap Grab(int height)
    {
        var s = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        int w = Math.Min(900, s.Width);
        var bmp = new System.Drawing.Bitmap(w, height);
        using var g = System.Drawing.Graphics.FromImage(bmp);
        g.CopyFromScreen(s.Left + (s.Width - w) / 2, s.Top, 0, 0, bmp.Size);
        return bmp;
    }

    /// <summary>Pictures in rows, each half as large.</summary>
    private static System.Drawing.Bitmap Sheet(List<System.Drawing.Bitmap> all, int inRow)
    {
        int w = all[0].Width / 2, h = all[0].Height / 2, rows = (all.Count + inRow - 1) / inRow;
        var sheet = new System.Drawing.Bitmap(w * inRow, h * rows);
        using var g = System.Drawing.Graphics.FromImage(sheet);
        for (int i = 0; i < all.Count; i++) { g.DrawImage(all[i], i % inRow * w, i / inRow * h, w - 2, h - 2); all[i].Dispose(); }
        return sheet;
    }
}
#endif
