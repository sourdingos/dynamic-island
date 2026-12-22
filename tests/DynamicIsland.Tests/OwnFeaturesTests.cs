using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>What this build adds to Atoll: the day in numbers, reminders on notes, the sender's photo.</summary>
public class OwnFeaturesTests
{
    private static string TempFile(string name) =>
        Path.Combine(Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "atoll-own-" + Guid.NewGuid().ToString("N"))).FullName, name);

    private static readonly DateTime Noon = new(2026, 12, 22, 12, 0, 0);

    // ------------------------------------------------------------------ the day in numbers

    [Fact]
    public void An_hour_of_uneven_seconds_is_an_hour()
    {
        var u = new DayUsage(TempFile("usage.json"));
        for (int i = 0; i < 3000; i++) u.Add(Noon, "chrome", 1.2, "Google Chrome", @"C:\chrome.exe");   // the island's second is never exactly one
        Assert.InRange(u.Of(Noon).Apps["chrome"], 3599, 3600);
        Assert.InRange(u.Of(Noon).Hours[12], 3599, 3600);
    }

    [Fact]
    public void The_longest_program_comes_first_and_the_tail_is_one_sum()
    {
        var u = new DayUsage(TempFile("usage.json"));
        u.Add(Noon, "chrome", 300, "Google Chrome", "");
        u.Add(Noon, "telegram", 900, "Telegram", "");
        u.Add(Noon, "code", 600, "", "");
        u.Add(Noon, "calc", 60, "Калькулятор", "");
        var (top, others) = u.Ranking(Noon, 2);
        Assert.Equal(["Telegram", "code"], top.Select(t => t.Name).ToArray());   // no name of its own: the file's
        Assert.Equal(360, others);
        Assert.Equal(1860, u.Of(Noon).Total());
    }

    [Fact]
    public void A_day_ends_at_midnight()
    {
        var u = new DayUsage(TempFile("usage.json"));
        u.Add(new DateTime(2026, 12, 22, 23, 59, 59), "chrome", 10, "", "");
        u.Add(new DateTime(2026, 12, 23, 0, 0, 1), "chrome", 20, "", "");
        Assert.Equal(10, u.Of(new DateTime(2026, 12, 22)).Total());
        Assert.Equal(20, u.Of(new DateTime(2026, 12, 23)).Total());
        Assert.Equal(20, u.Of(new DateTime(2026, 12, 23)).Hours[0]);
    }

    [Fact]
    public void The_day_is_there_after_a_restart()
    {
        var file = TempFile("usage.json");
        var u = new DayUsage(file);
        u.Add(Noon, "chrome", 300, "Google Chrome", @"C:\chrome.exe");
        u.AddTrack(Noon); u.AddShot(Noon); u.AddShot(Noon); u.AddTimer(Noon); u.AddQuiet(Noon, 90);
        u.Save(wait: true);

        var again = new DayUsage(file);
        var d = again.Of(Noon);
        Assert.Equal((300, 1, 2, 1, 90), (d.Total(), d.Tracks, d.Shots, d.Timers, d.QuietSeconds));
        Assert.Equal(@"C:\chrome.exe", again.ProgramOf("chrome")!.Path);
        Assert.Equal(Noon.Date, again.Oldest);
    }

    [Fact]
    public void A_month_is_kept_and_the_programs_of_older_days_go_with_them()
    {
        var u = new DayUsage(TempFile("usage.json"));
        u.Add(Noon.AddDays(-DayUsage.KeepDays), "old", 60, "Old", "");
        u.Add(Noon.AddDays(1 - DayUsage.KeepDays), "edge", 60, "Edge", "");
        u.Add(Noon, "chrome", 60, "Chrome", "");
        Assert.False(u.Has(Noon.AddDays(-DayUsage.KeepDays)));
        Assert.True(u.Has(Noon.AddDays(1 - DayUsage.KeepDays)));
        Assert.Null(u.ProgramOf("old"));
        Assert.NotNull(u.ProgramOf("edge"));
    }

    [Fact]
    public void An_unreadable_file_is_kept_aside_not_written_over()
    {
        var file = TempFile("usage.json");
        File.WriteAllText(file, "{ broken");
        var u = new DayUsage(file);
        u.Add(Noon, "chrome", 60, "", "");
        u.Save(wait: true);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(file)!, "usage.json.broken-*"));
        Assert.Equal(60, new DayUsage(file).Of(Noon).Total());
    }

    [Theory]
    [InlineData(0, "меньше минуты")]
    [InlineData(59, "меньше минуты")]
    [InlineData(60, "1 мин")]
    [InlineData(3599, "59 мин")]
    [InlineData(3600, "1 ч 00 мин")]
    [InlineData(20520, "5 ч 42 мин")]
    public void Time_is_said_in_words(int seconds, string words) => Assert.Equal(words, DayUsage.Spell(seconds));

    [Theory]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome.exe", "chrome")]
    [InlineData(@"C:\Users\a\AppData\Roaming\Telegram Desktop\Telegram.exe", "telegram")]
    [InlineData("", "")]
    public void A_program_is_known_by_its_file(string path, string key) => Assert.Equal(key, ForegroundApp.KeyOf(path));

    [Theory]
    [InlineData("Google Chrome", @"C:\chrome.exe", "Google Chrome")]
    [InlineData("  ", @"C:\Games\witcher3.exe", "Witcher3")]
    [InlineData("steam.exe", @"C:\Steam\steam.exe", "Steam")]
    [InlineData("A description that goes on and on far longer than any name would", @"C:\tool.exe", "Tool")]
    public void A_program_is_called_what_a_person_would_call_it(string description, string path, string name) =>
        Assert.Equal(name, ForegroundApp.Tidy(description, path));

    // ------------------------------------------------------------------ reminders on notes

    [Fact]
    public void A_notice_shows_the_first_line_of_the_note()
    {
        Assert.Equal("Купить молоко", MainWindow.NoteTitle("\r\n  Купить молоко\r\nи хлеб"));
        var title = MainWindow.NoteTitle(new string('я', 200));
        Assert.Equal(80, title.Length);
        Assert.EndsWith("…", title);
    }

    [Fact]
    public void A_reminder_keeps_its_note_and_older_ones_have_none()
    {
        var note = new Note { Text = "Позвонить" };
        var saved = JsonSerializer.Serialize(new Reminder { Title = "Позвонить", When = Noon, Note = note.Id });
        Assert.Equal(note.Id, JsonSerializer.Deserialize<Reminder>(saved)!.Note);
        Assert.Equal("", JsonSerializer.Deserialize<Reminder>("""{"Title":"Старое","When":"2026-12-22T12:00:00","Notified":false}""")!.Note);
        Assert.Equal(note.Id, JsonSerializer.Deserialize<Note>(JsonSerializer.Serialize(note))!.Id);
    }

    // ------------------------------------------------------------------ the sender's photo

    private const string Toast = """
        <toast launch="x"><visual><binding template="ToastGeneric">
          <image placement="appLogoOverride" hint-crop="circle" src="{0}"/>
          <text>Анна</text><text>Привет!
          Ты где?</text><image src="C:\photo.jpg"/>
        </binding></visual></toast>
        """;

    [Fact]
    public void The_photo_is_the_one_of_the_notification_with_these_words()
    {
        var xml = Toast.Replace("{0}", @"C:\Temp\a.png");
        Assert.Equal(@"C:\Temp\a.png", ToastPictures.PictureIn(xml, ["Анна", "Привет! Ты где?"]));
        Assert.Null(ToastPictures.PictureIn(xml, ["Борис", "Привет! Ты где?"]));
        Assert.Null(ToastPictures.PictureIn("""<toast><visual><binding><text>Анна</text><image src="C:\p.jpg"/></binding></visual></toast>""", ["Анна"]));   // a photo in the message is not the sender
        Assert.Null(ToastPictures.PictureIn("not xml", ["Анна"]));
        Assert.Null(ToastPictures.PictureIn("""<!DOCTYPE a [<!ENTITY x SYSTEM "file:///c:/secret">]><toast><text>&x;</text></toast>""", ["Анна"]));
    }

    [Theory]
    [InlineData("file:///C:/Users/a/Telegram%20Desktop/tdata/temp/1.png", @"C:\Users\a\Telegram Desktop\tdata\temp\1.png")]
    [InlineData(@"C:\Users\a\1.png", @"C:\Users\a\1.png")]
    [InlineData("https://example.org/a.png", null)]
    [InlineData("ms-appdata:///local/a.png", null)]
    [InlineData(@"\\server\share\a.png", null)]
    [InlineData("file://server/share/a.png", null)]
    [InlineData("", null)]
    public void Only_a_file_on_this_pc_is_read(string source, string? file) => Assert.Equal(file, ToastPictures.LocalFile(source));

    [DllImport("winsqlite3.dll")] private static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
    [DllImport("winsqlite3.dll")] private static extern int sqlite3_exec(IntPtr db, byte[] sql, IntPtr callback, IntPtr arg, IntPtr error);
    [DllImport("winsqlite3.dll")] private static extern int sqlite3_close(IntPtr db);

    [Fact]
    public void The_photo_is_found_in_a_database_like_windows_keeps_while_it_is_open()
    {
        var picture = TempFile("anna.png");
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(4, 4, 96, 96, PixelFormats.Bgra32, null, new byte[64], 16)));
        using (var f = File.Create(picture)) enc.Save(f);

        var file = TempFile("wpndatabase.db");
        static byte[] Z(string s) => Encoding.UTF8.GetBytes(s + "\0");
        string Row(int id, int handler, string sender, string src, int at) =>
            $"INSERT INTO Notification(Id, HandlerId, Type, Payload, ArrivalTime) VALUES({id}, {handler}, 'toast', CAST('" +
            $"<toast><visual><binding template=\"ToastGeneric\"><image placement=\"appLogoOverride\" src=\"{src}\"/><text>{sender}</text><text>Привет</text></binding></visual></toast>" + $"' AS BLOB), {at});";
        Assert.Equal(0, sqlite3_open_v2(Z(file), out var db, 0x6, IntPtr.Zero));   // read, write, create
        try
        {
            Assert.Equal(0, sqlite3_exec(db, Z(
                "PRAGMA journal_mode=WAL;" +
                "CREATE TABLE NotificationHandler(RecordId INTEGER PRIMARY KEY, PrimaryId TEXT);" +
                "CREATE TABLE Notification(\"Order\" INTEGER PRIMARY KEY, Id INTEGER, HandlerId INTEGER, Type TEXT, Payload BLOB, ArrivalTime INT64);" +
                "INSERT INTO NotificationHandler VALUES(1, 'Telegram.TelegramDesktop'), (2, 'com.squirrel.Discord.Discord');" +
                Row(1, 1, "Анна", picture, 100) + Row(2, 1, "Борис", @"C:\gone\boris.png", 200) + Row(3, 2, "Вера", picture, 300)), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero));

            // Windows holds the database open all the time: so does this test
            Assert.NotNull(ToastPictures.Find(file, "Telegram.TelegramDesktop", ["Анна", "Привет"]));
            Assert.Null(ToastPictures.Find(file, "Telegram.TelegramDesktop", ["Борис", "Привет"]));   // the picture's file is gone
            Assert.Null(ToastPictures.Find(file, "Telegram.TelegramDesktop", ["Вера", "Привет"]));    // another program's
            Assert.Null(ToastPictures.Find(file, "", ["Анна", "Привет"]));
        }
        finally { sqlite3_close(db); }
        Assert.Null(ToastPictures.Find(TempFile("none.db"), "Telegram.TelegramDesktop", ["Анна"]));
    }

    // ------------------------------------------------------------------ Yandex Music in the Music tab

    [Fact]
    public void Yandex_Music_is_the_first_source_and_searches_by_words()
    {
        Assert.Equal(["yandex", "ytmusic", "youtube", "radio", "files"], MusicPlayers.All.Select(p => p.Id));
        var yandex = MusicPlayers.All[0];
        Assert.Equal(yandex, MusicPlayers.ById("spotify"));   // chosen before it was taken out: the first one
        Assert.Equal("https://music.yandex.ru/search?text=%D0%9A%D0%B8%D0%BD%D0%BE%20%D0%9A%D1%83%D0%BA%D1%83%D1%88%D0%BA%D0%B0", MusicPlayers.AddressFor(yandex, "Кино Кукушка"));
        // called the same as the service a liked track is kept with: the track finds its way back to the island
        Assert.Equal(yandex, MusicPlayers.SiteNamed(MusicSources.Named("Яндекс Музыка")!.Name));
        Assert.Null(MusicPlayers.SiteNamed("VK Музыка"));
        Assert.Null(MusicPlayers.SiteNamed("Радио"));
        Assert.Null(MusicPlayers.SiteNamed(null));
        Assert.Equal("https://music.yandex.ru/album/1/track/2", TrackLinks.TrackPage("https://music.yandex.ru/album/1/track/2?utm_source=x"));
        Assert.Null(TrackLinks.TrackPage("https://music.yandex.ru/collection"));
    }

    [Theory]
    [InlineData("https://passport.yandex.ru/auth?retpath=https%3A%2F%2Fmusic.yandex.ru", true)]
    [InlineData("https://social.yandex.ru/broker2/start?provider=vk", true)]
    [InlineData("https://plus.yandex.ru/", false)]
    [InlineData("https://open.spotify.com/", false)]
    [InlineData("https://yandex.ru/support/music/", false)]
    [InlineData("https://music.yandex.ru.example.com/", false)]
    [InlineData("http://passport.yandex.ru/auth", false)]
    public void Only_music_and_sign_in_pop_ups_stay_on_the_island(string url, bool stays) =>
        Assert.Equal(stays, SafeShell.IsOnHost(url, MusicPlayers.Hosts));

    // ------------------------------------------------------------------ our own build

    [Fact]
    public void The_originals_updates_are_off_and_typing_is_not_watched_from_the_start()
    {
        Assert.False(Updater.FromUpstream);
        Assert.False(new Settings().LayoutFix);
    }
}
