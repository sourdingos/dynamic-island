#if DEBUG   // a look at the heart: not in the release build
using System.Diagnostics;
using System.IO;
using System.Windows;
using DynamicIsland.Services;
using Microsoft.Web.WebView2.Core;

namespace DynamicIsland;

/// <summary>
/// "--run own &lt;folder&gt; like": the heart beside the capsule, for which music it comes, what a click does and what it says when
/// the service didn't take it. "likepage": the button itself found and pressed on a made-up page like the service's, in the
/// island's own player, in a program made as the service's own is and in browsers, seen and out of sight (a real Windows only).
/// </summary>
public partial class MainWindow
{
    private void PlayMade(string title, string artist, string app)
    {
        _demoMedia = title.Length == 0 ? null : new MediaSnapshot(title, artist, MediaService.PrettyAppName(app), app, DemoArt(), true, TimeSpan.FromSeconds(20), DateTimeOffset.Now, TimeSpan.FromMinutes(4));
        UpdateMediaUi();
    }

    private async Task OwnLikeAsync(string folder, Action<string, bool> check)
    {
        _settings.Karaoke = false; _settings.MusicHeart = "yandex"; _settings.LikedTracks.Clear();
        _settings.Parts = new MiniParts(); BuildMinis();
        _pinnedOpen = false; SetMode(Mode.Compact);
        await Task.Delay(1000);
        bool Heart() => _heart!.View is { Visibility: Visibility.Visible, Opacity: > 0.95 } && _sidesShown;
        bool Lit() => _heart!.View.Shown.On;

        PlayMade("Группа крови", "Кино", "Spotify.exe"); await Task.Delay(1200);
        check("another player: no heart", !Heart() && !_sidesShown);
        PlayMade("Кукушка", "Кино", "ru.yandex.desktop.music"); await Task.Delay(1400);
        var at = _heart!.View.TransformToAncestor(Root).TransformBounds(new Rect(_heart.View.RenderSize));
        var isl = Island.TransformToAncestor(Root).TransformBounds(new Rect(Island.RenderSize));
        check($"Yandex Music plays: a heart to the right of the capsule ({at.X:0} after {isl.Right:0}), not lit", Heart() && !Lit() && at.X >= isl.Right + 6 && at.X < isl.Right + 12);
        SnapFolded(folder, "like-heart");

        var asked = new List<bool>();
        YandexLike.Answer answer = YandexLike.Answer.On;
        TestYandex = on => { asked.Add(on); return Task.FromResult(answer); };
        _heart.View.Press!(); await Task.Delay(700);
        check($"clicked: the service's button is asked for a like, the heart is lit, the song is in the favourites ({_mode})", asked is [true] && Lit() && _settings.LikedTracks is ["Кино — Кукушка"] && _settings.LikedFrom["Кино — Кукушка"] == "Яндекс Музыка" && _mode == Mode.Compact);
        SnapFolded(folder, "like-lit");
        answer = YandexLike.Answer.Off;
        _heart.View.Press!(); await Task.Delay(700);
        check("clicked again: taken back, in both places", asked is [true, false] && !Lit() && _settings.LikedTracks.Count == 0);

        // the service doesn't take it
        answer = YandexLike.Answer.NoButton;
        _heart.View.Press!(); await Task.Delay(900);
        check($"no button found: said so ({ToastTitle.Text} / {ToastText.Text}), the heart isn't lit, the song is kept here", _mode == Mode.Toast && !Lit() && _settings.LikedTracks.Count == 1);
        await Task.Delay(400);
        SnapFolded(folder, "like-refused");
        await Task.Delay(5500);
        answer = YandexLike.Answer.On;
        _heart.View.Press!(); await Task.Delay(700);
        check("once more: taken now", Lit() && _settings.LikedTracks.Count == 1);

        // another song: nothing of the one before
        PlayMade("Пачка сигарет", "Кино", "ru.yandex.desktop.music"); await Task.Delay(900);
        check("another song: not lit", Heart() && !Lit());
        PlayMade("Кукушка", "Кино", "ru.yandex.desktop.music"); await Task.Delay(900);
        check("the liked one again: lit", Heart() && Lit());

        // the Music tab's heart is the same one
        TabMusic.IsChecked = true; _pinnedOpen = true; Expand(); await Task.Delay(1200);
        answer = YandexLike.Answer.Off;
        LikeButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Task.Delay(700);
        check("the heart of the Music tab asks the service too", asked[^1] == false && _settings.LikedTracks.Count == 0 && (string)LikeButton.Content == "\uEB51");
        _pinnedOpen = false; SetMode(Mode.Compact); await Task.Delay(1500);
        check("…and the one beside the capsule follows", Heart() && !Lit());

        // for any music, for none, one of the user's own
        int before = asked.Count;
        _settings.MusicHeart = "any"; PlayMade("Группа крови", "Кино", "Spotify.exe"); await Task.Delay(1200);
        _heart.View.Press!(); await Task.Delay(600);
        check("for any music: a heart too, only the island's favourites", Heart() && Lit() && asked.Count == before && _settings.LikedTracks is ["Кино — Группа крови"]);
        _settings.MusicHeart = "none"; await Task.Delay(700);
        check("for none: it goes", !Heart());
        _settings.MusicHeart = "any"; _settings.Parts.Left.Add(new MiniPart { Id = LikePart }); BuildMinis(); await Task.Delay(1500);
        check("the user has put one to the left: only that one", _heart.View.Visibility == Visibility.Collapsed && _sideMinis.Count(m => m.Kind.Id == LikePart && m.View is { IsVisible: true, Opacity: > 0.9 }) == 1);
        _settings.Parts = new MiniParts(); BuildMinis();
        PlayMade("", "", ""); await Task.Delay(1200);
        check("the music is over: no heart", !Heart());
        TestYandex = null; _settings.MusicHeart = "yandex"; _settings.LikedTracks.Clear();
    }

    /// <summary>The button itself, in real windows: a page of our own that looks like the service's to a screen reader.</summary>
    private async Task OwnLikePageAsync(string folder, Action<string, bool> check)
    {
        var page = Path.GetFullPath(Path.Combine(".github", "pages", "like.html"));
        if (!File.Exists(page)) { check("the page is there: " + page, false); return; }

        // in the island's own player: the page stands in for the site (its address leads to our folder)
        var site = MusicPlayers.ById("yandex");
        await OpenMusicSiteAsync(site, "about:blank");
        if (_musicWeb?.CoreWebView2 is { } core)
        {
            core.SetVirtualHostNameToFolderMapping("music.yandex.ru", Path.GetDirectoryName(page)!, CoreWebView2HostResourceAccessKind.Allow);
            core.Navigate("https://music.yandex.ru/like.html");
            await Task.Delay(4000);
            _demoMedia = null;
            _lastMedia = new MediaSnapshot("Кукушка", "Кино", MediaService.WebPlayerName, "msedgewebview2.exe", null, true, TimeSpan.Zero, DateTimeOffset.Now, TimeSpan.FromMinutes(4));
            FollowSong();
            var m = _lastMedia;
            var first = await LookHereAsync();
            var on = await LikeInYandexAsync(m, true);
            var kept = await LikeInYandexAsync(m, true);
            var title = await core.ExecuteScriptAsync("document.title");
            var off = await LikeInYandexAsync(m, false);
            check($"the island's own player: {first}, liked {on}, once more {kept} (not pressed twice), back {off}; the page says {title}",
                first == YandexLike.Answer.Off && on == YandexLike.Answer.On && kept == YandexLike.Answer.On && off == YandexLike.Answer.Off && title.Contains("[liked]"));
        }
        else check("the island's own player opened", false);
        CloseMusicSite();
        _lastMedia = null;

        // in browsers, in a window of a page alone, and in a program made as the service's own is (Electron)
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string address = new Uri(page).AbsoluteUri, edge = Path.Combine(programs + " (x86)", "Microsoft", "Edge", "Application", "msedge.exe"), chrome = Path.Combine(programs, "Google", "Chrome", "Application", "chrome.exe");
        string[] Chromium(string name, string last) => ["--user-data-dir=" + Path.Combine(Path.GetTempPath(), "atoll-like-" + name), "--no-first-run", "--no-default-browser-check", "--window-size=1000,700", "--window-position=20,40", last];
        await LikeInWindowAsync(folder, "Electron", Path.Combine(Path.GetTempPath(), "atoll-like-program", "Яндекс Музыка.exe"), [], YandexLike.ProgramWindows, page, check);
        await LikeInWindowAsync(folder, "Edge", edge, Chromium("edge", address), () => YandexLike.BrowserWindows("Кукушка"), page, check);
        await LikeInWindowAsync(folder, "Edge, a page alone", edge, Chromium("edge-app", "--app=" + address), () => YandexLike.BrowserWindows("Кукушка"), page, check);
        await LikeInWindowAsync(folder, "Chrome", chrome, Chromium("chrome", address), () => YandexLike.BrowserWindows("Кукушка"), page, check);
        var fox = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "atoll-like-firefox")).FullName;
        File.WriteAllText(Path.Combine(fox, "user.js"), """
            user_pref("browser.preonboarding.enabled", false);
            user_pref("browser.aboutwelcome.enabled", false);
            user_pref("termsofuse.bypassNotification", true);
            user_pref("datareporting.policy.dataSubmissionPolicyBypassNotification", true);
            user_pref("browser.shell.checkDefaultBrowser", false);
            """);
        await LikeInWindowAsync(folder, "Firefox", Path.Combine(programs, "Mozilla Firefox", "firefox.exe"), ["-no-remote", "-profile", fox, address], () => YandexLike.BrowserWindows("Кукушка"), page, check);
    }

    private static async Task LikeInWindowAsync(string folder, string name, string exe, string[] args, Func<List<IntPtr>> find, string page, Action<string, bool> check)
    {
        if (!File.Exists(exe)) { Log.Write($"own: {name} is not here"); return; }
        var start = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (var a in args) start.ArgumentList.Add(a);
        start.Environment["LIKE_PAGE"] = page;
        using var p = Process.Start(start)!;
        List<IntPtr> windows = [];
        for (int i = 0; i < 100 && (windows = find()).Count == 0; i++) await Task.Delay(200);
        await Task.Delay(2500);
        if (windows.Count == 0) { check($"{name}: its window is found", false); return; }
        var h = windows[0];
        // the page says in its title which song it has and whether that is liked: the truth, however little its tree tells
        (string Song, bool Liked) Now()
        {
            var t = Native.WindowText(h);
            int from = t.IndexOf(']') + 1;
            return (t[from..].Split(" — ")[0].Trim(), t.StartsWith("[liked]"));
        }

        // (a page out of sight does what it was asked, but its own clocks go once a second there)
        async Task<(string Song, bool Liked)> Then(bool liked)
        {
            for (int i = 0; i < 30 && Now().Liked != liked; i++) await Task.Delay(100);
            return Now();
        }

        var like = new YandexLike();
        var clock = Stopwatch.StartNew();
        var first = await Task.Run(() => like.Ask(windows, "Кукушка", default));
        long found = clock.ElapsedMilliseconds;
        clock.Restart();
        var again = await Task.Run(() => like.Ask(windows, "Кукушка", default));
        double quick = clock.Elapsed.TotalMilliseconds;
        if (first == YandexLike.Answer.NoButton)
        {
            await Task.Run(() => YandexLike.Census(h, s => Log.Write($"own: {name}: {s}")));
            using var bmp = new System.Drawing.Bitmap(1024, 768);
            using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(0, 0, 0, 0, bmp.Size);
            bmp.Save(Path.Combine(folder, "like-" + name + ".png"));
        }
        var on = await Task.Run(() => like.Set(windows, "Кукушка", true, default));
        await Task.Delay(400);
        var liked = Now();
        var off = await Task.Run(() => like.Set(windows, "Кукушка", false, default));
        await Task.Delay(400);
        check($"{name}: {windows.Count} window, {first} found in {found} ms, asked again in {quick:0.0} ms, liked {on} ({liked}), back {off} ({Now()})",
            windows.Count == 1 && first == YandexLike.Answer.Off && again == first && on == YandexLike.Answer.On && liked.Liked && off == YandexLike.Answer.Off && !Now().Liked);

        // out of sight, as a player is while one works: covered by another window, folded away, put into the tray; and the songs go on
        if (first != YandexLike.Answer.NoButton) foreach (var where in new[] { "covered", "minimised", "hidden" })
        {
            Window? cover = null;
            if (where == "covered") { cover = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Left = 0, Top = 0, Width = 1024, Height = 768, Background = System.Windows.Media.Brushes.SteelBlue, Topmost = false, ShowActivated = false }; cover.Show(); Native.KeepTopmost(new System.Windows.Interop.WindowInteropHelper(cover).Handle); }
            else Native.ShowWindow(h, where == "hidden" ? 0 : 7);
            await Task.Delay(1500);
            for (int i = 0; i < 3; i++)
            {
                await Task.Run(() => YandexLike.TestPress(h, "Следующая песня"));
                await Task.Delay(900);
                var (song, was) = Now();
                var said = await Task.Run(() => like.Ask([h], song, default));
                clock.Restart();
                var set = await Task.Run(() => like.Set([h], song, true, default));
                long took = clock.ElapsedMilliseconds;
                var then = await Then(true);
                var knows = await Task.Run(() => like.Ask([h], song, default));
                var back = await Task.Run(() => like.Set([h], song, false, default));
                var last = await Then(false);
                bool away = where switch { "covered" => !YandexLike.OnScreen(h), "minimised" => Native.IsIconic(h), _ => !Native.IsWindowVisible(h) };
                check($"{name}, {where}: \"{song}\", {(was ? "liked" : "not liked")} (the button: {said}); a like: {set} in {took} ms, now {(then.Liked ? "liked" : "not liked")} (the button: {knows}); taken back: {back}, now {(last.Liked ? "liked" : "not liked")}; the window is as it was: {away}",
                    (said == YandexLike.Answer.Unsure || said == (was ? YandexLike.Answer.On : YandexLike.Answer.Off)) && set == YandexLike.Answer.On && then.Liked && knows == YandexLike.Answer.On && back == YandexLike.Answer.Off && !last.Liked && last.Song == song && away);
                if (i == 0) { await Task.Run(() => like.Set([h], song, true, default)); await Then(true); }   // one of them stays liked: met again below
            }
            cover?.Close();
            if (where != "covered") Native.ShowWindow(h, where == "hidden" ? 8 : 4);
            await Task.Delay(1500);
            var (now, is_) = Now();
            var open = await Task.Run(() => like.Ask([h], now, default));
            check($"{name}, {where} no more: \"{now}\" {(is_ ? "liked" : "not liked")}, the button says {open}", open == (is_ ? YandexLike.Answer.On : YandexLike.Answer.Off));
        }

        try { p.Kill(entireProcessTree: true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        Native.GetWindowThreadProcessId(h, out uint pid);
        try { using var left = Process.GetProcessById((int)pid); left.Kill(entireProcessTree: true); } catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        await Task.Delay(1500);
    }
}
#endif
