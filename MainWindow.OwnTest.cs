#if DEBUG   // a look at what this build adds: not in the release build
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; [opening|home]" ("base:home": with the settings the program comes with; otherwise with everything that can move and glow on): pictures of the day page, notes with reminders, a message with the sender's photo, the opening settings and Home, on made-up data.</summary>
public partial class MainWindow
{
    private async Task RunOwnTestAsync(string folder, string only)
    {
        try { await OwnTestAsync(folder, only); }
        catch (Exception e) { Log.Write("own: stopped: FAIL: " + e); Application.Current.Shutdown(); }   // otherwise it would wait for ever, without a word
    }

    private async Task OwnTestAsync(string folder, string only)
    {
        BeginDemo();
        Loc.Init("ru");
        Directory.CreateDirectory(folder);
        Island.IsHitTestVisible = false;
        _settings.ExpandOnHover = false;
        _settings.NewYearMode = "off";
        _settings.Character = "eyes";
        _settings.AtelierTipShown = true;   // it comes by itself after a while
        _settings.LiteGraphics = Lite;       // so do light graphics, with a notice, where the frames are late
        // whatever the settings file holds, it starts from how the program comes
        _settings.Ghost = false; _settings.OpenHotkey = "Ctrl+Alt+O"; _settings.HomeWidgets.Clear(); _settings.HomeButtons.Clear(); _settings.HomeMinis.Clear(); _settings.HomePlaces.Clear(); _settings.TileOrder.Clear(); _settings.DockApps.Clear();
        bool asItComes = only.StartsWith("base:");
        if (asItComes) only = only[5..];
        var comes = new Settings();
        (_settings.MotionLevel, _settings.Reactive, _settings.ShowShadow, _settings.CapsuleFps) = asItComes ? (comes.MotionLevel, comes.Reactive, comes.ShowShadow, comes.CapsuleFps) : ("full", true, true, 0);
        ApplyMotionLevel();
        ApplyLook();
        SyncBeat();
        BuildHome();
        if (only is not ("" or "homes") && Environment.GetCommandLineArgs().Contains("--light")) ToggleTheme();
        _pinnedOpen = true;
        int bad = 0;
        void Check(string what, bool ok) { if (!ok) bad++; Log.Write($"own: {what} -> {(ok ? "ok" : "FAIL")}"); }
        // a notice nobody asked for changes what a check sees of the capsule: the log tells of each
        string told = "";
        var notices = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        notices.Tick += (_, _) =>
        {
            string now = _mode == Mode.Toast ? ToastTitle.Text + " / " + ToastText.Text : "";
            if (now != told && now.Length > 0) Log.Write("own: a notice on the island: " + now);
            told = now;
        };
        notices.Start();
        // "scenes+pace": one after another in one program, as all of them are run
        foreach (var some in only.Split('+')) await Parts(some);
        async Task Parts(string only)
        {
            if (only is "" or "opening") await OwnOpeningAsync(folder, Check);
            if (only is "" or "home" or "homes") await OwnHomeAsync(folder, Check, sheets: only == "homes");
            if (only is "" or "time") await OwnTimeAsync(folder, Check);
            if (only is "" or "keys") await OwnKeysAsync(folder, Check);
            if (only is "" or "todo") await OwnTodoAsync(folder, Check);
            if (only is "" or "scenes") await OwnScenesAsync(folder, Check);
            if (only is "" or "decors") await OwnDecorsAsync(folder, Check);
            if (only is "" or "looks") await OwnLooksAsync(folder, Check);
            if (only is "" or "decormoves") await OwnDecorMovesAsync(folder, Check);
            if (only is "" or "like") await OwnLikeAsync(folder, Check);
            if (only == "likepage") await OwnLikePageAsync(folder, Check);   // needs browsers: a real Windows
            if (only is "" or "files") await OwnFilesAsync(folder, Check);
            if (only is "" or "sides") await OwnSidesAsync(folder, Check);
            if (only is "" or "sides" or "circles") await OwnCirclesAsync(folder, Check);
            if (only is "" or "notes") await OwnNotesAsync(folder, Check);
            if (only is "" or "sweep") await OwnSweepAsync(folder, Check);
            if (only is "" or "start") await OwnStartAsync(folder, Check);
            if (only is "" or "profile") await OwnProfileAsync(folder, Check);
            if (only == "profilepack") OwnProfilePack(folder);   // for .github/carry.ps1
            if (only == "noteshand") await OwnNotesHandAsync(folder, Check);   // the mouse and the keyboard for real
            if (only == "sweepreal") await OwnSweepRealAsync(folder, Check);   // real programs are closed (our own): only when asked for
            if (only == "sweepbrowsers") await OwnSweepBrowsersAsync(folder, Check);   // needs browsers: a real Windows
            if (only is "" or "characters") await OwnCharactersAsync(folder, Check);
            if (only is "" or "gamescenes") await OwnGameScenesAsync(folder, Check);
            if (only is "" or "gamelooks") await OwnGameLooksAsync(folder, Check);
            if (only is "" or "fun") await OwnFunAsync(folder, Check);
            if (only is "" or "manga") await OwnMangaAsync(folder, Check);
            if (only is "" or "study") await OwnStudyAsync(folder, Check);
            if (only == "edition") await OwnEditionAsync(folder, Check);   // with --study
            if (only is "" or "stats") await OwnStatsAsync(folder, Check);
            if (only is "" or "plates") await OwnPlatesAsync(folder, Check);
            if (only == "tones") await OwnPlateColoursAsync(folder, Check);   // a piece of "plates"
            if (only is "" or "decor") await OwnDecorAsync(folder, Check);
            if (only == "hear") await OwnHearAsync(folder, Check);   // aloud: only when asked for
            if (only is "tabs" or "hand") await OwnTabsAsync(folder, Check);   // the mouse is taken for it: only when asked for
            if (only == "capture") await OwnCaptureAsync(folder, Check);
            if (only is "pokes" or "hand") await OwnPokesAsync(folder, Check);
            if (only is "leaves" or "hand") await OwnLeavesAsync(folder, Check);
            if (only is "" or "pace") await OwnPaceAsync(folder, Check);
            if (only == "beat") await OwnBeatAsync(Check);   // a piece of "pace"
            if (only is "" or "shadow") await SameShadowAsync(folder, Check);
            if (only == "moves") await OwnMovesAsync(folder, Check);
            if (only == "much") await OwnMuchAsync(folder, Check);
            if (only.StartsWith("frames")) await OwnFramesAsync(folder, only, Check);   // time stands from there on: by itself
            if (only == "screen") await OwnScreenAsync(folder, Check);   // the mouse and the screen are taken for it
            if (only.StartsWith("aged")) await OwnAgedAsync(folder, Check, only);   // some minutes: only when asked for
            if (only == "rooms") await OwnRoomsAsync(folder, Check);
            if (only is "" or "covers") await OwnCoversAsync(folder, Check);
            if (only is "" or "share") await OwnShareAsync(folder, Check);
            if (only is "" or "shelves") await OwnShelvesAsync(folder, Check);
            if (only == "lookmoves") await OwnLookMovesAsync(folder, Check);   // the screen itself: only when asked for
            if (only is "busy" or "hand") await OwnBusyAsync(folder, Check);   // a measurement
            if (only.StartsWith("load")) await OwnLoadAsync(folder, Check, only);
            if (only == "blurcost") await OwnBlurCostAsync(folder, Check);
            if (only == "scenery") await OwnSceneryAsync(folder, Check);
            if (only == "wintercost") await OwnWinterCostAsync(Check);   // a real Windows
            if (only.StartsWith("film-")) await OwnFilmAsync(folder, only[5..]);
        }
        if (only.Length > 0) { Log.Write($"own: done, {bad} failed"); Application.Current.Shutdown(); return; }

        // ---- the day
        _usage = new DayUsage(Path.Combine(folder, "usage-demo.json"));
        TabDay.IsChecked = true;
        Expand();
        await Task.Delay(1500);
        Snap(folder, "day-empty");
        var today = DateTime.Today;
        (string Key, string Name, int[] Minutes)[] apps =
        [
            ("chrome", "Google Chrome", [0, 34, 41, 12, 20, 8, 25]), ("telegram", "Telegram", [6, 9, 4, 12, 7, 10, 6]), ("code", "Visual Studio Code", [0, 0, 11, 38, 30, 0, 22]),
            ("figma", "Figma", [0, 0, 0, 0, 0, 34, 5]), ("discord", "Discord", [0, 3, 0, 5, 0, 6, 0]), ("explorer", "Проводник", [1, 2, 1, 2, 1, 1, 1]),
            ("yandexmusic", "Яндекс Музыка", [1, 0, 2, 0, 1, 1, 0]), ("calc", "Калькулятор", [0, 0, 1, 1, 0, 0, 0]), ("mspaint", "Paint", [0, 0, 0, 0, 0, 2, 0]), ("notepad", "Блокнот", [0, 0, 0, 1, 0, 0, 0]),
        ];
        for (int back = 0; back < 4; back++)
            foreach (var a in apps)
                for (int h = 0; h < a.Minutes.Length; h++)
                    if (a.Minutes[h] > 0) _usage.Add(today.AddDays(-back).AddHours(9 + h + (h > 2 ? 1 : 0)), a.Key, a.Minutes[h] * (60 - back * 7), a.Name, @"C:\demo\" + a.Key + ".exe");
        for (int i = 0; i < 23; i++) _usage.AddTrack(today);
        for (int i = 0; i < 4; i++) _usage.AddShot(today);
        _usage.AddTimer(today); _usage.AddTimer(today); _usage.AddQuiet(today, 4800);
        RenderDay();
        await Task.Delay(900);
        Snap(folder, "day");
        _dayBack = 1; RenderDay();
        await Task.Delay(700);
        Snap(folder, "day-yesterday");
        _dayBack = 99; RenderDay();
        Check("the oldest day is where the arrows stop", _dayBack == 3);

        // ---- Yandex Music among the sources, and a song liked while it played there
        TabMusic.IsChecked = true;
        _musicSource = MusicPlayers.All[0];
        ShowMusicPart();
        await Task.Delay(900);
        Check($"Yandex Music is chosen, all the sources stand in one row ({MusicChips.ActualWidth:0}x{MusicChips.ActualHeight:0})",
            MusicChips.Children.OfType<RadioButton>().First() is { IsChecked: true, Tag: "yandex" } && MusicChips.ActualHeight < 40);
        Snap(folder, "music");
        MediaService.WebPlayerName = "Яндекс Музыка";
        _lastMedia = new MediaSnapshot("Кукушка", "Кино", MediaService.WebPlayerName, "msedgewebview2.exe", null, true, TimeSpan.Zero, DateTimeOffset.Now, TimeSpan.FromMinutes(4));
        Like_Click(this, new RoutedEventArgs());
        Check("the song knows it played on the island", _settings.LikedTracks.Contains("Кино — Кукушка") && _settings.LikedHere.Contains("Кино — Кукушка")
            && _settings.LikedFrom.GetValueOrDefault("Кино — Кукушка") == "Яндекс Музыка" && !_settings.LikedLinks.ContainsKey("Кино — Кукушка"));
        MediaService.WebPlayerName = "";
        await Task.Delay(500);

        // ---- notes
        TabNotes.IsChecked = true;
        await Task.Delay(500);
        var notes = NotesStore.Notes;
        RemindOfNote(notes[1], today.AddDays(1).AddHours(9));
        Check("a reminder knows its note", ReminderOf(notes[1]) != null && _settings.Reminders.Count(r => r.Note == notes[1].Id) == 1);
        RemindOfNote(notes[1], today.AddDays(1).AddHours(19));
        Check("a second one replaces the first", _settings.Reminders.Count(r => r.Note == notes[1].Id) == 1);
        var fresh = new Note { Text = "Позвонить в сервис завтра в 9:30" };
        notes.Insert(0, fresh);
        OfferReminder(fresh);
        RenderNotes();
        await Task.Delay(900);
        Check("a time in the text is offered", _noteOffer is { } o && o.When == today.AddDays(1).AddHours(9.5));
        Snap(folder, "notes-offer");
        RemindOfNote(fresh, _noteOffer!.Value.When);
        Check("the notice leaves the time out: " + ReminderOf(fresh)?.Title, ReminderOf(fresh)?.Title == "Позвонить в сервис");
        _noteAsking = notes[2]; RenderNotes();
        await Task.Delay(900);
        Snap(folder, "notes-when");
        _noteAsking = null;

        // a reminder rings: a click on its card opens its note
        _pinnedOpen = false;
        SetMode(Mode.Compact);
        await Task.Delay(700);
        _settings.RemindersRingOnce = true;
        ReminderOf(fresh)!.When = DateTime.Now.AddSeconds(-1);
        CheckReminders(DateTime.Now);
        await Task.Delay(1200);
        Check("it rings under the island: " + _ringCard?.TestState.Title, _ringCard?.TestState is { Shown: true, Title: "Позвонить в сервис" });
        TabHome.IsChecked = true;
        OpenReminder(fresh.Id);
        Answered(ReminderOf(fresh) ?? _settings.Reminders.First(r => r.Note == fresh.Id));
        await Task.Delay(700);
        Check("a click opens the note", TabNotes.IsChecked == true && _openNotes.Contains(fresh) && ReminderOf(fresh) == null);
        ForgetNoteReminder(notes[2]);
        SetMode(Mode.Compact);
        await Task.Delay(900);

        // ---- a message with the sender's photo
        static BitmapImage Picture(Color a, Color b, string letter)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawEllipse(new LinearGradientBrush(a, b, 60), null, new Point(48, 48), 48, 48);
                var t = new FormattedText(letter, Loc.Culture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 44, Brushes.White, 1);
                dc.DrawText(t, new Point(48 - t.Width / 2, 48 - t.Height / 2));
            }
            var rtb = new RenderTargetBitmap(96, 96, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            var ms = new MemoryStream(); enc.Save(ms); ms.Position = 0;
            var img = new BitmapImage();
            img.BeginInit(); img.CacheOption = BitmapCacheOption.OnLoad; img.StreamSource = ms; img.EndInit(); img.Freeze();
            return img;
        }
        var logo = Picture(Color.FromRgb(0x2A, 0xAB, 0xEE), Color.FromRgb(0x22, 0x9E, 0xD9), "T");
        var face = Picture(Color.FromRgb(0xFF, 0x8A, 0x5E), Color.FromRgb(0xBF, 0x5A, 0xF2), "А");
        ShowNotice(new NotificationMirror.Message("Telegram", "Анна", "Привет! Ты сегодня свободен вечером?", logo, face));
        await Task.Delay(1300);
        Check("the sender's face with the messenger on it", ToastFrom.Visibility == Visibility.Visible && (ToastBadge.Background as ImageBrush)?.ImageSource == face);
        Snap(folder, "message-photo");
        SetMode(Mode.Compact);
        await Task.Delay(700);
        _settings.SenderPictures = false;
        ShowNotice(new NotificationMirror.Message("Telegram", "Анна", "Привет! Ты сегодня свободен вечером?", logo, face));
        await Task.Delay(1300);
        Check("switched off: the logo", ToastFrom.Visibility != Visibility.Visible && (ToastBadge.Background as ImageBrush)?.ImageSource == logo);
        _settings.SenderPictures = true;

        // ---- settings
        _pinnedOpen = true;
        TabSettings.IsChecked = true;
        Expand();
        ShowSettingsPageOf(NotifyPhotoSwitch);
        await Task.Delay(1200);
        Snap(folder, "settings-messages");
        ShowSettingsPageOf(UpdateStatus);
        await Task.Delay(900);
        Snap(folder, "settings-general");
        Check("the original's updates are off: " + UpdateStatus.Text, UpdateStatus.Text.StartsWith("Своя сборка") && CheckUpdatesButton.Visibility != Visibility.Visible);
        TabHome.IsChecked = true;
        await Task.Delay(1500);
        Snap(folder, "home");
        Log.Write($"own: done, {bad} failed");
        Application.Current.Shutdown();
    }

    /// <summary>What the cursor, a click and the key do: the settings of it, and a key taken by pressing it.</summary>
    private async Task OwnOpeningAsync(string folder, Action<string, bool> check)
    {
        TabSettings.IsChecked = true;
        Expand();
        _settings.ExpandOnHover = true;
        ShowSettingsPageOf(OpeningHost);
        await Task.Delay(1300);
        Snap(folder, "opening");
        check("as before: the delay is offered, nothing about the see-through island", HoverDelayHost.IsVisible && YieldBlock.IsVisible && !GhostHost.IsVisible);
        var chips = FindAll<RadioButton>(OpeningHost).ToList();
        chips.First(c => (string)c.Tag == "through").IsChecked = true;
        await Task.Delay(700);
        Snap(folder, "opening-through");
        check("see-through: its click and look are offered instead", _settings.Ghost && GhostHost.IsVisible && !HoverDelayHost.IsVisible && !YieldBlock.IsVisible);
        FindAll<RadioButton>(GhostHost).First(c => (string)c.Tag == "rightdouble").IsChecked = true;
        check("the click is kept", _settings.GhostOpen == "rightdouble");

        var picker = FindAll<Views.KeyPicker>(OpenKeyHost).First();
        var keys = (Button)picker.Children[0];
        void Press() => keys.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Press();
        await Task.Delay(300);
        Snap(folder, "opening-key");
        check("the keys are waited for: " + keys.Content, picker.IsListening);
        picker.Press(0x4B, 0);
        check("a letter alone is refused, it waits on", picker.IsListening && _settings.OpenHotkey == "Ctrl+Alt+O");
        picker.Press(0x4B, Hotkeys.Ctrl | Hotkeys.Shift);
        check("with Ctrl+Shift it is taken: " + keys.Content, !picker.IsListening && _settings.OpenHotkey == "Ctrl+Shift+K" && (string)keys.Content == "Ctrl+Shift+K");
        Press(); picker.Press(0x1B, 0);
        check("Esc leaves it", !picker.IsListening && _settings.OpenHotkey == "Ctrl+Shift+K");
        Press(); picker.Press(0x53, Hotkeys.Ctrl | Hotkeys.Alt);
        await Task.Delay(300);
        Snap(folder, "opening-key-taken");
        check("the island's own key is refused: " + OpenKey.Trouble, _settings.OpenHotkey == "Ctrl+Shift+K" && (string)keys.Content == "Ctrl+Shift+K" && OpenKey.Trouble != null);
        ((Button)picker.Children[1]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        check("switched off", _settings.OpenHotkey == "" && (string)keys.Content == L.T("Назначить клавишу"));
        PickKey(OpenKey, "Ctrl+Alt+O");
        chips.First(c => (string)c.Tag == "open").IsChecked = true;
        await Task.Delay(300);
        check("back to opening under the cursor", !_settings.Ghost && _settings.ExpandOnHover && HoverDelayHost.IsVisible);
        ShowSettingsPageOf(OpenHotkeyHost);
        await Task.Delay(900);
        Snap(folder, "opening-actions");
        _settings.ExpandOnHover = false;
    }
}
#endif
