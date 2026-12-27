using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: Settings → «Основные»: the whole profile into one file and out of one, for another computer (<see cref="Profile"/>). What a file holds
/// is shown before anything is changed; what was here before can be had back.
/// </summary>
public partial class MainWindow
{
    private Profile.Places? _profilePlaces;
    private Profile.Places ProfilePlaces => _profilePlaces ??= Profile.Places.Here();
    private readonly StackPanel _profileInside = new();
    private readonly TextBlock _profileSays = new() { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4) };
    private readonly StackPanel _profileLast = new();
    private TextBox? _profilePassword;
    private WrapPanel? _profileKeys;
    private Profile.Opened? _profileOpen;
    /// <summary>A file with a password that is still to be typed.</summary>
    private string _profileWaits = "";
    private bool _profileBusy;
#if DEBUG
    /// <summary>Tests: the files instead of Windows' questions, and what a new start would have been.</summary>
    private Func<bool, string?>? _profileAsk;
    private bool _profileRestarted;
#endif

    private void BuildProfileTile()
    {
        _profilePassword = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 30, MaxLength = 200 };
        System.Windows.Automation.AutomationProperties.SetName(_profilePassword, L.T("Пароль профиля"));
        _profilePassword.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && _profileWaits.Length > 0) { e.Handled = true; _ = LookIntoProfile(_profileWaits); } };
        var password = new DockPanel { Margin = new Thickness(0, 0, 0, 4), Children = { AtelierPlaceholder(_profilePassword, L.T("Пароль — по желанию")) } };
        Button Do(string style, string text, Action act)
        {
            var b = new Button { Style = (Style)FindResource(style), Content = text, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 0) };
            b.Click += (_, _) => act();
            return b;
        }
        _profileKeys = new WrapPanel
        {
            Margin = new Thickness(0, 6, 0, 2),
            Children = { Do("AccentPill", L.T("Сохранить профиль…"), () => _ = SaveProfile()), Do("ToolChip", L.T("Загрузить профиль…"), () => { if (AskProfileFile(save: false) is { } file) _ = LookIntoProfile(file); }) },
        };
        _profileSays.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        _profileSays.Visibility = Visibility.Collapsed;
        ProfileHost.Children.Add(SettingsTile(L.T("ПРОФИЛЬ: ПЕРЕНОС НА ДРУГОЙ КОМПЬЮТЕР"),
            SettingsHint(Edition.Study ? L.T("Одним файлом всё, что есть в острове: слова и ответы, заметки, дела с историей и снимками, напоминания, настройки.")
                : L.T("Одним файлом всё, что есть в острове: настройки, заметки, дела с историей и снимками, напоминания, игры, манга, обложки, время в программах, виджеты, темы, свои звуки и картинки, файлы с полки.")),
            password,
            SettingsHint(Edition.Study ? L.T("С паролем файл зашифрован. Без пароля ваши заметки прочтёт любой, у кого окажется файл. Забытый пароль не восстановить.")
                : L.T("С паролем файл зашифрован, и в нём есть ключ Gemini. Без пароля ваши заметки прочтёт любой, у кого окажется файл. Забытый пароль не восстановить.")),
            _profileKeys, _profileSays, _profileInside, _profileLast));
        ShowLastProfile();
    }

    private string? AskProfileFile(bool save)
    {
#if DEBUG
        if (_profileAsk is { } ask) return ask(save);
#endif
        var filter = L.T("Профиль острова") + "|*" + Profile.Extension;
        bool was = _pinnedOpen;
        _pinnedOpen = true;   // the panel waits for the answer
        try
        {
            Microsoft.Win32.FileDialog ask_ = save
                ? new Microsoft.Win32.SaveFileDialog { Title = L.T("Сохранить профиль"), FileName = $"{Edition.Name} {DateTime.Now:yyyy-MM-dd}{Profile.Extension}", Filter = filter, DefaultExt = Profile.Extension }
                : new Microsoft.Win32.OpenFileDialog { Title = L.T("Загрузить профиль"), Filter = filter + "|" + L.T("Все файлы") + "|*.*" };
            return ask_.ShowDialog(this) == true ? ask_.FileName : null;
        }
        finally { _pinnedOpen = was; }
    }

    private void ProfileSays(string text, bool bad = false)
    {
        _profileSays.Text = text;
        _profileSays.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _profileSays.SetResourceReference(TextBlock.ForegroundProperty, bad ? "Danger" : "Fg2");
    }

    /// <summary>The user's own folders the island only shows aren't in the file: he is told which.</summary>
    private static string StayedOutside(Profile.About a) => a.Outside.Count == 0 ? ""
        : " " + L.F("Ваши папки и большие файлы остались на месте, перенесите их сами: {0}.", string.Join(", ", a.Outside.Take(6)) + (a.Outside.Count > 6 ? "…" : ""));

    private void ProfileBusy(bool busy)
    {
        _profileBusy = busy;
        if (_profileKeys != null) (_profileKeys.IsEnabled, _profileKeys.Opacity) = (!busy, busy ? 0.5 : 1);
    }

    // ================================================================ out

    /// <summary>What is only in memory goes into its files.</summary>
    private void SaveEverything()
    {
        KeepNotes();
        _usage?.Save(wait: true);
        _games?.Save(wait: true);
        _mangas?.Save(wait: true);
        if (!_settings.Save()) throw new Profile.Trouble(L.T("Файл настроек не записывается"));
    }

    private async Task SaveProfile()
    {
        if (_profileBusy || AskProfileFile(save: true) is not { } file) return;
        ProfileBusy(true);
        ProfileSays(L.T("Собираю…"));
        try
        {
            SaveEverything();
            string password = _profilePassword!.Text.Trim(), key = _settings.GeminiVoiceApiKey;
            bool starts = StartsWithWindows();
            var places = ProfilePlaces;
            long shown = 0;
            var about = await Task.Run(() => Profile.Save(file, password, key, starts, Updater.Display, places, n =>
            {
                if (n - Interlocked.Read(ref shown) < 5 << 20) return;
                Interlocked.Exchange(ref shown, n);
                Dispatcher.BeginInvoke(() => { if (_profileBusy) ProfileSays(L.F("Собираю… {0}", DownloadWatcher.FormatBytes(n))); });
            }));
            ProfileSays(L.F("Готово: {0}. В нём {1}, {2}.", Path.GetFileName(file), Profile.Words(about), DownloadWatcher.FormatBytes(new FileInfo(file).Length)) + StayedOutside(about)
                + (key.Length > 0 && password.Length == 0 ? " " + L.T("Ключ Gemini не вошёл: он переносится только с паролем.") : ""));
            var show = new Button { Style = (Style)FindResource("ToolChip"), Content = L.T("Показать в папке"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 4) };
            show.Click += (_, _) => SafeShell.ShowInFolder(file);
            _profileInside.Children.Clear();
            _profileInside.Children.Add(show);
            Log.Write($"profile: saved{(password.Length > 0 ? ", sealed" : "")}");
        }
        catch (Exception ex) when (ex is Profile.Trouble or IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        {
            Log.Write("profile: save: " + ex.GetType().Name + ": " + ex.Message);
            ProfileSays(L.T("Не удалось сохранить") + ": " + ex.Message, bad: true);
        }
        finally { ProfileBusy(false); }
    }

    // ================================================================ in

    /// <summary>What is in it is shown; nothing is changed yet.</summary>
    private async Task LookIntoProfile(string file)
    {
        if (_profileBusy) return;
        CloseProfile();
        ProfileBusy(true);
        ProfileSays(L.T("Открываю…"));
        try
        {
            var password = _profilePassword!.Text.Trim();
            var places = ProfilePlaces;
            _profileOpen = await Task.Run(() => Profile.Open(file, password, places));
            _profileWaits = "";
            ProfileSays("");
            ShowProfile(_profileOpen.About);
        }
        catch (Profile.Trouble t)
        {
            ProfileSays(t.Message, bad: true);
            bool sealed_ = false;
            try { sealed_ = SealedFile.IsSealed(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* said already */ }
            if (sealed_)
            {
                // the password is asked for where it is typed, and the file is opened from there
                _profileWaits = file;
                var open = new Button { Style = (Style)FindResource("ToolChip"), Content = L.F("Открыть {0}", Path.GetFileName(file)), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 4) };
                open.Click += (_, _) => _ = LookIntoProfile(file);
                _profileInside.Children.Add(open);
                _profilePassword!.Focus();
                _profilePassword.SelectAll();
            }
        }
        finally { ProfileBusy(false); }
    }

    private void CloseProfile()
    {
        _profileOpen?.Dispose();
        _profileOpen = null;
        _profileInside.Children.Clear();
    }

    private void ShowProfile(Profile.About a)
    {
        TextBlock Say(string text, bool muted = true)
        {
            var t = new TextBlock { Text = text, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            t.SetResourceReference(TextBlock.ForegroundProperty, muted ? "Fg2" : "Fg");
            return t;
        }
        var go = new Button { Style = (Style)FindResource("AccentPill"), Content = L.T("Загрузить и перезапустить"), Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 0) };
        go.Click += (_, _) => _ = TakeProfile();
        var no = new Button { Style = (Style)FindResource("GhostPill"), Content = L.T("Отмена"), Padding = new Thickness(12, 7, 12, 7) };
        no.Click += (_, _) => { CloseProfile(); ProfileSays(""); };
        var plate = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 4, 0, 6), Child = new StackPanel
        {
            Children =
            {
                Say(L.F("Профиль от {0}, компьютер {1}, версия {2}", a.Made.ToString("d MMMM yyyy, HH:mm", Loc.Culture), a.Computer, a.Version), muted: false),
                Say(L.F("В нём {0}.", Profile.Words(a)) + (a.Key ? " " + L.T("И ключ Gemini.") : "") + StayedOutside(a)),
                Say(L.T("Он заменит всё, что сейчас есть в этом острове. Прежнее не пропадёт: вернуть его можно будет здесь же.")),
                Say(L.T("Не переносятся входы на сайтах (чаты, Яндекс Музыка): Windows шифрует их для одного компьютера, войдите заново. ИИ-агентов подключите снова в их разделе.")),
                new WrapPanel { Margin = new Thickness(0, 4, 0, 0), Children = { go, no } },
            },
        } };
        plate.SetResourceReference(Border.BackgroundProperty, "ChipBg");
        _profileInside.Children.Clear();
        _profileInside.Children.Add(plate);
        Dispatcher.BeginInvoke(() => plate.BringIntoView(), System.Windows.Threading.DispatcherPriority.Background);
    }

    private async Task TakeProfile()
    {
        if (_profileBusy || _profileOpen is not { } open) return;
        ProfileBusy(true);
        ProfileSays(L.T("Распаковываю…"));
        try
        {
            var places = ProfilePlaces;
            bool starts = StartsWithWindows();
            await Task.Run(() =>
            {
                var shortcuts = AppIndex.Shortcuts();
                Profile.Prepare(open, places, Settings.Seal, starts, name => shortcuts.GetValueOrDefault(name)?.Path);
            });
            CloseProfile();
            RestartForProfile();
        }
        catch (Exception ex) when (ex is Profile.Trouble or IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        {
            Log.Write("profile: load: " + ex.GetType().Name + ": " + ex.Message);
            ProfileSays(L.T("Не удалось загрузить, ничего не изменилось") + ": " + ex.Message, bad: true);
        }
        finally { ProfileBusy(false); }
    }

    /// <summary>A new copy starts, waits till this one has written its last and is gone, and puts the profile in place before it reads anything.</summary>
    private void RestartForProfile()
    {
#if DEBUG
        if (_profileAsk != null) { _profileRestarted = true; return; }
#endif
        try
        {
            ((App)Application.Current).ReleaseSingleInstance();
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--restart --after {Environment.ProcessId}") { UseShellExecute = false })?.Dispose();
            Close();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { ProfileSays(L.T("Закройте остров и запустите его снова: профиль встанет на место при запуске"), bad: true); Log.Write("profile: restart: " + ex.Message); }
    }

    // ================================================================ what was done, and back

    /// <summary>In the tile: what was loaded when, what of it isn't here, the way back.</summary>
    private void ShowLastProfile()
    {
        _profileLast.Children.Clear();
        if (Profile.Last(ProfilePlaces) is not { } last) return;
        bool back = last.Kind == "back";
        var said = new TextBlock
        {
            FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6),
            Text = (back ? L.F("{0} возвращён прежний профиль.", last.When.ToString("d MMMM, HH:mm", Loc.Culture)) : L.F("{0} загружен профиль с компьютера {1}.", last.When.ToString("d MMMM, HH:mm", Loc.Culture), last.About.Computer))
                + (last.Missing.Count > 0 ? " " + L.F("На этом компьютере не нашлось: {0}.", string.Join(", ", last.Missing.Take(25)) + (last.Missing.Count > 25 ? "…" : "")) : ""),
        };
        said.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        bool sure = false;
        var way = new Button { Style = (Style)FindResource("ToolChip"), Content = back ? L.T("Снова поставить загруженный") : L.T("Вернуть, как было"), HorizontalAlignment = HorizontalAlignment.Left };
        way.Click += (_, _) =>
        {
            if (!sure) { sure = true; way.Content = L.T("Точно? Остров перезапустится"); return; }
            try { SaveEverything(); Profile.PrepareBack(ProfilePlaces, last, StartsWithWindows()); RestartForProfile(); }
            catch (Exception ex) when (ex is Profile.Trouble or IOException or UnauthorizedAccessException) { Log.Write("profile: back: " + ex.Message); ProfileSays(L.T("Не получилось") + ": " + ex.Message, bad: true); }
        };
        _profileLast.Children.Add(said);
        _profileLast.Children.Add(way);
    }

    /// <summary>After a start with another profile: said once.</summary>
    private void TellOfProfile()
    {
        if (Settings.ReadOnly && _profilePlaces == null) return;
        if (Profile.Failed(ProfilePlaces))
        {
            ShowToast("\uE783", L.T("Профиль не встал на место"), L.T("Всё осталось как было: файлы острова держит другая программа. Попробуйте ещё раз"), () => OpenSettingsAt(ProfileHost), ms: 9000, keep: true);
            return;
        }
        if (Profile.Last(ProfilePlaces) is not { Told: false } last) return;
        Profile.Told(ProfilePlaces, last);
        var words = last.Kind == "back" ? L.T("Всё снова так, как было до загрузки") : last.Missing.Count > 0 ? L.F("Не нашлось на этом компьютере: {0}", string.Join(", ", last.Missing.Take(4)) + (last.Missing.Count > 4 ? "…" : "")) : Profile.Words(last.About);
        ShowToast("\uE8F9", last.Kind == "back" ? L.T("Прежний профиль вернулся") : L.T("Профиль загружен"), words, () => OpenSettingsAt(ProfileHost), (Brush)FindResource("Accent"), ms: 9000, keep: true);
    }
}
