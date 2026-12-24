#if DEBUG   // a look at the pictures to share: not in the release build
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; share": pictures of made-up shelves, in every shape and with every choice, and the page they are made on.</summary>
public partial class MainWindow
{
    private async Task OwnShareAsync(string folder, Action<string, bool> check)
    {
        FillShelves(folder, 42, 30);
        var rnd = new Random(8);
        foreach (var g in Games.Games) { g.Before = rnd.Next(5, 9000); if (rnd.Next(3) > 0) g.Score = rnd.Next(4, 11); if (g.State == "finished") g.Finished = DateTime.Today.AddDays(-rnd.Next(400)); if (g.State == "planned") g.Before = 0; for (int d = 20; d < 84; d++) if (rnd.Next(5) == 0) g.Days[GameShelf.KeyOf(DateTime.Today.AddDays(-d))] = rnd.Next(900, 12000); }
        foreach (var m in Mangas.Titles) { m.Kind = rnd.Next(2) == 0 ? "manga" : "manhwa"; m.Year = 2012 + rnd.Next(14); m.Stage = "ongoing"; if (rnd.Next(3) > 0) m.Score = rnd.Next(4, 11); if (rnd.Next(2) == 0) m.Chapters = (int)m.Read + rnd.Next(60); }
        Games.Games[0].Note = "Лучшая атмосфера за много лет: музыка, туман и ни одной лишней подсказки. Застрял на втором страже, но бросать не собираюсь.";
        Games.Games[0].Name = "Лунный дозор: полное издание"; Games.Games[0].Loved = true; Games.Games[0].Score = 9;
        var many = Path.Combine(folder, "share"); Directory.CreateDirectory(many);
        int drawn = 0;
        async Task One(string name, Func<Task<ShareSheet?>> make, string shape = "", string ground = "", bool listed = false, bool names = true, bool lines = true)
        {
            var sheet = (await make())!;
            (sheet.Shape, sheet.Ground, sheet.Listed, sheet.Names, sheet.Lines) = (shape, ground, listed, names, lines);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var made = await SharePicture.DrawAsync(sheet);
            long took = watch.ElapsedMilliseconds;
            var png = SharePicture.Png(made);
            File.WriteAllBytes(Path.Combine(many, name + ".png"), png);
            if (name is "games-all" or "games-stats" or "game-one" or "manga-all" or "games-list-story" or "games-all-wide") File.WriteAllBytes(Path.Combine(folder, "picture-" + name + ".png"), png);
            var (w, h) = SharePicture.SizeOf(sheet);
            drawn++;
            check($"{name}: {made.PixelWidth}×{made.PixelHeight}, {took} ms, {png.Length / 1024} KB", made.PixelWidth == w && (h == 0 ? made.PixelHeight is > 400 and < 4600 : made.PixelHeight == h));
        }
        _settings.FunPart = "games";
        foreach (var shape in new[] { "", "square", "story", "wide" })
        {
            string to = shape.Length > 0 ? "-" + shape : "";
            await One("games-all" + to, () => GamesSheet("all"), shape);
            await One("games-stats" + to, () => GamesSheet("stats"), shape, shape == "square" ? "dark" : "");
            await One("games-loved" + to, () => GamesSheet("loved"), shape);
            await One("games-list" + to, () => GamesSheet("finished"), shape, shape == "story" ? "light" : "", listed: true);
            await One("game-one" + to, async () => { _funView = "share:" + Games.Games[0].Id; var s = await OneSheet(Games.Games[0].Id); s!.Quote = shape == "" ? Games.Games[0].Note : ""; return s; }, shape);
        }
        await One("games-light", () => GamesSheet("all"), "", "light");
        await One("games-bare", () => GamesSheet("playing"), "square", "dark", names: false, lines: false);
        _settings.Share.GamesPicked = [.. Games.Games.Take(3).Select(g => g.Id)];
        await One("games-three", () => GamesSheet("picked"));
        _settings.Share.GamesPicked = [.. Games.Games.Select(g => g.Id)];
        await One("games-everything", () => GamesSheet("picked"), "square");
        _settings.FunPart = "manga";
        await One("manga-all", () => MangaSheet("all"));
        await One("manga-stats", () => MangaSheet("stats"), "square");
        await One("manga-one", () => OneSheet(Mangas.Titles[2].Id), "", "light");
        check($"{drawn} pictures", drawn == 27);

        // ---- the page
        _pinnedOpen = true;
        _settings.FunPart = "games"; _settings.Share.GamesPicked = [Games.Games[3].Id, Games.Games[1].Id];
        TabFun.IsChecked = true; Expand();
        OpenFun("games");
        await Task.Delay(700);
        Snap(folder, "share-shelf");
        _funFilter["games"] = "loved";
        FindAll<Button>(FunPage).First(b => b.IsVisible && b.ToolTip as string == L.T("Поделиться картинкой")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        async Task Drawn() { for (int i = 0; i < 80 && _shared == null; i++) await Task.Delay(50); await Task.Delay(500); }
        _shared = null;
        await Drawn();
        Snap(folder, "share-page");
        check($"the page opens on what the shelf showed ({ShareWhat}), the picture is there ({_shared?.Picture.PixelWidth}×{_shared?.Picture.PixelHeight})", IsShare(_funView) && ShareWhat == "loved" && _shared != null);
        _shared = null;
        FindAll<RadioButton>(FunPage).First(r => r.Tag as string == "picked").IsChecked = true;
        await Drawn();
        Snap(folder, "share-picked");
        check($"picked by hand: {_shared?.Name}", _shared?.Name == L.T("Мои игры"));
        var file = ShareFile(Path.Combine(folder, "share-out"));
        check($"a file of its own: {Path.GetFileName(file)}", file != null && new FileInfo(file).Length > 20_000 && ShareFile(Path.Combine(folder, "share-out"))!.EndsWith("(2).png"));
        CopyShare();
        await Task.Delay(400);
        bool there = false;
        try { there = Clipboard.ContainsImage() && Clipboard.GetData("PNG") is MemoryStream { Length: > 20_000 }; } catch (Exception ex) { Log.Write("own: share: clipboard: " + ex.Message); }
        check("on the clipboard: a picture, and the same as a PNG", there);
        _shared = null;
        GoFun("share:" + Games.Games[0].Id);
        await Drawn();
        Snap(folder, "share-one");
        check("one game", _shared?.Name == Games.Games[0].Name);
        FindAll<Button>(FunPage).First(b => b.IsVisible && b.ToolTip as string == L.T("Назад")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await Task.Delay(300);
        check("back to its card", _funView == Games.Games[0].Id);

        var home = Path.Combine(folder, "busy-data");
        _games = new GameShelf(Path.Combine(home, "none.json")); _mangas = new MangaShelf(Path.Combine(home, "none2.json"));
        _settings.Share = new(); _funFilter["games"] = ""; _settings.FunPart = "games"; _funView = ""; _shared = null;
        TabHome.IsChecked = true;
        await Task.Delay(300);
    }
}
#endif
