using System.IO;
using System.Text;
using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>Games: what the shops leave on the disk, whose program is it, how the time is counted.</summary>
public class GamesTests
{
    private static string Tmp() => Path.Combine(Path.GetTempPath(), "games-" + Guid.NewGuid().ToString("N"));
    private static GameShelf Shelf() => new(Path.Combine(Tmp(), "games.json"));

    // ================================================================ Valve's files

    [Fact]
    public void Valves_text_is_read_whole()
    {
        var v = Vdf.Parse("""
            // a word about it
            "Root"
            {
                "path"      "D:\\Games\\Steam \"two\""
                plain       word
                "empty"     ""
                "Inner" [$WIN32] { "a" "1" "deeper" { "b" "2" } }
                "after"     "3"
            }
            """);
        Assert.Equal("D:\\Games\\Steam \"two\"", v.Under("root", "PATH")!.Value);
        Assert.Equal("word", v.Under("Root", "plain")!.Value);
        Assert.Equal("", v.Under("Root", "empty")!.Value);
        Assert.Equal("2", v.Under("Root", "Inner", "deeper", "b")!.Value);
        Assert.Equal("3", v.Under("Root")!.Text("after"));
        Assert.Null(v.Under("Root", "nothing", "here"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"a")]
    [InlineData("\"a\" { \"b\" ")]
    [InlineData("} } \"a\" \"b\"")]
    [InlineData("\"a\" \"b\\")]
    public void A_broken_file_gives_what_there_is(string text) => Assert.NotNull(Vdf.Parse(text));

    [Fact]
    public void Steams_libraries_new_and_old()
    {
        Assert.Equal([@"C:\Program Files (x86)\Steam", @"D:\SteamLibrary"], SteamFiles.Libraries("""
            "libraryfolders" { "0" { "path" "C:\\Program Files (x86)\\Steam" "apps" { "730" "1" } } "1" { "path" "D:\\SteamLibrary" "apps" { } } }
            """));
        Assert.Equal([@"D:\Old"], SteamFiles.Libraries("""
            "LibraryFolders" { "TimeNextStatsReport" "123" "ContentStatsID" "-5" "1" "D:\\Old" }
            """));
    }

    [Fact]
    public void An_installed_game_of_Steam()
    {
        var g = SteamFiles.Manifest("""
            "AppState" { "appid" "1145360" "name" "Hades" "StateFlags" "4" "installdir" "Hades" "UserConfig" { "language" "russian" } }
            """, @"D:\SteamLibrary");
        Assert.Equal(new SteamFiles.Installed("1145360", "Hades", Path.Combine(@"D:\SteamLibrary", "steamapps", "common", "Hades")), g);
        Assert.Null(SteamFiles.Manifest("""  "AppState" { "appid" "228980" "name" "Steamworks Common Redistributables" "installdir" "Steamworks Shared" }  """, "D:"));
        Assert.Null(SteamFiles.Manifest("""  "AppState" { "appid" "99" "name" "Proton 9.0" "installdir" "Proton 9.0" }  """, "D:"));
        Assert.Null(SteamFiles.Manifest("not such a file", "D:"));
    }

    [Fact]
    public void Steams_hours()
    {
        var all = SteamFiles.Hours("""
            "UserLocalConfigStore" { "Software" { "Valve" { "Steam" { "apps" {
                "1145360" { "LastPlayed" "1766400000" "Playtime2wks" "30" "Playtime" "2041" "cloud" { "last_sync_state" "synchronized" } }
                "570"     { "Playtime" "15" }
                "10"      { "LastPlayed" "1766400000" }
                "431960"  { "Playtime" "90000" }
            } } } } }
            """);
        Assert.Equal(["1145360", "570"], all.Select(p => p.AppId));
        Assert.Equal(2041, all[0].Minutes);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1766400000).LocalDateTime, all[0].Last);
        Assert.Null(all[1].Last);
    }

    /// <summary>appinfo.vdf the way Steam writes it, in each of its three forms.</summary>
    private static byte[] AppInfo(uint magic, params (uint Id, string Name, string Kind)[] apps)
    {
        var words = new List<string>();
        var body = new MemoryStream();
        var w = new BinaryWriter(body);
        void Key(BinaryWriter to, string k)
        {
            if (magic != 0x07564429) { to.Write(Encoding.UTF8.GetBytes(k)); to.Write((byte)0); return; }
            if (!words.Contains(k)) words.Add(k);
            to.Write(words.IndexOf(k));
        }
        void Str(BinaryWriter to, string k, string v) { to.Write((byte)1); Key(to, k); to.Write(Encoding.UTF8.GetBytes(v)); to.Write((byte)0); }
        foreach (var (id, name, kind) in apps)
        {
            var app = new MemoryStream();
            var a = new BinaryWriter(app);
            a.Write(2u); a.Write(1700000000u); a.Write(0ul); a.Write(new byte[20]); a.Write(77u);
            if (magic != 0x07564427) a.Write(new byte[20]);
            a.Write((byte)0); Key(a, "appinfo");
            a.Write((byte)2); Key(a, "appid"); a.Write((int)id);
            a.Write((byte)0); Key(a, "common");
            Str(a, "name", name); Str(a, "type", kind);
            a.Write((byte)7); Key(a, "big"); a.Write(5ul);
            a.Write((byte)0); Key(a, "small"); a.Write((byte)8);
            a.Write((byte)8);
            a.Write((byte)8);
            a.Write((byte)8);
            w.Write(id); w.Write((uint)app.Length); w.Write(app.ToArray());
        }
        w.Write(0u);
        var file = new MemoryStream();
        var f = new BinaryWriter(file);
        f.Write(magic); f.Write(1u);
        if (magic == 0x07564429) f.Write((long)(4 + 4 + 8 + body.Length));
        f.Write(body.ToArray());
        if (magic == 0x07564429) { f.Write((uint)words.Count); foreach (var k in words) { f.Write(Encoding.UTF8.GetBytes(k)); f.Write((byte)0); } }
        return file.ToArray();
    }

    [Theory]
    [InlineData(0x07564427u)]
    [InlineData(0x07564428u)]
    [InlineData(0x07564429u)]
    public void Names_from_Steams_own_list(uint magic)
    {
        var bytes = AppInfo(magic, (7, "Steam Client", "Config"), (570, "Dota 2", "game"), (1145360, "Hades", "Game"), (365670, "Blender", "Application"));
        var found = Vdf.AppNames(new MemoryStream(bytes), new HashSet<string> { "1145360", "365670", "999" });
        Assert.Equal(2, found.Count);
        Assert.Equal(("Hades", "Game"), found["1145360"]);
        Assert.Equal("Application", found["365670"].Kind);
        // cut short anywhere, it still doesn't fall over
        for (int cut = 0; cut < bytes.Length; cut += 7) Assert.NotNull(Vdf.AppNames(new MemoryStream(bytes[..cut]), new HashSet<string> { "1145360" }));
        Assert.Empty(Vdf.AppNames(new MemoryStream([1, 2, 3, 4, 5, 6, 7, 8]), new HashSet<string> { "1" }));
    }

    [Fact]
    public void A_whole_Steam_folder()
    {
        var root = Tmp();
        string Put(string path, string text) { var f = Path.Combine(root, path); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, text); return f; }
        string App(string id, string name) => $$"""  "AppState" { "appid" "{{id}}" "name" "{{name}}" "installdir" "{{name}}" }  """;
        Put("steamapps/appmanifest_9001.acf", App("9001", "Real Game")); Put("steamapps/appmanifest_9002.acf", App("9002", "Paint Program")); Put("steamapps/appmanifest_9003.acf", App("9003", "Unheard Of"));
        Directory.CreateDirectory(Path.Combine(root, "appcache"));
        File.WriteAllBytes(Path.Combine(root, "appcache", "appinfo.vdf"), AppInfo(0x07564429, (9001, "Real Game", "game"), (9002, "Paint Program", "Application"), (9004, "Not Installed", "Game")));
        Put("userdata/77/config/localconfig.vdf", """  "UserLocalConfigStore" { "Software" { "Valve" { "Steam" { "apps" { "9001" { "Playtime" "60" } "9002" { "Playtime" "500" } "9003" { "Playtime" "5" } "9004" { "Playtime" "90" } "9005" { "Playtime" "7" } } } } } }  """);
        Assert.Equal(["Real Game", "Unheard Of"], SteamFiles.Games(root).Select(g => g.Name).Order());
        // with hours: the one that isn't installed too, by the name in Steam's list; one without a name at all is left out
        Assert.Equal(["Not Installed 90", "Real Game 60", "Unheard Of 5"], SteamFiles.PlayedGames(root)!.Select(p => $"{p.Name} {p.Played.Minutes}").Order());
        Put("appcache/librarycache/9001/abc/library_600x900.jpg", "x"); Put("appcache/librarycache/9003_library_600x900.jpg", "x"); Put("userdata/77/config/grid/9004p.png", "x");
        Assert.Equal(["library_600x900.jpg", "9003_library_600x900.jpg", "9004p.png"], new[] { "9001", "9003", "9004" }.Select(id => Path.GetFileName(SteamFiles.Cover(root, id))));
        Assert.Null(SteamFiles.Cover(root, "9005"));
        Assert.Null(SteamFiles.PlayedGames(Tmp()));
    }

    // ================================================================ other shops

    [Fact]
    public void Epics_games_without_add_ons_and_engines()
    {
        string Item(string app, string main, string kinds, string more = "") => $$"""
            { "FormatVersion": 0, "bIsIncompleteInstall": false, "DisplayName": "Alan Wake 2", "InstallLocation": "D:\\Epic\\AlanWake2", "LaunchExecutable": "AlanWake2.exe",
              "AppName": "{{app}}", "MainGameAppName": "{{main}}", "CatalogNamespace": "abc", "CatalogItemId": "def", "AppCategories": [{{kinds}}] {{more}} }
            """;
        var g = GameFinder.EpicGame(Item("Heron", "Heron", "\"public\", \"games\", \"applications\""));
        Assert.Equal(("Alan Wake 2", "epic", "Heron", @"D:\Epic\AlanWake2"), (g!.Name, g.Shop, g.Id, g.Folder));
        Assert.Equal("com.epicgames.launcher://apps/abc%3Adef%3AHeron?action=launch&silent=true", g.Launch);
        Assert.Null(GameFinder.EpicGame(Item("HeronDlc", "Heron", "\"public\", \"addons\"")));
        Assert.Null(GameFinder.EpicGame(Item("UE_5.4", "UE_5.4", "\"public\", \"engines\"")));
        Assert.Null(GameFinder.EpicGame("{ broken"));
        Assert.Null(GameFinder.EpicGame("{}"));
    }

    [Fact]
    public void Riot_starts_a_game_by_its_own_client()
    {
        var g = GameFinder.InstalledProgram("Riot Game league_of_legends.live", "League of Legends", "Riot Games, Inc", "C:/Riot Games/League of Legends",
            "\"C:\\Riot Games\\Riot Client\\RiotClientServices.exe\" --uninstall-product=league_of_legends --uninstall-patchline=live");
        Assert.Equal(("riot", "league_of_legends"), (g!.Shop, g.Id));
        Assert.Equal("\"C:\\Riot Games\\Riot Client\\RiotClientServices.exe\" --launch-product=league_of_legends --launch-patchline=live", g.Launch);
        Assert.Null(GameFinder.InstalledProgram("x", "Riot Client", "Riot Games, Inc", @"C:\Riot Games\Riot Client", ""));
        Assert.Null(GameFinder.InstalledProgram("x", "Battle.net", "Blizzard Entertainment", @"C:\Program Files (x86)\Battle.net", ""));
        Assert.Null(GameFinder.InstalledProgram("x", "Google Chrome", "Google LLC", @"C:\Program Files\Google\Chrome", ""));
        Assert.Equal("battlenet", GameFinder.InstalledProgram("x", "Diablo IV", "Blizzard Entertainment", @"D:\Diablo IV", "")!.Shop);
        Assert.Equal("rockstar", GameFinder.InstalledProgram("x", "Red Dead Redemption 2", "Rockstar Games", @"D:\RDR2", "")!.Shop);
    }

    [Fact]
    public void The_Xbox_apps_games_and_their_address()
    {
        Assert.Equal("8wekyb3d8bbwe", GameFinder.PublisherId("CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US"));
        var g = GameFinder.XboxGame("""
            <?xml version="1.0" encoding="utf-8"?>
            <Game configVersion="1">
              <Identity Name="Studio.SomeGame" Publisher="CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US" Version="1.0.0.0"/>
              <ExecutableList><Executable Name="SomeGame.exe" Id="Game"/></ExecutableList>
              <ShellVisuals DefaultDisplayName="Some Game" PublisherDisplayName="Studio"/>
            </Game>
            """, @"D:\XboxGames\Some Game");
        Assert.Equal(("Some Game", "xbox", @"shell:AppsFolder\Studio.SomeGame_8wekyb3d8bbwe!Game"), (g!.Name, g.Shop, g.Launch));
        Assert.Equal("Other", GameFinder.XboxGame("""<Game><Identity Name="A.B"/><ShellVisuals DefaultDisplayName="ms-resource:Name"/></Game>""", @"D:\XboxGames\Other")!.Name);
        Assert.Null(GameFinder.XboxGame("<Game", "x"));
    }

    [Theory]
    [InlineData(@"D:\Games\Hollow Knight\hollow_knight.exe", "Hollow Knight", "", "Hollow Knight")]
    [InlineData(@"D:\Games\Hollow Knight\hollow_knight.exe", "UnityPlayer", "", "Hollow Knight")]
    [InlineData(@"D:\Games\Lies of P\LiesofP\Binaries\Win64\LOP-Win64-Shipping.exe", "BootstrapPackagedGame", "BootstrapPackagedGame", "LiesofP")]
    [InlineData(@"C:\game.exe", "", "", "game")]
    public void A_name_for_what_no_shop_has_named(string exe, string product, string what, string name) => Assert.Equal(name, GameFinder.NameOf(exe, product, what));

    [Fact]
    public void Whose_program_is_it()
    {
        GameFinder.Found[] here = [new("Hades", "steam", "1", @"D:\S\common\Hades"), new("Hades II", "steam", "2", @"D:\S\common\Hades II"), new("Pack", "", "", @"D:\S\common")];
        Assert.Equal("Hades", GameFinder.Of(@"D:\S\common\Hades\x64\Hades.exe", here)!.Name);
        Assert.Equal("Hades II", GameFinder.Of(@"d:\s\COMMON\Hades II\Ship\Hades2.exe", here)!.Name);
        Assert.Null(GameFinder.Of(@"D:\S\common\Hades\UnityCrashHandler64.exe", here));
        Assert.Null(GameFinder.Of(@"D:\S\common\Hades\_CommonRedist\vc_redist.x64.exe", here));
        Assert.Null(GameFinder.Of(@"C:\Windows\notepad.exe", here));
        Assert.Equal("Minecraft", GameFinder.Of(@"C:\Users\me\AppData\Roaming\.minecraft\runtime\java-runtime-gamma\windows-x64\java-runtime-gamma\bin\javaw.exe", [])!.Name);
        Assert.Null(GameFinder.Of(@"C:\Program Files\Java\jre\bin\javaw.exe", []));
        Assert.Equal(@"C:\Riot Games\League of Legends", GameFinder.Clean("\"C:/Riot Games//League of Legends/\""));
    }

    // ================================================================ the shelf

    [Fact]
    public void A_program_from_a_games_folder_is_that_game()
    {
        var s = Shelf();
        var hades = s.Take(new("Hades", "steam", "1", @"D:\S\Hades"));
        var own = s.Take(new("My game", "", "", "", @"E:\my\game.exe", @"E:\my\game.exe"));
        Assert.Same(hades, s.ByProgram(@"d:\s\hades\x64\Hades.exe"));
        Assert.Null(s.ByProgram(@"D:\S\Hades\CrashReporter.exe"));
        Assert.Null(s.ByProgram(@"D:\S\Hades 2\game.exe"));
        Assert.Same(own, s.ByProgram(@"E:\MY\game.exe"));
        Assert.Null(s.ByProgram(""));
    }

    [Fact]
    public void A_planned_game_is_the_one_that_gets_installed_later()
    {
        var s = Shelf();
        s.Games.Add(new Game { Name = "Hades II", State = "planned", Loved = true });
        var g = s.Take(new("Hades™ II", "steam", "2", @"D:\S\Hades II"), "playing");
        Assert.Single(s.Games);
        Assert.Equal(("Hades II", "planned", true, "steam", @"D:\S\Hades II"), (g.Name, g.State, g.Loved, g.Shop, g.Folder));
        // the same game bought in another shop is another copy with its own folder, not the first one moved there
        s.Take(new("Hades II", "epic", "x", @"D:\E\Hades II"));
        Assert.Equal(2, s.Games.Count);
    }

    [Fact]
    public void Steams_hours_and_the_islands_own_are_never_counted_twice()
    {
        var s = Shelf();
        var day = new DateTime(2026, 12, 20, 20, 0, 0);
        (SteamFiles.Played, string)[] Told(int minutes) => [(new SteamFiles.Played("1", minutes, day), "Hades")];
        Assert.Equal(1, s.TakeSteam(Told(600), []));
        var g = s.Games.Single();
        Assert.Equal(600 * 60, g.Total());
        s.Play(g, day, 3600);                       // an hour more, counted here
        Assert.Equal(660 * 60, g.Total());
        Assert.Equal(0, s.TakeSteam(Told(660), []));   // Steam knows of the same hour
        Assert.Equal(660 * 60, g.Total());
        s.TakeSteam(Told(900), []);                 // four hours on another computer
        Assert.Equal(900 * 60, g.Total());
        s.TakeSteam(Told(100), []);                 // another account signed in: what was, stays
        Assert.Equal(900 * 60, g.Total());
        Assert.Equal(day, g.Last);
        Assert.Equal("steam://rungameid/1", g.Launch);
    }

    [Fact]
    public void Time_by_days_and_a_session_that_was_none()
    {
        var s = Shelf();
        var g = s.Take(new("Hades", "steam", "1", @"D:\S\Hades"));
        var night = new DateTime(2026, 12, 20, 23, 0, 0);
        for (int i = 0; i < 7200; i++) s.Play(g, night.AddSeconds(i), 1);
        Assert.Equal((3600, 3600), (s.On(night), s.On(night.AddDays(1))));
        Assert.Equal(7200, s.In(night.AddDays(1), 7));
        Assert.Equal(3600, s.In(night.AddDays(1), 1, g));
        for (int i = 0; i < 10; i++) s.Play(g, night.AddDays(2), 0.25);   // less than a second at a time
        Assert.Equal(2, s.On(night.AddDays(2)));
        s.AddSession(g, night, 7200);
        s.Drop(g, g.Sessions[0]);
        Assert.Empty(g.Sessions);
        Assert.Equal(2, g.Counted());
    }

    [Fact]
    public void The_shelf_is_kept_and_read_back()
    {
        var file = Path.Combine(Tmp(), "games.json");
        var s = new GameShelf(file);
        var g = s.Take(new("Hades", "steam", "1", @"D:\S\Hades"));
        s.SetState(g, "finished", new DateTime(2026, 12, 1));
        s.Play(g, new DateTime(2026, 12, 1), 90);
        g.Score = 9;
        s.Save(wait: true);
        var back = new GameShelf(file).Games.Single();
        Assert.Equal(("Hades", "finished", 90, 9, new DateTime(2026, 12, 1)), (back.Name, back.State, back.Counted(), back.Score, back.Finished));
        Assert.False(File.Exists(file + ".tmp"));
    }

    [Fact]
    public void What_is_shown_and_in_what_order()
    {
        var s = Shelf();
        s.Games.AddRange([
            new Game { Name = "Б", State = "playing", Last = new DateTime(2026, 12, 1) }, new Game { Name = "А", State = "playing", Last = new DateTime(2026, 12, 20), Loved = true },
            new Game { Name = "Никогда" }, new Game { Name = "Скрытая", Ignored = true, State = "playing" }, new Game { Name = "Hollow Knight: Silksong", State = "planned", Added = new DateTime(2026, 11, 1) }]);
        Assert.Equal(["А", "Б", "Hollow Knight: Silksong", "Никогда"], s.Show("", "").Select(g => g.Name));
        Assert.Equal(["А", "Б"], s.Show("playing", "").Select(g => g.Name));
        Assert.Equal(["А"], s.Show("loved", "").Select(g => g.Name));
        Assert.Equal(["Hollow Knight: Silksong"], s.Show("", "silk KNIGHT").Select(g => g.Name));
    }

    // ================================================================ the clock

    private sealed class Play
    {
        public readonly GameClock Clock = new();
        public readonly Game Game = new() { Name = "Hades" };
        public double Counted;
        public readonly List<GameClock.Session> Ended = [];
        private DateTime _now = new(2026, 12, 20, 20, 0, 0);
        public bool Alive = true;
        public Play() { Clock.Played += (_, s) => Counted += s; Clock.Ended += Ended.Add; }
        public void For(int seconds, bool front, bool whileOpen = false, Game? game = null)
        {
            for (int i = 0; i < seconds; i++) Clock.Tick(_now = _now.AddSeconds(1), 1, front ? (game ?? Game, 42) : null, _ => Alive, whileOpen);
        }
    }

    [Fact]
    public void In_front_it_counts_a_short_trip_too_a_long_one_does_not()
    {
        var p = new Play();
        p.For(600, true);
        p.For(120, false);             // a look at the chat
        Assert.Equal(600, p.Counted);
        p.For(1, true);
        Assert.Equal(721, p.Counted);
        p.For(1000, false);            // off for a quarter of an hour, the game left open
        p.For(1, true);
        Assert.Equal(722, p.Counted);
        p.Alive = false;
        p.For(1, false);
        Assert.Equal(722, p.Ended.Single().Seconds);
        Assert.Null(p.Clock.Now);
    }

    [Fact]
    public void Or_all_the_time_it_is_open()
    {
        var p = new Play();
        p.For(100, true, whileOpen: true);
        p.For(1000, false, whileOpen: true);
        p.For(1, true, whileOpen: true);
        Assert.Equal(1101, p.Counted);
    }

    [Fact]
    public void Another_game_ends_the_first()
    {
        var p = new Play();
        p.For(100, true);
        p.For(50, true, game: new Game { Name = "Other" });
        Assert.Equal(100, p.Ended.Single().Seconds);
        Assert.Equal("Other", p.Clock.Now!.Game.Name);
        Assert.Equal(50, p.Clock.Now.Seconds);
    }

    [Fact]
    public void A_rest_is_offered_every_so_many_hours()
    {
        var p = new Play();
        int told = 0;
        for (int minute = 0; minute < 300; minute++) { p.For(60, true); if (p.Clock.TimeForRest(2)) told++; }
        Assert.Equal(2, told);
        Assert.False(new Play().Clock.TimeForRest(2));
        for (int minute = 0; minute < 300; minute++) { p.For(60, true); Assert.False(p.Clock.TimeForRest(0)); }
    }
}
