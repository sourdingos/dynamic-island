using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: time in games. Once a second the program in front is looked at (its file only, no titles and no keys); if it is a game, from
/// whatever shop, the second is written down to it (<see cref="GameClock"/>, <see cref="GameShelf"/>). Nothing leaves this computer.
/// </summary>
public partial class MainWindow
{
    private GameShelf? _games;
    private GameShelf Games => _games ??= new GameShelf(GameShelf.DefaultFile);
    private GameClock? _gameClock;
    private DateTime _gamesAt = DateTime.Now;

    /// <summary>The games installed here, looked up when somebody asks and again after a while.</summary>
    private IReadOnlyList<GameFinder.Found>? _installedGames;
    private DateTime _installedGamesAt;
    /// <summary>Programs that were asked about already: they are no games.</summary>
    private readonly HashSet<string> _notGames = new(StringComparer.OrdinalIgnoreCase);
    private (string Exe, Game? Game) _lastFront = ("", null);

    /// <summary>A session shorter than this is not worth a notice, so many seconds of a planned game make it one being played.</summary>
    private const int WorthTelling = 300, WorthPlaying = 600;

    private bool CountsGames => _settings.TrackGames && !Settings.ReadOnly && !IsToolRun && !_liveDemo;

    private GameClock Clock
    {
        get
        {
            if (_gameClock != null) return _gameClock;
            _gameClock = new GameClock();
            _gameClock.Played += (g, seconds) => Games.Play(g, DateTime.Now, seconds);
            _gameClock.Ended += OnGameEnded;
            return _gameClock;
        }
    }

    /// <summary>Every second (from SlowTick).</summary>
    private void WatchGames()
    {
#if DEBUG
        if (_gamesByTest) return;
#endif
        var now = DateTime.Now;
        double passed = (now - _gamesAt).TotalSeconds;
        _gamesAt = now;
        if (!CountsGames) { _gameClock?.End(); return; }
        if (passed is <= 0 or >= 5) passed = 0;   // the PC slept or the clock was moved: that time is nobody's

        (Game, uint)? front = null;
        if (ForegroundApp.Current() is { } app && Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint pid) != 0 && GameOf(app.Path) is { Ignored: false } game)
        {
            _gameExe = app.Path;
            front = (game, pid);
        }
        GameSecond(now, passed, front);
        if (_slowCount % 60 == 20) Games.Save();
        // seen on the other monitor while one plays: it goes on under the eyes
        if (Clock.Now != null && _slowCount % 20 == 0 && GamesOpen) RefreshFunHead();
    }

    private string _gameExe = "";
#if DEBUG
    /// <summary>A test plays by a clock of its own: this one would end its game with its next second.</summary>
    private bool _gamesByTest;
#endif

    private void GameSecond(DateTime now, double passed, (Game, uint)? front)
    {
        var was = Clock.Now?.Game;
        Clock.Tick(now, passed, front, pid => Native.ProcessPath(pid).Equals(_gameExe, StringComparison.OrdinalIgnoreCase), _settings.GamesWhileOpen);
        if (Clock.Now is { } s)
        {
            if (s.Game != was) { Log.Write("game: begun"); SweepAsGameBegins(); }   // which one is nobody's business but the player's
            if (s.Seconds >= WorthPlaying && s.Game.State is "" or "planned" && s.Game.Counted() >= WorthPlaying) { Games.SetState(s.Game, "playing", now); RefreshGames(); }
            if (Clock.TimeForRest(_settings.GameRest)) TellOfRest(s);
        }
    }

    /// <summary>Whose program is it? Known at once if it is on the shelf; else the shops are asked, off this thread.</summary>
    private Game? GameOf(string exe)
    {
        if (exe.Length == 0 || _notGames.Contains(exe)) return null;
        if (_lastFront.Exe == exe) return _lastFront.Game;
        var game = Games.ByProgram(exe);
        _lastFront = (exe, game);
        if (game != null) return game;
        _notGames.Add(exe);   // till it turns out otherwise
        if (GameFinder.WorthAsking(exe)) _ = AskWhose(exe);
        return null;
    }

    private async Task AskWhose(string exe)
    {
        try
        {
            var installed = await InstalledGames(TimeSpan.FromMinutes(10));
            if (await Task.Run(() => GameFinder.Of(exe, installed)) is not { } found) return;
            Games.Take(found);
            _notGames.Remove(exe);
            _lastFront = ("", null);
            Games.Save();
            RefreshGames();
        }
        catch (Exception ex) { Log.Write("games: whose: " + ex.GetType().Name + ": " + ex.Message); }
    }

    private async Task<IReadOnlyList<GameFinder.Found>> InstalledGames(TimeSpan notOlder)
    {
        if (_installedGames is { } had && DateTime.Now - _installedGamesAt < notOlder) return had;
        var clock = Stopwatch.StartNew();
        var all = await Task.Run(GameFinder.Installed);
        Log.Write($"games: {all.Count} installed, looked up in {clock.ElapsedMilliseconds} ms");
        (_installedGames, _installedGamesAt) = (all, DateTime.Now);
        return all;
    }

    private void OnGameEnded(GameClock.Session s)
    {
        int seconds = (int)Math.Round(s.Seconds);
        Log.Write($"game: over, {seconds / 60} min");
        SweepAsGameEnds();
        if (seconds >= GameClock.LeastSession) Games.AddSession(s.Game, s.Start, seconds);
        Games.Save();
        RefreshGames();
        if (_settings.GameSummary && seconds >= WorthTelling && !_shutDown)
        {
            var g = s.Game;
            ShowToast("\uE7FC", L.F("{0}: {1}", g.Name, DayUsage.Spell(seconds)), L.F("Всего {0}. Записать, где остановились?", PlayTime(g.Total())), () => OpenFun("games", g.Id), TintText("#5E5CE6"), ms: 6500);
        }
    }

    private void TellOfRest(GameClock.Session s) =>
        RingWithCard("reminder", AboutRest, "\uE7FC", TintText("#5E5CE6"), L.F("Вы играете уже {0}", DayUsage.Spell((int)s.Seconds)), L.T("Самое время встать, размяться и дать отдохнуть глазам"),
            null, sounds: true, (L.T("Хорошо"), () => { }), (L.T("Больше не напоминать"), () => { _settings.GameRest = 0; _settings.Save(); }));

    private const string AboutRest = "rest";

    /// <summary>What is shown of the games is drawn again, unless something is being typed there.</summary>
    private void RefreshGames()
    {
        if (!FunPage.IsVisible || !GamesOpen || _funView.Length > 0 || _mode != Mode.Expanded) return;
        RenderFun();
    }

    // ================================================================ Steam's hours

    private bool _askingSteam;
    private DateTime _steamAt;

    /// <summary>Games with hours from Steam's files here, new ones and those known. How many are new; below 0: no Steam, or nobody has played.</summary>
    private async Task<int> TakeFromSteam()
    {
        if (_askingSteam) return 0;
        _askingSteam = true;
        try
        {
            var installed = await InstalledGames(TimeSpan.FromMinutes(10));
            var covers = new Dictionary<string, string>();
            var played = await Task.Run(() =>
            {
                if (SteamFiles.Root() is not { } root || SteamFiles.PlayedGames(root) is not { } all) return null;
                foreach (var (p, _) in all) covers[p.AppId] = SteamFiles.Cover(root, p.AppId) ?? "";
                return all;
            });
            if (played == null) return -1;
            int fresh = Games.TakeSteam(played, installed);
            foreach (var g in Games.Games)
                if (g.Shop == "steam" && covers.TryGetValue(g.ShopId, out var cover) && cover.Length > 0 && (g.Cover.Length == 0 || !File.Exists(g.Cover))) g.Cover = cover;
            _steamAt = DateTime.Now;
            Games.Changed();
            Games.Save();
            return fresh;
        }
        catch (Exception ex) { Log.Write("games: steam: " + ex.GetType().Name + ": " + ex.Message); return -1; }
        finally { _askingSteam = false; }
    }

    /// <summary>As the shelf is opened: Steam may have counted more meanwhile.</summary>
    private async void FreshenSteam()
    {
        if (!_settings.GamesFromSteam || IsToolRun || DateTime.Now - _steamAt < TimeSpan.FromMinutes(10)) return;
        _steamAt = DateTime.Now;
        await TakeFromSteam();
        RefreshGames();
    }

    // ================================================================ starting one

    private static bool CanStart(Game g) => g.Launch.Length > 0 || g.Exe.Length > 0;

    /// <summary>Test runs start nothing: they are told what would be.</summary>
    private Action<Game>? _startAsked;

    private void StartGame(Game g)
    {
        if (App.TestRun) { _startAsked?.Invoke(g); return; }
        try
        {
            var start = HowToStart(g.Launch.Length > 0 ? g.Launch : g.Exe);
            Process.Start(start);
            if (_mode == Mode.Expanded && !_userPinned) SetMode(Mode.Compact);
        }
        catch (Exception ex)
        {
            Log.Write("game: start: " + ex.GetType().Name + ": " + ex.Message);
            ShowToast("\uE783", L.T("Игра не запустилась"), ex.Message, ms: 4000);
        }
    }

    /// <summary>A shop's link, an address of the Xbox app, or a program with its words ("C:\…\client.exe" --launch…).</summary>
    internal static ProcessStartInfo HowToStart(string launch)
    {
        if (launch.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) return new("explorer.exe", launch) { UseShellExecute = true };
        if (launch.Contains("://")) return new(launch) { UseShellExecute = true };
        string exe = launch, words = "";
        if (launch.StartsWith('"') && launch.IndexOf('"', 1) is > 1 and var end) { exe = launch[1..end]; words = launch[(end + 1)..].Trim(); }
        return new(exe, words) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) ?? "" };
    }

    private void OpenGameFolder(Game g)
    {
        var folder = g.Folder.Length > 0 ? g.Folder : Path.GetDirectoryName(g.Exe) ?? "";
        if (!Directory.Exists(folder)) { ShowToast("\uE783", L.T("Папки уже нет"), folder, ms: 3000); return; }
        try { Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Write("game: folder: " + ex.GetType().Name); }
    }
}
