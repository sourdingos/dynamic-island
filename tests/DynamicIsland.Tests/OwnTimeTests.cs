using System.IO;
using DynamicIsland.Services;
using DynamicIsland.Views;
using Xunit;

namespace DynamicIsland.Tests;

/// <summary>Repeats of reminders, the to-do list's history, the timer, the drums, the sounds, the charge of Bluetooth devices.</summary>
[Collection("todo files")]
public class OwnTimeTests
{
    private static DateTime D(string s) => DateTime.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    private static void Sta(Action body)
    {
        Exception? failed = null;
        var t = new Thread(() => { try { body(); } catch (Exception e) { failed = e; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start(); t.Join();
        if (failed != null) throw new InvalidOperationException(failed.Message, failed);
    }

    // ---------------------------------------------------------------- repeats

    [Theory]
    [InlineData("day", "2026-12-22 09:00", "2026-12-22 09:00", "2026-12-23 09:00")]
    [InlineData("day", "2026-12-22 09:00", "2027-01-10 08:59", "2027-01-10 09:00")]          // the PC was off for weeks: the very next one, not all that were missed
    [InlineData("weekdays", "2026-12-25 09:00", "2026-12-25 09:00", "2026-12-28 09:00")]     // Friday → Monday
    [InlineData("weekdays", "2026-12-21 09:00", "2026-12-21 09:00", "2026-12-22 09:00")]
    [InlineData("week", "2026-12-22 18:30", "2026-12-22 18:30", "2026-12-29 18:30")]
    [InlineData("week", "2026-12-22 18:30", "2027-01-07 12:00", "2027-01-12 18:30")]
    [InlineData("month", "2026-01-31 10:00", "2026-01-31 10:00", "2026-02-28 10:00")]        // the 31st in February…
    [InlineData("month", "2026-01-31 10:00", "2026-02-28 10:00", "2026-03-31 10:00")]        // …and the 31st again after it
    [InlineData("month", "2026-12-15 10:00", "2026-12-15 10:00", "2027-01-15 10:00")]
    [InlineData("year", "2024-02-29 12:00", "2024-02-29 12:00", "2025-02-28 12:00")]
    [InlineData("year", "2024-02-29 12:00", "2027-02-28 12:00", "2028-02-29 12:00")]
    public void A_reminder_comes_again(string repeat, string first, string after, string next) => Assert.Equal(D(next), Repeats.Next(D(first), repeat, D(after)));

    [Fact]
    public void One_that_does_not_repeat_has_no_next_time()
    {
        Assert.Null(Repeats.Next(D("2026-12-22 09:00"), "", D("2026-12-22 09:00")));
        Assert.Null(Repeats.Next(D("2026-12-22 09:00"), "nonsense", D("2026-12-22 09:00")));
        Assert.All(Repeats.All, r => Assert.NotEmpty(Repeats.Name(r)));
    }

    [Fact]
    public void The_next_time_is_always_later_and_keeps_its_hour()
    {
        var rnd = new Random(3);
        foreach (var r in Repeats.All.Skip(1))
            for (int i = 0; i < 400; i++)
            {
                var first = D("2024-01-01").AddMinutes(rnd.Next(0, 900_000));
                var after = first.AddMinutes(rnd.Next(0, 900_000));
                var next = Repeats.Next(first, r, after)!.Value;
                Assert.True(next > after, $"{r}: {first} after {after} gave {next}");
                Assert.Equal(first.TimeOfDay, next.TimeOfDay);
                Assert.True((next - after).TotalDays <= (r switch { "day" => 1, "weekdays" => 3, "week" => 7, "month" => 31, _ => 366 }) + 0.001);
            }
    }

    // ---------------------------------------------------------------- the to-do list's history

    private sealed class History : IDisposable
    {
        private readonly string _was = TodoStore.FilePath, _dir = Path.Combine(Path.GetTempPath(), "atoll-todo-" + Guid.NewGuid().ToString("N"));
        private readonly bool _readOnly = Settings.ReadOnly;
        public History() { Directory.CreateDirectory(_dir); TodoStore.FilePath = Path.Combine(_dir, "todo-history.json"); Settings.ReadOnly = false; TodoStore.Forget(); }
        public void Dispose() { TodoStore.FilePath = _was; Settings.ReadOnly = _readOnly; TodoStore.Forget(); Directory.Delete(_dir, true); }
    }

    [Fact]
    public void What_is_ticked_goes_into_the_history_and_comes_back()
    {
        using var _ = new History();
        var now = D("2026-12-22 14:05");
        var list = new List<WidgetTodo> { TodoStore.New("  Отправить отчёт ", now.AddDays(-2)), TodoStore.New("Купить подарок", now) };
        Assert.Equal("Отправить отчёт", list[0].Text);
        Assert.Equal(now, list[1].Created);

        TodoStore.Tick(list[0], true, now);
        TodoStore.Tick(list[0], true, now.AddMinutes(1));   // twice: once
        var done = Assert.Single(TodoStore.History);
        Assert.Equal(("Отправить отчёт", now.AddDays(-2), now), (done.Text, done.Created!.Value, done.Done));
        TodoStore.Tick(list[0], false, now);                // a wrong tick taken back
        Assert.Empty(TodoStore.History);
        Assert.Null(list[0].DoneAt);

        TodoStore.Tick(list[0], true, now);
        Assert.False(TodoStore.Tidy(list, now.AddHours(3)));    // the same day: it stays, struck out
        Assert.Equal(2, list.Count);
        Assert.True(TodoStore.Tidy(list, now.Date.AddDays(1).AddMinutes(1)));
        Assert.Equal("Купить подарок", Assert.Single(list).Text);

        TodoStore.Forget();                                     // read again from its file
        done = Assert.Single(TodoStore.History);
        TodoStore.Return(done, list);
        Assert.Equal(["Отправить отчёт", "Купить подарок"], list.Select(t => t.Text));
        Assert.False(list[0].Done);
        Assert.Equal(now.AddDays(-2), list[0].Created);
        Assert.Empty(TodoStore.History);
    }

    [Fact]
    public void Ticks_from_before_the_history_go_into_it_and_it_has_an_end()
    {
        using var _ = new History();
        var now = D("2026-12-22 10:00");
        var list = new List<WidgetTodo> { new() { Text = "давно сделано", Done = true }, new() { Text = "ещё нет" } };
        Assert.True(TodoStore.Tidy(list, now));
        Assert.Equal(2, list.Count);                            // today it still can be seen struck out
        Assert.Equal("давно сделано", Assert.Single(TodoStore.History).Text);
        for (int i = 0; i < TodoStore.Keep + 5; i++) TodoStore.Tick(TodoStore.New("дело " + i, now), true, now.AddMinutes(i));
        Assert.Equal(TodoStore.Keep, TodoStore.History.Count);
        Assert.Equal("дело " + (TodoStore.Keep + 4), TodoStore.History[0].Text);
        TodoStore.Clear();
        TodoStore.Forget();
        Assert.Empty(TodoStore.History);
    }

    [Fact]
    public void A_broken_history_file_is_put_aside_not_lost()
    {
        using var _ = new History();
        File.WriteAllText(TodoStore.FilePath, "{ not json");
        Assert.Empty(TodoStore.History);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(TodoStore.FilePath)!, "*.broken-*"));
    }

    // ---------------------------------------------------------------- the timer

    [Fact]
    public void A_timer_takes_more_time_running_or_waiting()
    {
        var t = new TimerService();
        t.SetKind(TimerKind.Timer);
        t.SetDuration(TimeSpan.FromSeconds(95));
        t.Add(TimeSpan.FromMinutes(1));                      // nothing runs: nothing changes
        Assert.Equal(TimeSpan.FromSeconds(95), t.Duration);
        t.Start();
        t.Add(TimeSpan.FromMinutes(1));
        Assert.InRange(t.Remaining.TotalSeconds, 153, 155);
        t.Pause();
        t.Add(TimeSpan.FromMinutes(5));
        Assert.InRange(t.Remaining.TotalSeconds, 453, 455);
        Assert.InRange(t.Progress, 0, 1);
    }

    // ---------------------------------------------------------------- the drums and the month

    [Fact]
    public void Digits_typed_on_a_drum_make_one_number_and_go_on() => Sta(() =>
    {
        var m = new NumberWheel { Maximum = 59 };
        int left = 0;
        m.Leave += by => left += by;
        m.Type(4); Assert.Equal((4, 0), (m.Number, left));
        m.Type(5); Assert.Equal((45, 1), (m.Number, left));       // two of them: on to the next drum
        m.Type(7); Assert.Equal((7, 2), (m.Number, left));        // no second digit can follow a 7
        var h = new NumberWheel { Maximum = 23 };
        h.Type(2); h.Type(9);                                     // 29 hours are none: the 9 starts anew
        Assert.Equal(9, h.Number);

        var d = new DurationPicker(20) { Value = new TimeSpan(1, 2, 3) };
        Assert.Equal(new TimeSpan(1, 2, 3), d.Value);
        d.Value = TimeSpan.FromDays(3);
        Assert.Equal(new TimeSpan(23, 59, 59), d.Value);
        d.Value = TimeSpan.FromSeconds(-5);
        Assert.Equal(TimeSpan.Zero, d.Value);
    });

    [Theory]
    [InlineData("2026-12-22 20:17", "2026-12-22 21:00")]
    [InlineData("2026-12-22 20:50", "2026-12-22 22:00")]     // 21:00 is ten minutes away: the next one
    [InlineData("2026-12-22 23:50", "2026-12-23 01:00")]
    [InlineData("2026-12-22 08:45", "2026-12-22 09:00")]
    public void A_new_reminder_starts_from_the_next_hour(string now, string at) => Assert.Equal(D(at), WhenPicker.NextHour(D(now)));

    [Fact]
    public void Every_day_of_the_week_has_a_name_of_its_own()   // Windows' shortest: "П" for Monday and for Friday
    {
        var names = Enum.GetValues<DayOfWeek>().Select(WhenPicker.DayName).ToList();
        Assert.Equal(7, names.Distinct().Count());
        Assert.All(names, n => Assert.InRange(n.Length, 1, 3));
    }

    // ---------------------------------------------------------------- the sounds

    [Fact]
    public void Every_sound_is_heard_and_none_is_too_loud()
    {
        foreach (var (id, name) in Signals.Sounds.Where(s => s.Id != "windows"))
        {
            var s = Signals.Samples(id);
            Assert.NotEmpty(name);
            Assert.InRange(s.Length / 2 / (double)Signals.Rate, 0.3, 4);
            Assert.InRange(s.Max(Math.Abs), 0.85, 0.93);
            Assert.True(Math.Sqrt(s.Sum(x => (double)x * x) / s.Length) > 0.03, id + " is nearly silent");
            Assert.True(Math.Abs(s[0]) < 0.05 && Math.Abs(s[^1]) < 0.02, id + " clicks at an end");
        }
    }

    [Fact]
    public void A_ringing_one_repeats_for_its_time_and_stops_softly()
    {
        var one = Signals.Samples("drop");
        float[] Hear(double seconds, int stopAfter = int.MaxValue)
        {
            var ring = new Signals.Ringing();
            var source = new Signals.Source(one, 1, seconds, ring);
            var all = new List<float>();
            var chunk = new float[4410];
            for (int n; (n = source.Read(chunk)) > 0;)
            {
                all.AddRange(chunk[..n]);
                if (all.Count >= stopAfter) ring.Stop();
                Assert.True(all.Count < Signals.Rate * 2 * 60, "it never ends");
            }
            return [.. all];
        }
        Assert.Equal(one.Length, Hear(0).Length);                                  // once
        var ten = Hear(10);
        Assert.InRange(ten.Length / 2 / (double)Signals.Rate, 10, 11.1);           // to the end of the time it began in
        var cut = Hear(10, stopAfter: Signals.Rate * 2);
        Assert.InRange(cut.Length / 2 / (double)Signals.Rate, 1, 1.2);
        Assert.True(Math.Abs(cut[^1]) < 0.02);
    }

    /// <summary>With ATOLL_HEAR=1 (a PC with a sound card): it really plays, and nothing is written to the log.</summary>
    [Fact]
    public void It_plays()
    {
        if (Environment.GetEnvironmentVariable("ATOLL_HEAR") != "1") return;
        foreach (var over in new[] { false, true })
        {
            var ring = Signals.Play("chime", 0.8, over ? 4 : 0, over);
            Thread.Sleep(600);
            Assert.True(ring.Playing, "it ended at once");
            Thread.Sleep(over ? 1200 : 2400);
            if (over) { Assert.True(ring.Playing); ring.Stop(); Thread.Sleep(400); }
            Assert.False(ring.Playing);
        }
    }

    // ---------------------------------------------------------------- the charge of Bluetooth devices

    private static BluetoothBattery.Node N(string id, int box, string? name, int? percent = null, bool? on = null) => new(id, new Guid(box, 0, 0, new byte[8]), name, percent, on);

    [Fact]
    public void One_line_for_a_device_by_its_own_name()
    {
        var found = BluetoothBattery.Merge(
        [
            N(@"BTHENUM\DEV_F84E17A1B2C3\8&1", 1, "WH-1000XM5", on: true),
            N(@"BTHENUM\{0000111E-0000-1000-8000-00805F9B34FB}_VID&1\8&1", 1, "WH-1000XM5 Hands-Free AG", 78),
            N(@"BTHENUM\{0000110B-0000-1000-8000-00805F9B34FB}_VID&1\8&1", 1, "WH-1000XM5 Stereo"),
            N(@"BTHLE\DEV_D0F5C1A2B3C4\8&2", 2, "MX Master 3S", 45, true),
            N(@"BTHENUM\{0000111E-0000-1000-8000-00805F9B34FB}_X\8&3", 3, "Колонка Hands-Free AG", 60),
            N(@"BTHENUM\DEV_111111111111\8&4", 4, "Старые наушники", on: false),                       // switched off: the number is old
            N(@"BTHENUM\{0000111E-0000-1000-8000-00805F9B34FB}_Y\8&4", 4, "Старые наушники Hands-Free AG", 90),
            N(@"BTHENUM\DEV_222222222222\8&5", 5, "Телефон", on: true),                                // says nothing
        ]);
        Assert.Equal(["MX Master 3S 45", "WH-1000XM5 78", "Колонка 60"], found.Select(r => r.Device + " " + r.Percent).Order(StringComparer.Ordinal));   // (which alphabet comes first is up to the language of Windows)
    }

    [Fact]
    public void The_tree_of_devices_is_read()
    {
        // no Bluetooth on the build machine: other devices are read the same way
        Assert.NotNull(BluetoothBattery.Read());
        if (Environment.GetEnvironmentVariable("WINEPREFIX") != null) return;
        var nodes = new[] { "ROOT", "ACPI", "PCI", "SWD" }.SelectMany(BluetoothBattery.Nodes).ToList();
        Assert.NotEmpty(nodes);
        Assert.Contains(nodes, n => n.Name is { Length: > 3 });
        Assert.Contains(nodes, n => n.Container != Guid.Empty);
        Assert.All(nodes, n => Assert.Null(n.Percent));
    }
}
