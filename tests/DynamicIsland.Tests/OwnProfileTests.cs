using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>The profile as one file: sealed and opened, packed on one computer and unpacked on another, put in place and taken back.</summary>
public class OwnProfileTests
{
    private const int Few = 1000;   // rounds: the tests needn't wait

    public OwnProfileTests() => Profile.Patience = TimeSpan.FromMilliseconds(300);

    /// <summary>Wine has no PBKDF2, and it moves a folder with an open file in it: there these are for a real Windows alone.</summary>
    private static bool Wine => System.Runtime.InteropServices.NativeLibrary.TryLoad("ntdll.dll", out var h) && System.Runtime.InteropServices.NativeLibrary.TryGetExport(h, "wine_get_version", out _);

    private static byte[] Sealed(byte[] what, string password)
    {
        using var to = new MemoryStream();
        using (var s = SealedFile.Write(to, password, Few)) for (int at = 0; at < what.Length; at += 70_001) s.Write(what, at, Math.Min(70_001, what.Length - at));
        return to.ToArray();
    }

    private static byte[] Opened(byte[] what, string password) { using var to = new MemoryStream(); SealedFile.Open(new MemoryStream(what), password, to); return to.ToArray(); }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(1 << 20)]
    [InlineData((2 << 20) + 5)]
    public void Sealed_with_a_password_and_opened_with_it(int length)
    {
        if (Wine) return;
        var what = new byte[length];
        new Random(5).NextBytes(what);
        var closed = Sealed(what, "пароль 1");
        Assert.True(what.AsSpan().SequenceEqual(Opened(closed, "пароль 1")));
        Assert.Throws<SealedFile.WrongPassword>(() => Opened(closed, "пароль 2"));
        Assert.False(Sealed(what, "пароль 1").AsSpan().SequenceEqual(closed));   // the same twice doesn't look the same
    }

    [Fact]
    public void Whatever_is_done_to_it_is_noticed()
    {
        if (Wine) return;
        var what = new byte[(2 << 20) + 5];
        new Random(7).NextBytes(what);
        var closed = Sealed(what, "x");
        const int head = 36, piece = 20 + (1 << 20);
        byte[] With(Action<byte[]> change) { var c = (byte[])closed.Clone(); change(c); return c; }
        Assert.Throws<SealedFile.WrongPassword>(() => Opened(With(c => c[head + 40] ^= 1), "x"));                  // in the first piece it can't be told from a wrong password
        Assert.Throws<SealedFile.Damaged>(() => Opened(With(c => c[head + piece + 40] ^= 1), "x"));
        Assert.Throws<SealedFile.Damaged>(() => Opened(closed[..(head + 2 * piece)], "x"));                       // the last piece cut off
        Assert.Throws<SealedFile.Damaged>(() => Opened(closed[..^3], "x"));
        Assert.Throws<SealedFile.Damaged>(() => Opened(With(c => c[head + 2 * piece - piece + 3] |= 0x80), "x"));   // the second called the last
        Assert.Throws<SealedFile.Damaged>(() => Opened(With(c =>
        {
            var one = c[(head + piece)..(head + 2 * piece)];
            c.AsSpan(head, piece).CopyTo(c.AsSpan(head + piece));                                                  // a piece in another's place
            _ = one;
        }), "x"));
        Assert.Throws<SealedFile.Damaged>(() => Opened(Encoding.UTF8.GetBytes("что угодно, только не это"), "x"));
    }

    // ================================================================ from one computer to another

    private sealed class Two : IDisposable
    {
        public readonly string Root = Path.Combine(Path.GetTempPath(), "atoll-profile-" + Guid.NewGuid().ToString("N"));
        public readonly Profile.Places Old, New;
        public string File_ => Path.Combine(Root, "me.atollprofile");

        public Two()
        {
            string At(string who, string what) { var d = Path.Combine(Root, who, what); Directory.CreateDirectory(d); return d; }
            Old = new(At("old", "roaming"), At("old", "local"), new Dictionary<string, string> { ["user"] = Path.Combine(Root, "old", "user"), ["roaming"] = Path.Combine(Root, "old"), ["documents"] = @"E:\Документы", ["programs"] = @"C:\Program Files" }, [2560, 1440]);
            New = new(At("new", "roaming"), At("new", "local"), new Dictionary<string, string> { ["user"] = Path.Combine(Root, "new", "user"), ["roaming"] = Path.Combine(Root, "new"), ["documents"] = Path.Combine(Root, "new", "user", "Documents"), ["programs"] = @"D:\Программы" }, [1280, 720]);
            Directory.CreateDirectory(Path.Combine(Root, "old", "user")); Directory.CreateDirectory(Path.Combine(Root, "new", "user", "Documents", "Музыка"));
        }

        public void Put(Profile.Places on, string name, string text)
        {
            var at = Path.Combine(name.StartsWith("covers") ? on.Local : on.Roaming, name);
            Directory.CreateDirectory(Path.GetDirectoryName(at)!);
            File.WriteAllText(at, text);
        }
        public string? Read(Profile.Places on, string name) => Path.Combine(name.StartsWith("covers") ? on.Local : on.Roaming, name) is var at && File.Exists(at) ? File.ReadAllText(at) : null;
        public void Dispose() { try { Directory.Delete(Root, true); } catch (IOException) { } }

        public string Sound => Path.Combine(Root, "old", "user", "Звуки", "мой звонок.wav");
        public string Shelved => Path.Combine(Root, "old", "user", "смета.xlsx");

        public void Fill()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Sound)!);
            File.WriteAllText(Sound, "звук");
            File.WriteAllText(Shelved, "таблица");
            Directory.CreateDirectory(Path.Combine(Root, "old", "user", "Проект"));
            var s = new Settings
            {
                OwnVersion = Settings.CurrentOwn, Language = "ru", SignedInSeen = DateTime.Now, NightDim = true,
                SoundOf = new() { ["timer"] = Sound, ["reminder"] = "bell" },
                DockApps = [Path.Combine(Root, "old", "user", "App", "мессенджер.exe"), @"C:\Program Files\Редактор\editor.exe", @"C:\Windows\notepad.exe", Path.Combine(Root, "old", "Меню", "Плеер.lnk")],
                Shelf = [Shelved, Path.Combine(Root, "old", "user", "Проект")],
                MusicFolder = @"E:\Документы\Музыка", WidgetTodos = [new() { Text = Path.Combine(Root, "old", "user") + " — прибраться", Created = DateTime.Now }],
                StartReminders = [new() { Title = "почта" }],
                CenterX = 1300, Top = 100, AttachAt = [2560, 720], AppPlaces = new() { ["chrome"] = [200, 0], ["beside"] = [-800, 40] },
            };
            s.Parts.Left = [new() { Id = "open:" + Path.Combine(Root, "old", "user", "App", "игра.exe") }, new() { Id = "open:https://example.com" }];
            Put(Old, "settings.json", JsonSerializer.Serialize(s));
            Put(Old, "notes.json", JsonSerializer.Serialize(new[] { new Note { Text = @"C:\Program Files — папка", Format = "b0+2" }, new Note { Text = "вторая" } }));
            Put(Old, "todo-history.json", "[{\"Text\":\"раз\",\"Pictures\":[\"снимок.png\"]}]");
            Put(Old, "pictures\\снимок.png", "картинка");
            Put(Old, "lyrics\\песня.lrc", "слова");
            Put(Old, "что-то новое.json", "{}");
            Put(Old, "settings.json.tmp", "мусор"); Put(Old, "notes.json.broken-20260101-000000", "мусор");
            Put(Old, "covers\\a\\1.jpg", "обложка");
            Put(Old, "games.json", JsonSerializer.Serialize(new[] { new Game { Name = "Одна", Exe = Path.Combine(Root, "old", "user", "Games", "one.exe"), Cover = Path.Combine(Root, "old", "local", "covers", "a", "1.jpg"), Note = @"C:\Program Files" }, new Game { Name = "Другая" } }));
            Put(Old, "usage.json", JsonSerializer.Serialize(new { Programs = new Dictionary<string, object> { ["chrome"] = new { Name = "Хром", Path = @"C:\Program Files\Google\chrome.exe" } }, Days = new Dictionary<string, object>() }));
            Put(New, "settings.json", JsonSerializer.Serialize(new Settings { OwnVersion = Settings.CurrentOwn, Language = "en" }));
            Put(New, "notes.json", "[]");
            Put(New, "covers\\чужая.jpg", "была здесь");
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("секрет")]
    public void All_of_it_comes_to_the_other_computer(string password)
    {
        if (Wine && password.Length > 0) return;
        using var c = new Two();
        c.Fill();
        var about = Profile.Save(c.File_, password, "ключ-gemini", autostart: true, "2.5.0 own 10", c.Old);
        Assert.False(File.Exists(c.File_ + ".part"));
        Assert.Equal((2, 1, 1, 1, 2, 1, 1), (about.Counts["notes"], about.Counts["todos"], about.Counts["done"], about.Counts["reminders"], about.Counts["games"], about.Counts["pictures"], about.Counts["covers"]));
        Assert.Equal("все настройки, заметок: 2, дел: 1, дел в истории: 1, напоминаний: 1, игр: 2, снимков: 1, обложек: 1", Profile.Words(about));
        Assert.Equal(password.Length > 0, about.Key);
        Assert.Equal(password.Length > 0, SealedFile.IsSealed(c.File_));
        var bytes = File.ReadAllBytes(c.File_);
        Assert.Equal(password.Length == 0, Encoding.Latin1.GetString(bytes).Contains("roaming/notes.json"));   // sealed: not even names are seen

        if (password.Length > 0)
        {
            Assert.Contains("паролем", Assert.Throws<Profile.Trouble>(() => Profile.Open(c.File_, "", c.New)).Message);
            Assert.Contains("не подходит", Assert.Throws<Profile.Trouble>(() => Profile.Open(c.File_, "другой", c.New)).Message);
        }
        Profile.Swapped made;
        Assert.Equal([Path.Combine(c.Root, "old", "user", "Проект")], about.Outside);
        // the player has its shortcut elsewhere here
        using (var open = Profile.Open(c.File_, password, c.New)) made = Profile.Prepare(open, c.New, k => "закрыт:" + k, autostartHere: false, name => name == "Плеер" ? @"D:\Меню\Плеер.lnk" : null);
        Assert.Empty(Directory.GetFiles(c.New.Local, "*.tmp"));                         // what was opened for reading is gone
        Assert.Equal("[]", c.Read(c.New, "notes.json"));                              // nothing is changed yet
        Assert.Equal(6, made.Missing.Count);
        foreach (var gone in new[] { "мессенджер", "editor", "игра", "Одна", "Проект", "Плеер" }) Assert.Contains(gone, made.Missing);
        Assert.DoesNotContain("Музыка", made.Missing);                               // that folder is here

        var done = Profile.SwapIfWaiting(c.New)!;
        Assert.Equal(("loaded", true, false), (done.Kind, done.About.Autostart, done.AutostartWas));
        var s = JsonSerializer.Deserialize<Settings>(c.Read(c.New, "settings.json")!)!;
        Assert.True(s.NightDim && s.Language == "ru" && s.SignedInSeen == null);
        Assert.Equal(Path.Combine(c.New.Roaming, "brought", "01-мой звонок.wav"), s.SoundOf["timer"]);
        Assert.Equal("звук", File.ReadAllText(s.SoundOf["timer"]));
        Assert.Equal("bell", s.SoundOf["reminder"]);
        Assert.Equal([Path.Combine(c.Root, "new", "user", "App", "мессенджер.exe"), @"D:\Программы\Редактор\editor.exe", @"C:\Windows\notepad.exe", @"D:\Меню\Плеер.lnk"], s.DockApps);
        Assert.Equal([Path.Combine(c.New.Roaming, "brought", "02-смета.xlsx"), Path.Combine(c.Root, "new", "user", "Проект")], s.Shelf);
        Assert.Equal("таблица", File.ReadAllText(s.Shelf[0]));
        Assert.Equal(Path.Combine(c.Root, "new", "user", "Documents", "Музыка"), s.MusicFolder);
        Assert.Equal(["open:" + Path.Combine(c.Root, "new", "user", "App", "игра.exe"), "open:https://example.com"], s.Parts.Left.Select(p => p.Id));
        Assert.Equal(Path.Combine(c.Root, "old", "user") + " — прибраться", s.WidgetTodos[0].Text);     // the user's own words are left alone
        Assert.Equal("почта", Assert.Single(s.StartReminders).Title);
        Assert.Equal(password.Length > 0 ? "закрыт:ключ-gemini" : null, (JsonNode.Parse(c.Read(c.New, "settings.json")!) as JsonObject)!["GeminiVoiceApiKeySealed"]?.GetValue<string>());
        Assert.Equal(c.Read(c.Old, "notes.json"), c.Read(c.New, "notes.json"));
        Assert.Equal(("картинка", "слова", "{}", "обложка"), (c.Read(c.New, "pictures\\снимок.png"), c.Read(c.New, "lyrics\\песня.lrc"), c.Read(c.New, "что-то новое.json"), c.Read(c.New, "covers\\a\\1.jpg")));
        Assert.Null(c.Read(c.New, "settings.json.tmp"));
        Assert.Null(c.Read(c.New, "covers\\чужая.jpg"));                            // in place of what was there, not beside it
        var game = JsonSerializer.Deserialize<List<Game>>(c.Read(c.New, "games.json")!)![0];
        Assert.Equal((Path.Combine(c.Root, "new", "user", "Games", "one.exe"), @"C:\Program Files"), (game.Exe, game.Note));
        Assert.Equal(@"D:\Программы\Google\chrome.exe", JsonNode.Parse(c.Read(c.New, "usage.json")!)!["Programs"]!["chrome"]!["Path"]!.GetValue<string>());
        // half the screen: half the way (and what stood on another screen is seen to where it is put)
        Assert.Equal((650d, 50d), (s.CenterX, s.Top));
        Assert.Equal([1280d, 360d], s.AttachAt!);
        Assert.Equal([100d, 0d], s.AppPlaces["chrome"]);
        Assert.Equal([-800d, 20d], s.AppPlaces["beside"]);
        Assert.False(Directory.Exists(c.New.Incoming));
        Assert.Null(Profile.SwapIfWaiting(c.New));                                   // once

        // ---- and back, and forth again
        var last = Profile.Last(c.New)!;
        Assert.False(last.Told);
        Profile.Told(c.New, last);
        Assert.True(Profile.Last(c.New)!.Told);
        c.Put(c.New, "notes.json", "[1]");
        Profile.PrepareBack(c.New, last, autostartHere: true);
        done = Profile.SwapIfWaiting(c.New)!;
        Assert.Equal(("back", false, true), (done.Kind, done.About.Autostart, done.AutostartWas));
        Assert.Equal(("[]", "была здесь"), (c.Read(c.New, "notes.json"), c.Read(c.New, "covers\\чужая.jpg")));
        Profile.PrepareBack(c.New, Profile.Last(c.New)!, autostartHere: false);
        Assert.Equal("loaded", Profile.SwapIfWaiting(c.New)!.Kind);
        Assert.Equal("[1]", c.Read(c.New, "notes.json"));
    }

    [Fact]
    public void What_is_no_profile_or_too_new_is_refused()
    {
        using var c = new Two();
        c.Fill();
        var other = Path.Combine(c.Root, "other.zip");
        File.WriteAllText(other, "просто текст, длиннее шапки");
        Assert.Contains("не профиль", Assert.Throws<Profile.Trouble>(() => Profile.Open(other, "", c.New)).Message);
        File.Delete(other);
        using (var z = ZipFile.Open(other, ZipArchiveMode.Create)) { using var w = new StreamWriter(z.CreateEntry("a.txt").Open()); w.Write("a"); }
        Assert.Contains("не профиль", Assert.Throws<Profile.Trouble>(() => Profile.Open(other, "", c.New)).Message);
        Profile.Save(c.File_, "", "", false, "9.9", c.Old);
        void Change(string entry, Func<string, string> how)
        {
            using var z = ZipFile.Open(c.File_, ZipArchiveMode.Update);
            var e = z.GetEntry(entry)!;
            string was;
            using (var r = new StreamReader(e.Open())) was = r.ReadToEnd();
            e.Delete();
            using var w = new StreamWriter(z.CreateEntry(entry).Open());
            w.Write(how(was));
        }
        Change("profile.json", s => s.Replace($"\"Own\":{Settings.CurrentOwn}", "\"Own\":99"));
        Assert.Contains("новой версией", Assert.Throws<Profile.Trouble>(() => Profile.Open(c.File_, "", c.New)).Message);
        Assert.Contains("не прочитать", Assert.Throws<Profile.Trouble>(() => Profile.Open(Path.Combine(c.Root, "missing.atollprofile"), "", c.New)).Message);
    }

    [Fact]
    public void Names_that_lead_out_of_the_folder_are_not_followed()
    {
        using var c = new Two();
        c.Fill();
        Profile.Save(c.File_, "", "", false, "x", c.Old);
        using (var z = ZipFile.Open(c.File_, ZipArchiveMode.Update))
            foreach (var bad in new[] { "roaming/../../out.txt", "roaming/..\\..\\out.txt", "roaming/C:/out.txt", "roaming//out.txt", "elsewhere/out.txt", "../out.txt", "covers/a/../../../out.txt" })
            { using var w = new StreamWriter(z.CreateEntry(bad).Open()); w.Write("чужое"); }
        using (var open = Profile.Open(c.File_, "", c.New)) Profile.Prepare(open, c.New, k => k, false);
        Assert.Empty(Directory.GetFiles(c.Root, "out.txt", SearchOption.AllDirectories));
    }

    [Fact]
    public void All_or_nothing()
    {
        using var c = new Two();
        c.Fill();
        Profile.Save(c.File_, "", "", false, "x", c.Old);
        // the program was closed in the middle of unpacking: nothing is swapped, what was begun goes
        Directory.CreateDirectory(Path.Combine(c.New.Incoming, "roaming"));
        Assert.Null(Profile.SwapIfWaiting(c.New));
        Assert.False(Directory.Exists(c.New.Incoming));
        if (Wine) return;
        // a file of ours is held by somebody: the swap fails, and everything is as it was
        using (var open = Profile.Open(c.File_, "", c.New)) Profile.Prepare(open, c.New, k => k, false);
        using (File.Open(Path.Combine(c.New.Local, "covers", "чужая.jpg"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Null(Profile.SwapIfWaiting(c.New));
        Assert.Equal(("[]", "была здесь"), (c.Read(c.New, "notes.json"), c.Read(c.New, "covers\\чужая.jpg")));
        Assert.True(Profile.Failed(c.New));
        Assert.False(Profile.Failed(c.New));         // told once
        Assert.Null(Profile.SwapIfWaiting(c.New));   // it isn't tried for ever
        Assert.False(Directory.Exists(c.New.Incoming));
        Assert.Equal("[]", c.Read(c.New, "notes.json"));
        // the same on the way back: what was there before is the only copy, and stays
        using (var open = Profile.Open(c.File_, "", c.New)) Profile.Prepare(open, c.New, k => k, false);
        Assert.Equal("loaded", Profile.SwapIfWaiting(c.New)!.Kind);
        Profile.PrepareBack(c.New, Profile.Last(c.New)!, false);
        using (File.Open(Path.Combine(c.New.Roaming, "notes.json"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Null(Profile.SwapIfWaiting(c.New));
        Assert.Equal(c.Read(c.Old, "notes.json"), c.Read(c.New, "notes.json"));
        Profile.PrepareBack(c.New, Profile.Last(c.New)!, false);
        Assert.Equal("back", Profile.SwapIfWaiting(c.New)!.Kind);
        Assert.Equal(("[]", "была здесь"), (c.Read(c.New, "notes.json"), c.Read(c.New, "covers\\чужая.jpg")));
    }
    /// <summary>The computer goes out in the middle of putting it in place: whichever step was the last, nothing of either is lost.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Broken_off_in_the_middle_it_is_ended_the_next_time(int steps)
    {
        using var c = new Two();
        c.Fill();
        Profile.Save(c.File_, "", "", false, "x", c.Old);
        using (var open = Profile.Open(c.File_, "", c.New)) Profile.Prepare(open, c.New, k => k, false);
        Directory.CreateDirectory(c.New.Before);
        var moves = new[]
        {
            (c.New.Roaming, Path.Combine(c.New.Before, "roaming")), (Path.Combine(c.New.Local, "covers"), Path.Combine(c.New.Before, "covers")),
            (Path.Combine(c.New.Incoming, "roaming"), c.New.Roaming), (Path.Combine(c.New.Incoming, "covers"), Path.Combine(c.New.Local, "covers")),
        };
        foreach (var (from, to) in moves.Take(steps)) if (Directory.Exists(from)) Directory.Move(from, to);
        Assert.Equal("loaded", Profile.SwapIfWaiting(c.New)!.Kind);
        Assert.Equal(c.Read(c.Old, "notes.json"), c.Read(c.New, "notes.json"));
        Assert.False(Directory.Exists(c.New.Incoming));
        Profile.PrepareBack(c.New, Profile.Last(c.New)!, false);
        Assert.Equal("back", Profile.SwapIfWaiting(c.New)!.Kind);
        Assert.Equal(("[]", "была здесь"), (c.Read(c.New, "notes.json"), c.Read(c.New, "covers\\чужая.jpg")));
    }
}
