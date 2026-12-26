#if DEBUG   // a look at «Очистка фона»: not in the release build
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; sweep": the list, its boxes and rules, what is closed and what asks, the widget, the shortcuts that keep quiet. Made-up programs: nothing is closed.</summary>
public partial class MainWindow
{
    private static void PressAndLetGo(UIElement e)
    {
        e.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = MouseLeftButtonDownEvent });
        e.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = MouseLeftButtonUpEvent });
    }

    private async Task OwnSweepAsync(string folder, Action<string, bool> check)
    {
        static string NameOf(DependencyObject d) => System.Windows.Automation.AutomationProperties.GetName(d);
        int id = 500;
        Sweep.Program One(string name, string path, int processes, double mb, bool open)
        {
            var procs = Enumerable.Range(0, processes).Select(_ => new Sweep.Proc(++id, 0, Path.GetFileName(path), path, (long)(mb / processes * 1048576), TimeSpan.Zero, DateTime.UtcNow)).ToList();
            var p = new Sweep.Program { Key = path.ToLowerInvariant(), Root = procs[0], Name = name };
            p.Procs.AddRange(procs);
            if (open) p.Windows.Add(new(id, procs[0].Id, name, false));
            return p;
        }
        var runs = new List<Sweep.Program>
        {
            One("Браузер", @"C:\Program Files\Some Browser\browser.exe", 24, 2860, true), One("Редактор кода", @"C:\Program Files\Editor\editor.exe", 11, 1240, true),
            One("Мессенджер", @"C:\Users\me\AppData\Roaming\Messenger\messenger.exe", 6, 610, false), One("Документ?", @"C:\Program Files\Office\writer.exe", 1, 320, true),
            One("Облачный диск", @"C:\Program Files\Cloud Disk\clouddisk.exe", 2, 180, false), One("Магазин игр", @"C:\Program Files (x86)\Steam\steam.exe", 7, 540, false),
            One("Программа мыши", @"C:\Program Files\LGHUB\lghub.exe", 3, 210, false), One("VPN", @"C:\Program Files\Some VPN\vpnclient.exe", 1, 90, false), One("Обновления принтера", @"C:\Program Files\Printer\updates.exe", 1, 60, false),
        };
        runs[8].Procs[0] = runs[8].Procs[0] with { MayEnd = false };
        runs[8] = new Sweep.Program { Key = runs[8].Key, Root = runs[8].Procs[0], Name = "Обновления принтера" };
        runs[8].Procs.Add(runs[8].Root);
        _sweepTold = () => [.. runs];
        _sweepAt = default;
        _settings.SweepMode = "all"; _settings.SweepNever.Clear(); _settings.SweepOnly.Clear(); _settings.SweepAsk = true; _settings.SweepForce = false;
        _settings.SweepKeepHeard = _settings.SweepKeepShops = _settings.SweepKeepDevices = _settings.SweepKeepNets = true; _settings.SweepKeepFront = false;

        // ---- the list
        TabHome.IsChecked = true;
        Expand();
        await Task.Delay(700);
        PressSweep();
        await Task.Delay(1800);
        check("the button opens the list first, nothing is closed", _homeOpen?.Id == "sweep" && !_sweeping && runs.Count == 9);
        Snap(folder, "sweep-list");
        List<Border> Rows() => Within(HomeBig).OfType<Border>().Where(b => b.MinHeight == 32 && NameOf(b).Length > 0).ToList();
        Border Row(string name) => Rows().First(b => NameOf(b) == name);
        string Ticked() => string.Join(", ", _sweepNow.Where(SweepTicked).Select(p => p.Name));
        Border Named(string name) => Within(HomeBig).OfType<Border>().First(b => NameOf(b) == name);
        check("goes: " + Ticked(), Ticked() == "Браузер, Редактор кода, Мессенджер, Документ?, Облачный диск");
        check($"{Rows().Count} rows, what stays under what goes", Rows().Count == 9 && NameOf(Rows()[0]) == "Браузер" && NameOf(Rows()[^1]) == "Обновления принтера" && Rows().FindIndex(r => NameOf(r) == "Магазин игр") > 4);
        var words = Within(HomeBig).OfType<TextBlock>().Select(t => t.Text).ToList();
        check("each says why it stays", words.Contains("лаунчер игр") && words.Contains("программа устройства") && words.Contains("VPN или удалённый доступ") && words.Contains("нужны права администратора"));
        check("what comes free is said", words.Any(w => w.StartsWith("Освободится около 5")) && words.Contains("Закрыть 5"));

        PressAndLetGo(Row("Редактор кода")); PressAndLetGo(Row("Магазин игр")); PressAndLetGo(Row("Обновления принтера"));
        await Task.Delay(300);
        check("boxes by hand, not what needs an administrator: " + Ticked(), Ticked() == "Браузер, Мессенджер, Документ?, Облачный диск, Магазин игр" && NameOf(Rows()[1]) == "Редактор кода");
        PressAndLetGo(Named("Только фон"));
        await Task.Delay(600);
        check("only what isn't seen: " + Ticked(), Ticked() == "Мессенджер, Облачный диск" && _settings.SweepMode == "back" && Within(HomeBig).OfType<TextBlock>().Any(t => t.Text == "открыта"));
        Snap(folder, "sweep-back");
        PressAndLetGo(Named("VPN"));
        await Task.Delay(600);
        check("a kind that may go: " + Ticked(), Ticked() == "Мессенджер, Облачный диск, VPN" && !_settings.SweepKeepNets);
        PressAndLetGo(Within(HomeBig).OfType<Border>().First(b => NameOf(b) == "VPN" && b.MinHeight != 32));
        PressAndLetGo(Named("Только выбранные"));
        await Task.Delay(600);
        check("only the chosen: none yet", Ticked() == "" && !Within(HomeBig).OfType<TextBlock>().Any(t => t.Text == "Не трогать:"));
        PressAndLetGo(Row("Мессенджер")); PressAndLetGo(Row("Браузер"));
        await Task.Delay(300);
        check("a tick there is kept, no row moves: " + string.Join(", ", _settings.SweepOnly), Ticked() == "Браузер, Мессенджер" && _settings.SweepOnly.SequenceEqual(["messenger", "browser"]) && NameOf(Rows()[1]) == "Редактор кода");
        Snap(folder, "sweep-only");
        PressAndLetGo(Row("Браузер"));
        check("and taken back", _settings.SweepOnly.SequenceEqual(["messenger"]));
        PressAndLetGo(Named("Всё лишнее"));
        await Task.Delay(600);
        KeepFromSweep(_sweepNow.First(p => p.Name == "Облачный диск"));
        await Task.Delay(400);
        check("never this one: " + Ticked(), Ticked() == "Браузер, Редактор кода, Мессенджер, Документ?" && _settings.SweepNever.SequenceEqual(["clouddisk"]) && Within(HomeBig).OfType<TextBlock>().Any(t => t.Text == "в исключениях"));

        // ---- it is done
        PressAndLetGo(Named("Закрыть отмеченное"));
        await Task.Delay(60);
        check("on its way", _sweeping && Within(HomeBig).OfType<TextBlock>().Any(t => t.Text.StartsWith("Закрываю…")));
        runs.RemoveAll(p => p.Name is "Браузер" or "Редактор кода" or "Мессенджер");
        await Task.Delay(1600);
        Snap(folder, "sweep-done");
        check("closed, one of them asks: " + SweepDoneWords(_sweepDone ?? default), !_sweeping && _sweepDone is { Closed: 3, Of: 4 } && _sweepEnds.GetValueOrDefault("c:\\program files\\office\\writer.exe") == SweepCloser.End.Asks
            && Within(HomeBig).OfType<TextBlock>().Any(t => t.Text == "ждёт ответа"));
        check("it can be shown, or closed by force", Within(HomeBig).OfType<Button>().Count(b => b.IsVisible && b.Content is TextBlock { Text: "Показать" or "Закрыть силой" }) == 2);
        Within(HomeBig).OfType<Button>().First(b => b.Content is TextBlock { Text: "Закрыть силой" }).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        runs.RemoveAll(p => p.Name == "Документ?");
        await Task.Delay(1500);
        check("by force", !_sweeping && _sweepDone is { Closed: 1, Of: 1 } && Rows().All(r => NameOf(r) != "Документ?"));

        // ---- the settings of it
        OpenSettingsAt(SweepHost);
        await Task.Delay(1300);
        Snap(folder, "sweep-settings");
        check("the settings of it, first among the actions", SweepHost.IsVisible && Within(SweepHost).OfType<CheckBox>().Count() >= 9);
        SettingsScroll.ScrollToVerticalOffset(SettingsScroll.VerticalOffset + 330);
        await Task.Delay(400);
        Snap(folder, "sweep-settings-2");
        KeysQuietHost.BringIntoView();
        await Task.Delay(500);
        Snap(folder, "keys-quiet");

        // ---- the widget
        _settings.HomeWidgets["sweep"] = "M";
        BuildHome();
        CloseHomeWidget();
        TabHome.IsChecked = true;
        runs.AddRange([One("Браузер", @"C:\Program Files\Some Browser\browser.exe", 24, 2860, true), One("Мессенджер", @"C:\Users\me\AppData\Roaming\Messenger\messenger.exe", 6, 610, false)]);
        _sweepAt = default;
        await Task.Delay(1800);
        Snap(folder, "sweep-widget");
        check("the widget says what can go", Within(_homeWidgets["sweep"].Tile).OfType<TextBlock>().Any(t => t.Text.Contains("программ: 2")));

        // ---- the shortcuts in front of a game
        bool Taken(uint mods, uint vk) { bool free = Native.RegisterHotKey(IntPtr.Zero, 99, mods | Native.MOD_NOREPEAT, vk); if (free) Native.UnregisterHotKey(IntPtr.Zero, 99); return !free; }
        bool Region() => Taken(Native.MOD_CONTROL | Native.MOD_ALT, 0x53);
        bool Theme() => Taken(Native.MOD_CONTROL | Native.MOD_ALT, 0x54);
        UnregisterHotkeys(); RegisterHotkeys();
        check("the shortcuts are the island's", Region() && Theme());
        _settings.KeysOffIn = ["photoeditor"];
        _frontTold = new("photoeditor", "Фоторедактор", @"C:\Program Files\Photo\photoeditor.exe");
        WatchFront();
        check("given back in front of a program of the list", _keysQuiet && !Region() && !Theme());
        _settings.KeysOffButShots = true;
        _keysQuiet = false; WatchFront();
        check("but for the screenshot, if that is wanted", _keysQuiet && Region() && !Theme());
        _frontTold = new("notes", "Блокнот", @"C:\Program Files\Notes\notes.exe");
        WatchFront();
        check("and taken again in front of another", !_keysQuiet && Region() && Theme());
        Games.Games.Add(new Game { Name = "Игра", Exe = @"D:\Games\Some\some.exe" });
        _frontTold = new("some", "Игра", @"D:\Games\Some\some.exe");
        WatchFront();
        check("a game: only if asked for", !_keysQuiet);
        _settings.KeysOffInGames = true;
        WatchFront();
        check("a game: quiet", _keysQuiet && !Theme());
        PickKey(SweepKey, "Ctrl+Alt+F9");
        check("a key of its own for the clean-up", _settings.SweepHotkey == "Ctrl+Alt+F9" && !Taken(Native.MOD_CONTROL | Native.MOD_ALT, 0x78));
        _frontTold = null;
        _settings.KeysOffInGames = _settings.KeysOffButShots = false; _settings.KeysOffIn.Clear();
        _keysQuiet = true; WatchFront();
        check("which works as the game goes", !_keysQuiet && Taken(Native.MOD_CONTROL | Native.MOD_ALT, 0x78));
        PickKey(SweepKey, "");
        Games.Games.RemoveAll(g => g.Name == "Игра");

        // ---- with a game, by itself
        _settings.SweepWithGame = true;
        _settings.SweepMode = "back";
        SweepAsGameBegins();
        await Task.Delay(1500);
        check("a game begins: what isn't seen is closed, no word of it", _sweepDone is { Closed: >= 1 } && !_sweepNow.Any(p => p.Open && _sweepEnds.ContainsKey(p.Key)));
        SweepAsGameEnds();
        _settings.SweepWithGame = false; _settings.SweepMode = "all"; _settings.SweepNever.Clear(); _settings.SweepOnly.Clear();
        _settings.HomeWidgets.Remove("sweep");
        _sweepTold = null; _sweepNow = []; _sweepAt = default; _sweepDone = null; _sweepEnds.Clear();
        BuildHome();
    }
}
#endif
