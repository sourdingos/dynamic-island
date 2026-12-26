#if DEBUG   // a look at the profile taken to another computer: not in the release build
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; profile": saved, looked into, loaded, told of and taken back, in the settings; two made-up computers in folders of the test's own.</summary>
public partial class MainWindow
{
    /// <summary>A profile of a made-up computer: "other.atollprofile", with a password if there is one in ATOLL_PASSWORD.</summary>
    private static void OwnProfilePack(string folder)
    {
        var root = Path.Combine(Path.GetTempPath(), "atoll-other-computer");
        var other = new Profile.Places(Path.Combine(root, "Roaming"), Path.Combine(root, "Local"), new Dictionary<string, string> { ["user"] = @"C:\Users\Другой" }, [2560, 1440]);
        Directory.CreateDirectory(other.Roaming); Directory.CreateDirectory(Path.Combine(other.Local, "covers"));
        var settings = new Settings { OwnVersion = Settings.CurrentOwn, Version = 3, Language = "ru", Onboarded = true, SeenVersion = "2.5.0", CaptureHidden = false, CenterX = 640, DockApps = [@"C:\Users\Другой\Программы\мессенджер.exe"], StartReminders = [new() { Title = "почта" }] };
        File.WriteAllText(Path.Combine(other.Roaming, "settings.json"), JsonSerializer.Serialize(settings));
        File.WriteAllText(Path.Combine(other.Roaming, "notes.json"), JsonSerializer.Serialize(new[] { new Note { Text = "С другого компьютера" } }));
        File.WriteAllText(Path.Combine(other.Local, "covers", "1.jpg"), "обложка");
        var about = Profile.Save(Path.Combine(folder, "other" + Profile.Extension), Environment.GetEnvironmentVariable("ATOLL_PASSWORD") ?? "", "made-up-key", autostart: true, "2.5.0 own 10", other);
        Log.Write("own: packed: " + Profile.Words(about));
        Directory.Delete(root, true);
    }

    /// <summary>"--profile-now &lt;file&gt;", "--profile-now back" on an ordinary start: what the buttons in the settings do, new start and all (.github/carry.ps1).</summary>
    private async Task ProfileNowAsync(string what)
    {
        await Task.Delay(6000);
        Log.Write("own: profile now: " + what);
        if (what == "back")
        {
            var way = Within(_profileLast).OfType<Button>().First();
            way.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            way.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            return;
        }
        _profilePassword!.Text = Environment.GetEnvironmentVariable("ATOLL_PASSWORD") ?? "";
        await LookIntoProfile(what);
        if (_profileOpen == null) Log.Write("own: " + _profileSays.Text + ": FAIL");
        await TakeProfile();
    }

    private async Task OwnProfileAsync(string folder, Action<string, bool> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "atoll-profile-look-" + Environment.ProcessId);
        Profile.Places Computer(string who, params double[] screen)
        {
            var p = new Profile.Places(Path.Combine(root, who, "Roaming", "DynamicIsland"), Path.Combine(root, who, "Local", "DynamicIsland"), new Dictionary<string, string> { ["user"] = Path.Combine(root, who), ["programs"] = @"C:\Program Files" }, screen);
            Directory.CreateDirectory(p.Roaming); Directory.CreateDirectory(p.Local);
            return p;
        }
        var old = Computer("Старый", 2560, 1440);
        var here = Computer("Новый", 1366, 768);
        void Put(Profile.Places on, string name, object what) => File.WriteAllText(Path.Combine(on.Roaming, name), JsonSerializer.Serialize(what));
        string Notes(Profile.Places on) => File.ReadAllText(Path.Combine(on.Roaming, "notes.json"));
        Put(old, "settings.json", new Settings { OwnVersion = Settings.CurrentOwn, Language = "ru", NightDim = true, DockApps = [Path.Combine(root, "Старый", "Программы", "мессенджер.exe")], StartReminders = [new() { Title = "почта" }], WidgetTodos = [new() { Text = "раз", Created = DateTime.Now }] });
        Put(old, "notes.json", NotesStore.Notes);
        Put(old, "games.json", new[] { new Game { Name = "Космос 77", Exe = Path.Combine(root, "Старый", "Игры", "cosmos.exe") }, new Game { Name = "Башни" } });
        Put(here, "settings.json", new Settings { OwnVersion = Settings.CurrentOwn, Language = "ru" });
        Put(here, "notes.json", Array.Empty<Note>());
        string file = Path.Combine(root, "мой остров" + Profile.Extension), closed = Path.Combine(root, "с паролем" + Profile.Extension), other = Path.Combine(root, "не то" + Profile.Extension);
        File.WriteAllText(other, "это не профиль, а просто текст");
        string? answer = file;
        _profileAsk = _ => answer;
        _profilePlaces = old;
        _profileLast.Children.Clear();
        bool wine = System.Runtime.InteropServices.NativeLibrary.TryLoad("ntdll.dll", out var nt) && System.Runtime.InteropServices.NativeLibrary.TryGetExport(nt, "wine_get_version", out _);

        string Said() => _profileSays.IsVisible ? _profileSays.Text : "";
        List<string> Words(DependencyObject o) => Within(o).OfType<TextBlock>().Where(t => t.IsVisible).Select(t => t.Text).ToList();
        void Press(string text) => Within(ProfileHost).OfType<Button>().First(b => b.IsVisible && b.Content as string == text).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        bool Has(string text) => Within(ProfileHost).OfType<Button>().Any(b => b.IsVisible && b.Content as string == text);
        async Task Done() { for (int i = 0; i < 300 && _profileBusy; i++) await Task.Delay(50); await Task.Delay(250); }

        Expand();
        OpenSettingsAt(ProfileHost);
        await Task.Delay(1300);
        Snap(folder, "profile");
        check("in the settings, both ways", ProfileHost.IsVisible && Has(L.T("Сохранить профиль…")) && Has(L.T("Загрузить профиль…")) && !Has(L.T("Вернуть, как было")));

        // ---- out
        _settings.GeminiVoiceApiKey = "made-up";
        Press(L.T("Сохранить профиль…"));
        await Done();
        check($"«{Said()}»", File.Exists(file) && Said().StartsWith($"Готово: мой остров{Profile.Extension}. В нём все настройки, заметок: {NotesStore.Notes.Count}, дел: 1, напоминаний: 1, игр: 2, ") && Said().EndsWith("Ключ Gemini не вошёл: он переносится только с паролем.") && Has(L.T("Показать в папке")));
        Snap(folder, "profile-saved");
        answer = null;
        Press(L.T("Сохранить профиль…"));
        await Done();
        check("no file named: nothing", !_profileBusy && Said().StartsWith("Готово"));

        // ---- in, on another computer
        _profilePlaces = here;
        answer = other;
        Press(L.T("Загрузить профиль…"));
        await Done();
        check($"something else: «{Said()}»", _profileOpen == null && Said() == "Файл повреждён или это не профиль острова" && !Has(L.T("Загрузить и перезапустить")));
        answer = file;
        Press(L.T("Загрузить профиль…"));
        await Done();
        var says = Words(_profileInside);
        Snap(folder, "profile-look");
        check($"looked into: «{string.Join(" | ", says.Take(2))}»", says.Any(w => w.StartsWith("Профиль от ") && w.Contains(Environment.MachineName)) && says.Any(w => w.StartsWith("В нём все настройки, ")) && !File.Exists(Path.Combine(here.Incoming, "ready.json")) && Notes(here) == "[]");
        Press(L.T("Отмена"));
        check("left alone", _profileOpen == null && _profileInside.Children.Count == 0);
        Press(L.T("Загрузить профиль…"));
        await Done();
        Press(L.T("Загрузить и перезапустить"));
        await Done();
        check("made ready, and only that" + (Said().Length > 0 ? ": " + Said() : ""), _profileRestarted && File.Exists(Path.Combine(here.Incoming, "ready.json")) && Notes(here) == "[]");

        // ---- what the next start does
        _profileRestarted = false;
        var what = Profile.SwapIfWaiting(here);
        check("in its place: " + string.Join(", ", what?.Missing ?? []), what is { Kind: "loaded" } && Notes(here) == Notes(old) && what.Missing.SequenceEqual(["мессенджер", "Космос 77"]));
        ShowLastProfile();
        _pinnedOpen = false;
        SetMode(Mode.Compact);
        await Task.Delay(700);
        TellOfProfile();
        await Task.Delay(900);
        Snap(folder, "profile-told");
        check($"told: «{ToastTitle.Text}», «{ToastText.Text}»", _mode == Mode.Toast && ToastTitle.Text == "Профиль загружен" && ToastText.Text.Contains("Космос 77") && Profile.Last(here) is { Told: true });
        TellOfProfile();
        _pinnedOpen = true;
        Expand();
        OpenSettingsAt(ProfileHost);
        await Task.Delay(1200);
        _profileLast.BringIntoView();
        await Task.Delay(300);
        Snap(folder, "profile-last");
        check("said in the settings too, with the way back", Words(_profileLast).Any(w => w.Contains("загружен профиль с компьютера") && w.Contains("мессенджер, Космос 77")) && Has(L.T("Вернуть, как было")));
        Press(L.T("Вернуть, как было"));
        check("asked once more", !_profileRestarted && Has(L.T("Точно? Остров перезапустится")));
        Press(L.T("Точно? Остров перезапустится"));
        check("made ready", _profileRestarted);
        what = Profile.SwapIfWaiting(here);
        check("all as it was", what is { Kind: "back" } && Notes(here) == "[]");
        ShowLastProfile();
        check("and there again", Has(L.T("Снова поставить загруженный")));

        // ---- with a password (Wine has none of what makes the key)
        if (!wine)
        {
            _profilePlaces = old;
            _profilePassword!.Text = "три слова подряд";
            answer = closed;
            Press(L.T("Сохранить профиль…"));
            await Done();
            check($"sealed: «{Said()}»", SealedFile.IsSealed(closed) && Said().StartsWith("Готово") && !Said().Contains("Gemini"));
            _profilePlaces = here;
            _profilePassword.Text = "";
            Press(L.T("Загрузить профиль…"));
            await Done();
            Snap(folder, "profile-password");
            check($"without it: «{Said()}»", Said() == "Файл закрыт паролем: введите его" && Has("Открыть с паролем" + Profile.Extension));
            _profilePassword.Text = "три слова";
            Press("Открыть с паролем" + Profile.Extension);
            await Done();
            check($"another: «{Said()}»", Said() == "Пароль не подходит" && _profileOpen == null);
            _profilePassword.Text = "три слова подряд";
            Press("Открыть с паролем" + Profile.Extension);
            await Done();
            check("with it", _profileOpen is { About.Key: true } && Words(_profileInside).Any(w => w.EndsWith("И ключ Gemini.")));
            _profileRestarted = false;
            Press(L.T("Загрузить и перезапустить"));
            await Done();
            check("the key is sealed for this Windows user now", _profileRestarted && Profile.SwapIfWaiting(here) is { Kind: "loaded" } && JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path.Combine(here.Roaming, "settings.json")))!.GeminiVoiceApiKey == "made-up");
            _profilePassword.Text = "";
        }
        CloseProfile();
        ProfileSays("");
        _settings.GeminiVoiceApiKey = "";
        _profileAsk = null; _profilePlaces = null; _profileRestarted = false;
        _profileLast.Children.Clear();
        HomeMissed.Clear();
        try { Directory.Delete(root, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("own: " + ex.Message); }
    }
}
#endif
