#if DEBUG   // a look at Home and its widgets: not in the release build
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

public partial class MainWindow
{
    /// <summary>Home: the blocks and widgets, changing it on the spot, every widget in every shape it is offered in, on made-up data.</summary>
    private async Task OwnHomeAsync(string folder, Action<string, bool> check, bool sheets)
    {
        string Order() => string.Join(" ", TileReorder.Order(HomeTiles).Where(k => HomeTiles.Children.OfType<UIElement>().First(t => TileReorder.KeyOf(t) == k).Visibility == Visibility.Visible));
        static void Click(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        FrameworkElement Tile(string key) => HomeTiles.Children.OfType<FrameworkElement>().First(t => TileReorder.KeyOf(t) == key);

        TabHome.IsChecked = true;
        Expand();
        await Task.Delay(1500);
        Snap(folder, "home-before");
        check($"as before: buttons, music and weather, apps ({Order()})", Order() == "ActionsGrid HomeMusic HomeWeather HomeApps" && HomeEditButton.IsVisible);
        double old = Island.Height;

        // changed on the spot
        Click(HomeEditButton);
        await Task.Delay(900);
        check($"the pencil: frames over {_homeFrames.Count} tiles, the bar is there, the island grew ({old:0} -> {Island.Height:0})", _homeEditing && _homeFrames.Count == 4 && HomeEditBar.IsVisible && Island.Height > old + 20 && _pinnedOpen);
        Snap(folder, "home-edit");
        var buttons = FindAll<Button>(HomeEditBar).ToList();
        Click(buttons.First(b => b.Content as string == L.T("+ Добавить")));
        await Task.Delay(700);
        Snap(folder, "home-add");
        var chips = new List<string>();
        foreach (var g in FindAll<RadioButton>(HomeEditBar).Where(r => r.GroupName == "HomeGroup").Select(r => (string)r.Tag).ToList())
        {
            _homeGroup = g; RenderHomeBar(); await Task.Delay(60);
            chips.AddRange(FindAll<Button>(HomeEditBar).Where(b => b.Uid.Length > 0).Select(b => b.Uid));
            if (g == GPc) { await Task.Delay(500); Snap(folder, "home-add-pc"); }
        }
        check($"the list offers {chips.Count(c => c.StartsWith("w:"))} widgets and {chips.Count(c => c.StartsWith("a:"))} buttons, nothing that is there already",
            chips.Count(c => c.StartsWith("w:")) >= 33 && chips.Count(c => c.StartsWith("a:")) == AllActions.Length && chips.All(c => c[1] == ':') && chips.Distinct().Count() == chips.Count);
        foreach (var (key, g) in new[] { ("w:notes", GDo), ("w:calendar", GMain), ("w:clock", GMain) }) { _homeGroup = g; RenderHomeBar(); await Task.Delay(60); Click(FindAll<Button>(HomeEditBar).First(b => b.Uid == key)); await Task.Delay(500); }
        check($"added, after the weather ({Order()})", Order() == "ActionsGrid HomeMusic HomeWeather w:notes w:calendar w:clock HomeApps" && _homeChosen == "w:clock");
        Snap(folder, "home-added");

        // carried to another place
        var clock = (FrameworkElement)Tile("w:clock");
        var from = HomeTiles.SlotOf(clock);
        _homeHeld = clock; _homeMoved = false; _homePress = new Point(from.X + 20, from.Y + 20); _homeGrab = new Point(20, 20); _homeSwapped = new Point(double.NaN, double.NaN);
        var to = HomeTiles.SlotOf(Tile("HomeMusic"));
        for (int i = 1; i <= 8; i++) { CarryTile(_homePress + (new Point(to.X + 60, to.Y + 30) - _homePress) * (i / 8.0)); await Task.Delay(40); }
        await Task.Delay(300);
        Snap(folder, "home-carried");
        LetGoOfTile(); KeepHomeOrder();
        await Task.Delay(500);
        check($"the clock was carried to the music's place ({Order()})", Order() == "ActionsGrid w:clock HomeMusic HomeWeather w:notes w:calendar HomeApps");
        Snap(folder, "home-moved");

        // another size, then done
        _homeAdding = false; _homeChosen = "w:notes"; RenderHomeBar(); PlaceHomeFrames();
        await Task.Delay(300);
        Click(FindAll<RadioButton>(HomeEditBar).First(r => (string)r.Content == L.T("Большой")));
        await Task.Delay(700);
        check("the note is large now", _settings.HomeWidgets["notes"] == "L" && HomeTiles.SlotOf(Tile("w:notes")).Height == HomeGrid.Down(4));
        Snap(folder, "home-notes-large");
        ReshapeHome("notes", 'M');
        _homeChosen = "ActionsGrid"; RenderHomeBar(); PlaceHomeFrames();
        await Task.Delay(1500);
        Snap(folder, "home-buttons");
        double want = TargetSize(Mode.Expanded).Height;
        check($"every tile has its frame ({_homeFrames.Count}, all sized: {_homeFrames.Values.All(f => f.ActualWidth > 20)}); the island fits what is on it ({Island.Height:0} of {want:0}: bar {HomeEditBar.ActualHeight:0}, seen {HomeScroll.ActualHeight:0} of at most {HomeScroll.Limit:0})",
            _homeFrames.Count == 7 && _homeFrames.Values.All(f => f.ActualWidth > 20) && Math.Abs(Island.Height - want) < 3 && want <= 707);
        // the block of buttons: a cross on each, all round, taken apart, put together
        var crosses = _homeFrames[ActionsGrid].Children.OfType<Canvas>().First();
        check($"a cross on every button ({crosses.Children.Count})", crosses.Children.Count == _settings.Actions.Count);
        TakeActionAway("command");
        await Task.Delay(500);
        check("one button taken away, the rest stay", !_settings.Actions.Contains("command") && _settings.Actions.Count == 7 && crosses.Children.Count == 7 && _homeFrames[ActionsGrid].Children.OfType<Canvas>().Count() == 1);
        _settings.ActionsRound = true; HomeChanged("ActionsGrid");
        await Task.Delay(700);
        Snap(folder, "home-buttons-round");
        check("all round", ActionsGrid.Children.OfType<Button>().All(b => b.Style == FindResource("RoundAction")) && ActionsGrid.ActualHeight < 110);
        _settings.ActionsRound = false;
        Click(FindAll<Button>(HomeEditBar).First(b => b.Content as string == L.T("Разделить на отдельные кнопки")));
        await Task.Delay(900);
        check($"taken apart: every button a tile, where the block stood ({Order()})", Order().StartsWith("a:region a:full a:ocr a:qr a:picker a:cleantext a:record w:clock") && !_settings.HomeActions);
        _homeChosen = "a:region"; RenderHomeBar(); PlaceHomeFrames();
        await Task.Delay(500);
        Snap(folder, "home-split");
        _settings.HomeButtons["qr"] = "wide"; HomeChanged("a:qr");
        AddToHome("a:mic");
        await Task.Delay(500);
        RemoveFromHome("a:full");
        await Task.Delay(700);
        Snap(folder, "home-split-own");
        check($"one wider, one more, one less ({Order()})", _homeButtons["qr"].Wide && _homeButtons.ContainsKey("mic") && !_homeButtons.ContainsKey("full"));
        EditHome(false);
        await Task.Delay(900);
        _pinnedOpen = true;
        Snap(folder, "home-split-done");
        EditHome(true);
        await Task.Delay(500);
        GatherActions();
        await Task.Delay(500);
        check($"put together again ({string.Join(" ", _settings.Actions)})", _settings.HomeActions && _settings.HomeButtons.Count == 0 && Order().StartsWith("ActionsGrid w:clock") && _settings.Actions[0] == "region" && _settings.Actions.Contains("mic") && !_settings.Actions.Contains("full"));

        _settings.Actions = ["region", "full", "ocr", "qr", "picker", "dnd", "mic", "sound", "output", "lock", "note", "timer5", "find"]; BuildHome();
        EditHome(false);
        await Task.Delay(1200);
        check("done: no frames, no bar, the island may fold again", HomeFrames.Children.Count == 0 && !HomeEditBar.IsVisible && !_pinnedOpen);
        _pinnedOpen = true;
        Snap(folder, "home-own");

        // a note written right there
        var box = FindAll<TextBox>(Tile("w:notes")).First();
        int before = NotesStore.Notes.Count;
        box.Text = "Забрать заказ из пункта выдачи";
        await Task.Delay(900);
        check($"what is typed into the note is kept ({NotesStore.Notes.Count - before:+0;-0;0} notes)", NotesStore.Notes.Any(n => n.Text == "Забрать заказ из пункта выдачи"));

        // clicks
        OpenHomeWidget("calendar");
        await Task.Delay(700);
        check("a click on the calendar opens its tab", TabCalendar.IsChecked == true);
        TabHome.IsChecked = true;
        await Task.Delay(600);
        _settings.HomeWidgets["todo"] = "M"; _settings.HomeWidgets["usage"] = "M"; BuildHome();
        await Task.Delay(900);
        Snap(folder, "home-todo-usage");
        OpenHomeWidget("todo");
        await Task.Delay(900);
        check("the to-do list has no tab: it opens in Home's place", HomeBig.IsVisible && !HomeView.IsVisible && _homeOpen?.Id == "todo");
        Snap(folder, "home-open");
        check("and closes", CloseHomeWidget() && HomeView.IsVisible && !HomeBig.IsVisible);

        // the light island
        var kept = _settings.HomeWidgets.ToDictionary(p => p.Key, p => p.Value);
        foreach (var id in new[] { "system", "focus", "timer", "volume", "sun" }) _settings.HomeWidgets[id] = HomeKinds.First(k => k.Id == id).Shapes[..1];
        BuildHome();
        ToggleTheme();
        await Task.Delay(1500);
        Snap(folder, "home-light");
        HomeScroll.ScrollTo(9999);
        await Task.Delay(500);
        Snap(folder, "home-light2");
        ToggleTheme();
        _settings.HomeWidgets = kept; BuildHome();
        await Task.Delay(900);

        // more than the screen holds: it scrolls
        foreach (var id in new[] { "clipboard", "system", "weather", "month", "timer", "worldclock" }) _settings.HomeWidgets[id] = "M";
        BuildHome();
        await Task.Delay(1200);
        check($"much on it: at most as high as fits ({HomeScroll.ActualHeight:0} px seen, {HomeScroll.Over:0} more)", HomeScroll.ActualHeight <= 641 && HomeScroll.Over > 50 && HomeThumb.IsVisible);
        HomeScroll.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -1200) { RoutedEvent = Mouse.MouseWheelEvent });
        await Task.Delay(500);
        Snap(folder, "home-scrolled");
        check($"the wheel scrolls it ({HomeScroll.Thumb.At:0.00})", HomeScroll.Thumb.At > 0.1);

        // a site beside the programs
        AddApps(["https://music.yandex.ru/", "https://www.youtube.com/", "https://mail.google.com/mail"]);
        _settings.HomeWidgets.Clear(); BuildHome();
        await Task.Delay(900);
        Snap(folder, "home-sites");
        check("three sites are in the row", AppsRow.Children.OfType<Border>().Count(b => b.ToolTip is "music.yandex.ru" or "youtube.com" or "mail.google.com") == 3);
        await ToggleAppSearch(true);
        AppSearchBox.Text = "vk.com";
        await Task.Delay(500);
        Snap(folder, "home-site-search");
        await ToggleAppSearch(false);
        _pinnedOpen = true;

        if (!sheets) return;
        if (Environment.GetCommandLineArgs().Contains("--light")) { ToggleTheme(); await Task.Delay(800); }
        // every widget in every shape it is offered in
        _settings.HomeActions = _settings.HomeMusic = _settings.HomeWeather = _settings.HomeApps = false;
        foreach (char shape in "SMTLW")
        {
            var ids = HomeKinds.Where(k => k.Shapes.Contains(shape)).Select(k => k.Id).ToList();
            int per = shape switch { 'S' => 16, 'M' => 8, 'T' => 8, 'L' => 4, _ => 1 };
            for (int page = 0; page * per < ids.Count; page++)
            {
                _settings.HomeWidgets = ids.Skip(page * per).Take(per).ToDictionary(id => id, _ => shape.ToString());
                _settings.TileOrder.Remove(HomeKey);
                BuildHome();
                await Task.Delay(1600);
                TickHome();
                await Task.Delay(300);
                check($"shape {shape}, page {page + 1}: {string.Join(" ", _homeWidgets.Keys)}", _homeWidgets.Count == Math.Min(per, ids.Count - page * per));
                Snap(folder, $"sheet-{shape}{page + 1}");
            }
        }
        foreach (var id in HomeKinds.Where(k => k.Opens == "open").Select(k => k.Id))
        {
            OpenHomeWidget(id);
            await Task.Delay(1100);
            Snap(folder, "open-" + id);
            check($"{id} opened", _homeOpen?.Id == id);
            CloseHomeWidget();
            await Task.Delay(200);
        }
    }
}
#endif
