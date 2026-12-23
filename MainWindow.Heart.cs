using System.Windows;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: the heart. To the right of the folded capsule while Yandex Music plays (or any music: Settings → Island), the same one
/// as in the Music tab. For Yandex Music it is the service's own like: the island presses the button of its player, in the
/// island's own player, in the service's program or in the browser's tab in front (<see cref="YandexLike"/>), only when the heart
/// is clicked. The song goes into the island's favourites as well; for other music only there.
/// </summary>
public partial class MainWindow
{
    private const string LikePart = "like";
    private readonly PlayerLike _yandex = new();
    private Mini? _heart;                 // the one that comes by itself
    private string _heartSong = "";       // what is known now is known of this song:
    private MusicSources.Source? _songFrom;   // the service it plays in (a browser is asked once for a song)
    private bool? _yandexLiked;           // pressed in the service (null: not known)
    private bool _likeBusy, _likeAsking;
    private long _likeNext;               // when the service is asked next about this song
    private int _likeAnswers;             // …and how often it has answered

    private static readonly string[] YandexHosts = ["music.yandex.ru", "music.yandex.com", "music.yandex.by", "music.yandex.kz", "music.yandex.uz"];

    /// <summary>The song has changed: nothing is known of the new one yet.</summary>
    private void FollowSong()
    {
        var m = _lastMedia;
        string song = m == null ? "" : m.AppId + "\n" + LikeKey(m);
        if (song == _heartSong) return;
        _heartSong = song;
        _yandexLiked = null;
        _likeAnswers = 0;
        _likeNext = Environment.TickCount64 + 700;   // its page needs a moment to go over to it: the button is the last song's till then
        _songFrom = m == null ? null : MusicSources.Find(m.AppId) ?? MusicSources.Named(m.SourceApp);
        if (m == null || _songFrom != null || PlaybackClock.SourceLeadMs(m.AppId) <= 0) return;
        // a browser: the title of its window names the site. Every process is looked through for it: aside
        _ = Task.Run(() => MusicSources.Find("", MusicSources.BrowserTitleWith(m.Title))).ContinueWith(t => Dispatcher.BeginInvoke(() =>
        {
            if (_heartSong == song && !t.IsFaulted) _songFrom = t.Result;
        }));
    }

    private bool FromYandex => _songFrom?.Name == YandexLike.Service;

    private bool LikedNow(MediaSnapshot m) => FromYandex && _yandexLiked is { } there ? there : _settings.LikedTracks.Contains(LikeKey(m));

    /// <summary>The heart comes by itself: not where the user has put one of their own.</summary>
    private bool HeartWanted => MusicOn && _lastMedia is { Title.Length: > 0 } && !_settings.Parts.All.Any(p => p.Id == LikePart)
        && _settings.MusicHeart switch { "any" => true, "yandex" => FromYandex, _ => false };

    /// <summary>Four times a second, with the other small parts.</summary>
    private void SyncHeart()
    {
        FollowSong();
        bool want = HeartWanted;
        if (_heart != null && want != (_heart.View.Visibility == Visibility.Visible))
        {
            _heart.View.Visibility = want ? Visibility.Visible : Visibility.Collapsed;
            if (want && _sidesShown) ComeOut(_heart.View, left: false, TimeSpan.Zero);
        }
        if (FromYandex && (_sidesShown && MiniShown(LikePart) || _mode == Mode.Expanded && TabMusic.IsChecked == true)) _ = AskYandexAsync();
    }

    /// <summary>
    /// Is the song liked in the service already? The island's own player and the service's program are asked now and then while a
    /// heart is seen. A browser is not: being asked makes it describe all of its pages to the asker, and slows it.
    /// </summary>
    private async Task AskYandexAsync()
    {
        var m = _lastMedia;
        bool here = m != null && MediaService.IsOwnWeb(m.AppId), program = m != null && MusicSources.Find(m.AppId) != null;
        if (_likeBusy || _likeAsking || !here && !program || Environment.TickCount64 < _likeNext) return;
        _likeAsking = true;
        string song = _heartSong;
        try
        {
            var said = here ? await LookHereAsync() : await Aside(stop => _yandex.Ask(YandexLike.ProgramWindows(), m!.Title, stop));
            if (song != _heartSong || _likeBusy) return;
            // twice soon after the song has come, then seldom: it changes only when somebody presses the button there.
            // A page without a player, a window out of sight: nothing new there soon
            bool told = said is PlayerLike.Answer.On or PlayerLike.Answer.Off;
            if (told) _likeAnswers++;
            _likeNext = Environment.TickCount64 + (here ? 1500 : 3000) * (!told ? 4 : _likeAnswers < 2 ? 1 : 6);
            bool? now = said switch { PlayerLike.Answer.On => true, PlayerLike.Answer.Off => false, _ => null };
            if (now == _yandexLiked || now == null) return;
            _yandexLiked = now;
            RefreshMusicExtras();
        }
        catch (Exception e) { _likeNext = Environment.TickCount64 + 15000; Log.Write("yandex like: asking: " + e.GetType().Name + ": " + e.Message); }
        finally { _likeAsking = false; }
    }

    private async Task<PlayerLike.Answer> LookHereAsync() =>
        _musicWeb?.CoreWebView2 is { } page && SafeShell.IsOnHost(page.Source, YandexHosts) ? YandexLike.Read(await page.ExecuteScriptAsync(YandexLike.Look)) : PlayerLike.Answer.NoWindow;

    /// <summary>Away from the island's thread, and given up after a while: another program answers in its own time, or never.</summary>
    private static async Task<PlayerLike.Answer> Aside(Func<CancellationToken, PlayerLike.Answer> ask)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(13));
        var asked = Task.Run(() => ask(stop.Token));
        return await Task.WhenAny(asked, Task.Delay(14000)) == asked ? await asked : PlayerLike.Answer.NoButton;
    }

    private async Task<PlayerLike.Answer> LikeInYandexAsync(MediaSnapshot m, bool on)
    {
#if DEBUG
        if (TestYandex is { } made) return await made(on);
#endif
        if (!MediaService.IsOwnWeb(m.AppId))
            return await Aside(stop => _yandex.Set(MusicSources.Find(m.AppId) != null ? YandexLike.ProgramWindows() : YandexLike.BrowserWindows(m.Title), m.Title, on, stop));
        var want = on ? PlayerLike.Answer.On : PlayerLike.Answer.Off;
        var now = await LookHereAsync();
        if (now == want || now is PlayerLike.Answer.NoWindow or PlayerLike.Answer.NoButton) return now;
        await _musicWeb!.CoreWebView2.ExecuteScriptAsync(YandexLike.Press);
        for (int i = 0; i < 15 && now != want; i++) { await Task.Delay(100); now = await LookHereAsync(); }
        return now;
    }

    /// <summary>The heart clicked, here or in the Music tab.</summary>
    private async Task ToggleLikeAsync()
    {
        var m = _lastMedia;
        if (m == null || _likeBusy) return;
        FollowSong();
        bool want = !LikedNow(m), yandex = FromYandex;
        var pink = new SolidColorBrush(Color.FromRgb(0xFF, 0x5C, 0x8A));
        KeepLiked(m, want);
        if (yandex) _yandexLiked = want;   // shown at once; taken back below if the service didn't take it
        if (want) Character.Emote(Views.Emotion.Love);
        RefreshMusicExtras();
        UpdateMinis(now: true);
        if (!yandex)
        {
            if (_mode == Mode.Expanded || !want) ShowToast(want ? "\uEB52" : "\uEB51", want ? L.T("Добавлено в избранное") : L.T("Убрано из избранного"), LikeKey(m), null, want ? pink : null);
            return;
        }
        _likeBusy = true;
        string song = _heartSong;
        PlayerLike.Answer said;
        try { said = await LikeInYandexAsync(m, want); }
        catch (Exception e) { said = PlayerLike.Answer.NoButton; Log.Write("yandex like: " + e.GetType().Name + ": " + e.Message); }
        finally { _likeBusy = false; }
        bool done = said == (want ? PlayerLike.Answer.On : PlayerLike.Answer.Off);
        Log.Write($"yandex like: wanted {(want ? "on" : "off")}, the button says {said}");
        if (song == _heartSong)
        {
            _yandexLiked = done ? want : said is PlayerLike.Answer.On or PlayerLike.Answer.Off ? !want : want ? false : null;
            RefreshMusicExtras();
            UpdateMinis(now: true);
        }
        if (done)
        {
            if (_mode == Mode.Expanded) ShowToast(want ? "\uEB52" : "\uEB51", want ? L.T("Лайк в Яндекс Музыке") : L.T("Лайк в Яндекс Музыке снят"), LikeKey(m), null, want ? pink : null);
            return;
        }
        ShowToast("\uEB51", want ? L.T("Яндекс Музыка не приняла лайк") : L.T("Яндекс Музыка не сняла лайк"), said == PlayerLike.Answer.NoWindow
            ? L.T("Откройте её вкладку в браузере и нажмите снова") : L.T("Не нашёл в её окне кнопку «Нравится»"), ms: 5000);
    }

#if DEBUG
    /// <summary>Tests: what the service's button answers.</summary>
    private Func<bool, Task<PlayerLike.Answer>>? TestYandex;
#endif
}
