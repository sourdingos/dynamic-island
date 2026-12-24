#if DEBUG   // a look at the shelf: not in the release build
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// "--run own &lt;folder&gt; manga": putting a title on the shelf over a slow internet (it is there at once, nothing that stood there goes
/// away, a light runs while something is on its way), the ways of showing the shelf, the menu under the right button, one notice for all
/// new chapters. All of it made up, nobody is asked.
/// </summary>
public partial class MainWindow
{
    private async Task OwnMangaAsync(string folder, Action<string, bool> check)
    {
        var home = Path.Combine(folder, "manga-data");
        Directory.CreateDirectory(home);
        CoverArt.Folder = Path.Combine(home, "covers");
        string Cover(int n) { var f = Path.Combine(home, $"cover{n}.png"); File.WriteAllBytes(f, MadeUpCover(n)); return f; }
        void Press(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        // (a menu is a window of its own: the screen itself)
        void ScreenShot(string name)
        {
            var s = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
            using var bmp = new System.Drawing.Bitmap(Math.Min(s.Width, 1500), Math.Min(s.Height, 1000));
            using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(s.Left + (s.Width - bmp.Width) / 2, s.Top, 0, 0, bmp.Size);
            bmp.Save(Path.Combine(folder, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        bool Runs(string id) => FindAll<Border>(_onShelf[id].View).Any(b => b.Uid == "coming");
        bool Pictured(string id) => FindAll<Image>(_onShelf[id].View).Any(i => i.Source != null && i.Opacity > 0.99);
        TextBlock[] Words(string id) => FindAll<TextBlock>(_onShelf[id].View).ToArray();

        // ---- an internet that takes its time
        int slow = 900;
        var net = new MadeUpNet((url, body) =>
        {
            if (url.Contains("/pic/")) return MadeUpCover(url[^1] + 20);
            if (url.Contains("/api/graphql")) return """
                { "data": { "mangas": [
                    { "id": "2", "malId": "2", "name": "Lantern Keeper", "russian": "Хранитель фонаря", "synonyms": [], "kind": "manga", "status": "ongoing", "chapters": 0, "airedOn": { "year": 2019 }, "poster": { "mainUrl": "https://example.org/pic/1" } },
                    { "id": "3", "malId": "3", "name": "Lantern Street", "russian": "Улица фонарей", "synonyms": [], "kind": "manhwa", "status": "ongoing", "chapters": 0, "airedOn": { "year": 2015 }, "poster": { "mainUrl": "https://example.org/pic/2" } } ] } }
                """;
            if (url.Contains("/chapters")) return """{ "data": [ { "id": 1, "number": "58", "volume": "6", "branches": [ { "created_at": "2026-12-20T10:00:00Z", "teams": [ { "name": "Команда" } ] } ] }, { "id": 2, "number": "57", "volume": "6" } ] }""";
            if (url.Contains("/api/manga?")) return """{ "data": [ { "name": "Lantern Keeper", "rus_name": "Хранитель фонаря", "eng_name": "Lantern Keeper", "slug_url": "77--lantern-keeper", "type": { "label": "Манга" }, "status": { "label": "Онгоинг" }, "releaseDate": "2019" } ] }""";
            if (url.Contains("mangaupdates.com/v1/series/search")) return """{ "results": [ { "record": { "series_id": 51239621230, "title": "Lantern Keeper", "type": "Manga" }, "hit_title": "Lantern Keeper" } ] }""";
            if (url.Contains("mangaupdates.com/v1/series/51239621230")) return """{ "latest_chapter": 52, "completed": false, "status": "61 Chapters (Ongoing)", "url": "https://www.mangaupdates.com/series/njeqwry" }""";
            return """{ "data": [], "results": [] }""";
        }) { Wait = url => url.Contains("/pic/") || url.Contains("/chapters") ? slow : 20 };
        _mangas = new MangaShelf(Path.Combine(home, "manga.json"));
        _games = new GameShelf(Path.Combine(home, "games.json"));
        _mangaSources = new MangaSources(net);
        _settings.FunPart = "manga"; _funView = ""; _settings.ShelfLook.Clear(); _settings.ShelfOrder.Clear(); _settings.MangaLanguages = ["ru", "en"]; _settings.MangaOff.Clear();
        var old = new Manga { Name = "Тысяча ступеней", Kind = "manhwa", State = "reading", Read = 118, Cover = Cover(31), News = [new MangaNews { Source = "MangaUpdates", Chapter = 121 }], Checked = DateTime.Now, Looked = DateTime.Now, Added = DateTime.Now.AddDays(-40), Last = DateTime.Now.AddDays(-2) };
        _mangas.Titles.Add(old);
        _pinnedOpen = true;
        TabFun.IsChecked = true; Expand();
        RenderFun();
        await Task.Delay(1300);

        // ---- it was looked for on the shelf first, and a part of the shelf was chosen: both must not hide it
        _funFilter["manga"] = "fresh";
        _funSearch!.Text = "фонар";
        await Task.Delay(300);
        Snap(folder, "manga-not-there");
        check("words that nothing answers to: said so, with a way back to the whole shelf", _onShelf.Count == 0 && FindAll<Button>(_shelfHost!).Any(b => b.Content as string == L.T("Показать всю полку")));
        Press(FindAll<Button>(_shelfHost!).First(b => b.Content as string == L.T("Найти в каталогах")));
        for (int i = 0; i < 80 && FindAll<Button>(_funBody).All(b => b.Content as string != L.T("Читаю")); i++) await Task.Delay(40);
        Press(FindAll<Button>(_funBody).First(b => b.Content as string == L.T("Читаю")));
        await Task.Delay(150);
        Snap(folder, "manga-added");
        check($"added: said beside the title of the page ({_funAdded!.Content})", _funAdded.IsVisible && ((string)_funAdded.Content).Contains('1'));
        Press(_funAdded);
        var fresh = _mangas.Titles[^1];
        bool there = _onShelf.ContainsKey(fresh.Id), stayed = _onShelf.ContainsKey(old.Id);
        int gaps = 0; double least = 1;
        bool ran = false, asked = false;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        bool shot = false;
        while (clock.ElapsedMilliseconds < 3200)
        {
            await Task.Delay(25);
            if (!_onShelf.ContainsKey(old.Id) || !_onShelf.ContainsKey(fresh.Id) || !_onShelf[old.Id].View.IsVisible || !_onShelf[fresh.Id].View.IsVisible) gaps++;
            if (clock.ElapsedMilliseconds > 420) { least = Math.Min(least, _funBody.Opacity); if (!Pictured(old.Id)) gaps++; }
            ran |= Runs(fresh.Id);
            asked |= Words(fresh.Id).Any(t => t.Text == L.T("считаю главы…"));
            if (!shot && clock.ElapsedMilliseconds > 600) { shot = true; Snap(folder, "manga-coming"); }
        }
        check($"a title just added is on the shelf at once ({there}), first of all ({_shelfOrder.IndexOf(fresh.Id)}), the one that was there has not gone for a moment ({stayed}, {gaps} gaps, opacity never under {least:0.00})", there && stayed && _shelfOrder[0] == fresh.Id && gaps == 0 && least > 0.98 && _funFilter["manga"] == "" && _funWords == "");
        check($"while its cover and its chapters are on the way a light runs along it ({ran}) and words say so ({asked}); then they are there ({fresh.Cover.Length > 0}, {string.Join(", ", Words(fresh.Id).Select(t => t.Text))})", ran && asked && !Runs(fresh.Id) && Pictured(fresh.Id) && fresh.Newest == 58);
        check($"the largest of what all of them say is taken ({string.Join(", ", fresh.News.Select(n => $"{n.Source} {n.Chapter}"))}; in the original {fresh.Original})", fresh.Out == 58 && fresh.News.Count == 2 && fresh.Original == 61);
        Snap(folder, "manga-came");

        // ---- one of the sources means another title
        _mangas.SetRead(fresh, 50, DateTime.Now);
        GoFun(fresh.Id);
        await Task.Delay(700);
        Snap(folder, "manga-card");
        Press(FindAll<Button>(FunPage).First(b => b.IsVisible && (b.ToolTip as string)?.StartsWith(L.F("Не учитывать {0} для этого тайтла", "MangaLib")) == true));
        await Task.Delay(200);
        check($"one source is not believed for this title: {fresh.Newest} is the newest", fresh.Newest == 52 && fresh.Fresh == 2 && fresh.Doubted.Contains("MangaLib"));
        Snap(folder, "manga-card-doubt");
        Press(FindAll<Button>(FunPage).First(b => b.IsVisible && (b.ToolTip as string)?.StartsWith("MangaLib") == true));
        await Task.Delay(200);
        check("…and believed again", fresh.Newest == 58);
        GoFun("");
        await Task.Delay(300);

        // ---- the ways of showing it
        string[] names = ["Повар при дворе дракона", "Письма с севера", "Монета и меч", "Дом у третьей реки", "Старый город", "Синий автобус", "Песня о долгой зиме и короткой весне", "Башня", "Сад камней", "Хроники почтовой станции", "Ночной поезд", "Кузнец", "Рыбак и луна", "Вторая жизнь архивариуса", "Соль", "Дорога на перевал"];
        var rnd = new Random(7);
        for (int i = 0; i < names.Length; i++)
        {
            int read = rnd.Next(4, 200);
            var state = MangaShelf.States[i % 7 == 6 ? 3 : i % 5 == 4 ? 2 : i % 3 == 2 ? 1 : 0];
            _mangas.Titles.Add(new Manga { Name = names[i], Kind = "manga", State = state, Read = state == "planned" ? 0 : read, Score = rnd.Next(0, 11), Loved = i % 6 == 1, Starred = i % 5 == 0, Cover = i % 9 == 8 ? "" : Cover(32 + i), Added = DateTime.Now.AddDays(-i - 1), Last = DateTime.Now.AddDays(-i), Checked = DateTime.Now, Looked = DateTime.Now, News = [new MangaNews { Source = "MangaUpdates", Chapter = read + (i % 4 == 0 ? rnd.Next(1, 9) : 0) }] });
            var g = new Game { Name = names[i], Shop = "steam", State = GameShelf.States[i % 4], Before = rnd.Next(30, 9000), Score = rnd.Next(0, 11), Loved = i % 6 == 1, Cover = Cover(32 + i), Added = DateTime.Now.AddDays(-i), Last = DateTime.Now.AddDays(-i) };
            _games.Games.Add(g);
        }
        foreach (var half in new[] { "manga", "games" })
        {
            _settings.FunPart = half;
            foreach (var r in Racks)
            {
                _settings.ShelfLook[half] = r.Id;
                RenderFun();
                await Task.Delay(half == "manga" ? 700 : 450);
                Snap(folder, $"shelf-{half}-{r.Id}");
                var before = _onShelf.ToDictionary(o => o.Key, o => o.Value.View);
                int all = half == "manga" ? _mangas.Titles.Count : _games.Games.Count;
                double wide = _onShelf.Values.Max(v => v.View.TranslatePoint(new Point(v.View.ActualWidth, 0), FunPage).X);
                FillShelf(sameOrder: true);
                FunPage.UpdateLayout();
                int same = _onShelf.Count(o => before.TryGetValue(o.Key, out var was) && ReferenceEquals(was, o.Value.View));
                check($"{half}, {r.Id}: {_onShelf.Count} of {all} there, none wider than the page ({wide:0}); filled again, {same} of them are the same things", _onShelf.Count == Math.Min(all, r.Id == "states" ? all : r.First) && wide <= 640.5 && same == _onShelf.Count);
            }
            foreach (var (id, _) in Orders) { _settings.ShelfOrder[half] = id; FillShelf(); }
            _settings.ShelfOrder[half] = "name"; _settings.ShelfLook.Remove(half);
            FillShelf();
            check($"{half}: by name ({string.Join(", ", _shelfOrder.Take(3).Select(id => half == "manga" ? _mangas.Titles.First(m => m.Id == id).Name : _games.Games.First(g => g.Id == id).Name))})", _shelfOrder.SequenceEqual(half == "manga" ? _mangas.Titles.OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase).Select(m => m.Id) : _games.Games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).Select(g => g.Id)));
            _settings.ShelfOrder.Clear();
        }
        _settings.FunPart = "manga";
        RenderFun();
        await Task.Delay(400);
        var looks = ShelfMenu(_funLook!);
        await Task.Delay(900);
        ScreenShot("manga-looks");
        looks.IsOpen = false;
        await Task.Delay(400);

        // ---- the right button
        async Task<ContextMenu> Menu(string id)
        {
            var on = _onShelf[id].View;
            on.ContextMenu.PlacementTarget = on;
            check("its menu can be filled", FillTitleMenu(on.ContextMenu, id));
            on.ContextMenu.IsOpen = true;
            await Task.Delay(750);
            return on.ContextMenu;
        }
        MenuItem Row(ContextMenu menu, string words) => menu.Items.OfType<MenuItem>().First(i => (i.Header as TextBlock)?.Text == words);
        void Choose(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        var menu = await Menu(old.Id);
        ScreenShot("manga-menu");
        Choose(Row(menu, L.F("Прочитана глава {0}", 119)));
        menu.IsOpen = false;
        await Task.Delay(300);
        check($"one chapter more from the menu ({old.Read}), a word of it at the shelf's foot", old.Read == 119 && _shelfWord is { IsVisible: true });
        menu = await Menu(old.Id);
        var steps = FindAll<RepeatButton>(menu).ToList();
        for (int i = 0; i < 3; i++) Press(steps[1]);
        Press(steps[0]);
        check($"stepped in the menu: {old.Read}", old.Read == 121);
        Choose(Row(menu, L.T("Прочитано")));   // (the state; «Прочитано всё» is gone, there is nothing new)
        menu.IsOpen = false;
        await Task.Delay(500);
        Snap(folder, "manga-word");
        check($"another state ({old.State}), and the word at the foot has a way back", old.State == "finished" && FindAll<Button>(_shelfWord!).Any());
        Press(FindAll<Button>(_shelfWord!).First());
        await Task.Delay(300);
        check($"taken back: {old.State}, {old.Read}", old.State == "reading" && old.Read == 121);
        menu = await Menu(old.Id);
        Choose(Row(menu, L.T("Любимое"))); menu.IsOpen = false;
        await Task.Delay(250);
        check("a heart from the menu", old.Loved && _onShelf[old.Id].Looks.Contains("True"));
        menu = await Menu(old.Id);
        int count = _mangas.Titles.Count;
        Choose((MenuItem)Row(menu, L.T("Убрать с полки")).Items[0]!); menu.IsOpen = false;
        await Task.Delay(300);
        check("off the shelf, a step further away", _mangas.Titles.Count == count - 1 && !_onShelf.ContainsKey(old.Id));
        _settings.FunPart = "games"; RenderFun(); await Task.Delay(300);
        menu = await Menu(_games.Games[0].Id);
        ScreenShot("games-menu");
        Choose(Row(menu, L.T("Заброшено"))); menu.IsOpen = false;
        await Task.Delay(250);
        check($"a game's state from its menu ({_games.Games[0].State})", _games.Games[0].State == "dropped");

        // ---- one notice for all of it
        _settings.FunPart = "manga"; _settings.MangaNotify = true;
        HomeMissed.Clear();
        var three = _mangas.Titles.Where(m => m.Fresh > 0).Take(3).ToList();
        _pinnedOpen = false;
        SetMode(Mode.Compact);
        await Task.Delay(900);
        TellOfManga([(three[0], 1), (three[1], 2)]);
        await Task.Delay(1300);
        ScreenShot("manga-notice");
        check($"after the check one notice: {ToastTitle.Text} / {ToastText.Text}", _mode == Mode.Toast && HomeMissed.Count == 1 && ToastTitle.Text.Contains('3') && ToastUnfold.IsVisible);
        TellOfManga([(three[2], three[2].Fresh)]);
        await Task.Delay(700);
        int told = 3 + three[2].Fresh;
        check($"nobody has looked at it, and there is more: still one, with all of it ({ToastTitle.Text} / {ToastText.Text})", HomeMissed.Count == 1 && ToastTitle.Text.Contains(told.ToString()) && ToastText.Text.Contains('3'));
        ToastView.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
        await Task.Delay(1300);
        ScreenShot("manga-notice-open");
        check($"a click unfolds the list of them ({_w.Target:0}×{_h.Target:0})", ToastUnfolded && _h.Target > 180 && FindAll<TextBlock>(ToastMore).Count(t => three.Any(m => m.Name == t.Text)) == 3);
        Press(ToastUnfold);
        await Task.Delay(700);
        check("the arrow folds it again", !ToastUnfolded && _mode == Mode.Toast && _h.Target < 70);
        UnfoldToast(true);
        await Task.Delay(500);
        Press(FindAll<Button>(ToastMore).First(b => (b.Content as TextBlock)?.Text == L.T("Открыть на полке")));
        await Task.Delay(1500);
        check($"from the list to the shelf, where only the new ones are shown ({_onShelf.Count})", _mode == Mode.Expanded && FunPage.IsVisible && _funFilter["manga"] == "fresh" && HomeMissed.Count == 0);
        _funFilter["manga"] = "";
        SetMode(Mode.Compact);
        await Task.Delay(700);
        TellOfManga([(three[0], 1)]);
        await Task.Delay(700);
        check($"one title: the notice has its name ({ToastTitle.Text} / {ToastText.Text})", ToastTitle.Text == three[0].Name);
        UnfoldToast(true);
        await Task.Delay(400);
        Press(FindAll<Button>(ToastMore).First(b => (b.Content as TextBlock)?.Text == L.T("Больше не сообщать")));
        await Task.Delay(700);
        TellOfManga([(three[0], 1)]);
        await Task.Delay(300);
        check("switched off from the notice itself: nothing comes any more", !_settings.MangaNotify && _mode == Mode.Compact && HomeMissed.Count == 0);
        _settings.MangaNotify = true;

        // ---- where it is set
        _pinnedOpen = true;
        TabFun.IsChecked = true; Expand();
        GoFun("setup");
        await Task.Delay(1300);
        Snap(folder, "manga-setup");
        GoFun("");
        TabSettings.IsChecked = true;
        await Task.Delay(900);
        ShowSettingsPageOf(SignalsHost);
        await Task.Delay(500);
        SettingsScroll.ScrollToVerticalOffset(SettingsScroll.VerticalOffset + SignalsHost.Children[^1].TranslatePoint(new Point(0, -40), SettingsScroll).Y);
        await Task.Delay(400);
        Snap(folder, "manga-in-notifications");
        check("the switch stands in Notifications too", FindAll<CheckBox>(SignalsHost).Any(c => c.IsVisible && c.Content as string == L.T("Сообщать о новых главах")));

        // as it was
        TabHome.IsChecked = true;
        _games = new GameShelf(Path.Combine(home, "none.json")); _mangas = new MangaShelf(Path.Combine(home, "none2.json"));
        _mangaSources.Dispose(); _mangaSources = null;
        _settings.FunPart = "games"; _funView = ""; _settings.ShelfLook.Clear(); _settings.ShelfOrder.Clear();
        await Task.Delay(300);
    }
}
#endif
