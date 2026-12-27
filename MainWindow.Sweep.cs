using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: «Очистка фона»: what isn't needed now is closed in one go, before a game or when the computer is out of breath. What goes is seen
/// in a list first (unless the user wants it at once), and what stays, with the reason; one that asks about saving is left open; what was
/// closed comes back with one button. Which processes make a program and what stays: <see cref="Sweep"/>; the closing: <see cref="SweepCloser"/>.
/// Settings and the program itself: only programs of this user, never Windows' own parts, nothing that needs an administrator.
/// </summary>
public partial class MainWindow
{
    private const string SweepGlyph = "\uEA99";

    /// <summary>What runs now and can be spoken of, as it was looked at last.</summary>
    private List<Sweep.Program> _sweepNow = [];
    private long _sweepAt;                // when that was; 0: it is to be looked at anew
    private bool _sweepLooking, _sweeping;
    private int _sweepLooks;              // since the list was opened
    /// <summary>Goes up with every change: what shows it draws itself again.</summary>
    private int _sweepTurn;
    /// <summary>Ticked or unticked by hand: for this time only.</summary>
    private readonly Dictionary<string, bool> _sweepByHand = [];
    /// <summary>What became of those being closed (null: on their way).</summary>
    private readonly Dictionary<string, SweepCloser.End?> _sweepEnds = [];
    private (int Closed, int Of, long Bytes)? _sweepDone;
    /// <summary>What was closed is being started again: so many of so many.</summary>
    private (int Done, int Of)? _sweepReturns;
    /// <summary>What was closed and can come back, till this program is closed itself.</summary>
    private readonly List<SweepCloser.Gone> _sweepGone = [];
    private AudioService? _sweepEars;     // used by the look alone, one at a time
    /// <summary>Who was heard a moment ago is heard: there is silence between two songs.</summary>
    private readonly Dictionary<int, long> _sweepHeard = [];
#if DEBUG
    /// <summary>Tests: what runs, instead of what does; and the one that looks at real programs and closes its own.</summary>
    private Func<List<Sweep.Program>>? _sweepTold;
    private bool _sweepReal;
    private bool SweepPretends => Settings.ReadOnly && !_sweepReal;
#else
    private static bool SweepPretends => Settings.ReadOnly;
#endif

    // ================================================================ what runs

    private Sweep.Rules SweepRules() => new()
    {
        Mode = _settings.SweepMode, Never = [.. _settings.SweepNever], Only = [.. _settings.SweepOnly], Quietly = _sweptForGame,
        KeepFront = _settings.SweepKeepFront, KeepHeard = _settings.SweepKeepHeard, KeepShops = _settings.SweepKeepShops, KeepDevices = _settings.SweepKeepDevices, KeepNets = _settings.SweepKeepNets,
        KeepBusy = _settings.SweepKeepBusy, KeepSmall = _settings.SweepKeepSmall,
        Front = (int)_front.Pid, FullScreen = _hwnd != IntPtr.Zero && Native.IsFullscreenAppActive(_hwnd) ? (int)_front.Pid : 0,
        Loading = _downloads.Current != null, IsGame = SweepGames(), Self = Environment.ProcessId,
    };

    /// <summary>Is it one of the shelf's games? (As the shelf is now: asked from another thread.)</summary>
    private Func<string, bool> SweepGames()
    {
        var games = Games.Games.Where(g => !g.Ignored && (g.Exe.Length > 0 || g.Folder.Length > 0)).Select(g => (g.Exe, g.Folder)).ToArray();
        return exe => games.Any(g => exe.Equals(g.Exe, StringComparison.OrdinalIgnoreCase) || GameFinder.Inside(exe, g.Folder));
    }

    private async Task LookAtPrograms(bool ears = true)
    {
        if (_sweepLooking) return;
        _sweepLooking = true;
        try
        {
            var rules = SweepRules();
            List<Sweep.Program> found;
#if DEBUG
            if (_sweepTold is { } told) found = Judge(told(), rules);
            else
#endif
            if (SweepPretends) found = Judge(SweepMadeUp(), rules);
            else
            {
                long now = Environment.TickCount64;
                found = await Task.Run(() =>
                {
                    if (rules.KeepHeard && ears)
                    {
                        foreach (int id in (_sweepEars ??= new AudioService()).Heard()) _sweepHeard[id] = now;
                        foreach (var (id, at) in _sweepHeard.ToList()) if (now - at > 12_000) _sweepHeard.Remove(id);
                    }
                    return SweepScan.Look(rules with { Heard = _sweepHeard.Keys.ToHashSet() });
                });
            }
            if (_sweeping) return;   // the rows say what becomes of them till it is over
            _sweepNow = found;
            foreach (var key in _sweepEnds.Keys.ToList()) if (found.All(p => p.Key != key)) _sweepEnds.Remove(key);
        }
        catch (Exception ex) { Log.Error("sweep: look", ex); }
        finally { _sweepLooking = false; _sweepAt = Environment.TickCount64; _sweepTurn++; }
    }

    private static List<Sweep.Program> Judge(List<Sweep.Program> all, Sweep.Rules rules)
    {
        foreach (var p in all) p.Why = Sweep.WhyStays(p, rules);
        return all.FindAll(Sweep.Shown);
    }

    /// <summary>For pictures and films: a computer that isn't anyone's.</summary>
    private static List<Sweep.Program> SweepMadeUp()
    {
        int id = 100;
        Sweep.Program One(string name, int processes, double mb, bool open, string exe)
        {
            var path = $@"C:\Program Files\{exe}\{exe}.exe";
            var procs = Enumerable.Range(0, processes).Select(_ => new Sweep.Proc(++id, 0, exe + ".exe", path, (long)(mb / processes * 1048576), DateTime.UtcNow)).ToList();
            var p = new Sweep.Program { Key = path.ToLowerInvariant(), Root = procs[0], Name = name };
            p.Procs.AddRange(procs);
            if (open) p.Windows.Add(new(id, procs[0].Id, name, false));
            return p;
        }
        return
        [
            One(L.T("Браузер"), 24, 2860, true, "browser"), One(L.T("Редактор кода"), 11, 1240, true, "editor"), One(L.T("Мессенджер"), 6, 610, false, "messenger"), One(L.T("Почта"), 3, 420, true, "mail"),
            One(L.T("Облачный диск"), 2, 180, false, "clouddisk"), One(L.T("Магазин игр"), 7, 540, false, "steam"), One(L.T("Программа мыши"), 3, 210, false, "lghub"), One("VPN", 1, 90, false, "vpnclient"),
            One(L.T("Обновления принтера"), 1, 60, false, "printer"),
        ];
    }

    // ================================================================ what goes

    private bool SweepOnlyThese => _settings.SweepMode == "only";

    /// <summary>Will it be closed?</summary>
    private bool SweepTicked(Sweep.Program p) => p.Why != Sweep.Stay.Admin && (SweepOnlyThese ? p.Why == Sweep.Stay.Goes : _sweepByHand.TryGetValue(p.Key, out bool by) ? by : p.Why == Sweep.Stay.Goes);

    private void TickSweep(Sweep.Program p)
    {
        if (_sweeping || p.Why == Sweep.Stay.Admin) return;
        if (SweepOnlyThese)
        {
            // here a tick is the list itself: it is kept
            var name = p.Folders ? "explorer" : p.Exe;
            if (p.Why == Sweep.Stay.Goes) _settings.SweepOnly.RemoveAll(e => AppList.Matches(e, name, p.Path));
            else _settings.SweepOnly.Add(name);
            _settings.Save();
            p.Why = p.Why == Sweep.Stay.Goes ? Sweep.Stay.NotChosen : Sweep.Stay.Goes;
        }
        else _sweepByHand[p.Key] = !SweepTicked(p);
        SweepChanged();
    }

    /// <summary>Never to be closed from now on, or no longer so.</summary>
    private void KeepFromSweep(Sweep.Program p)
    {
        var name = p.Folders ? "explorer" : p.Exe;
        if (_settings.SweepNever.RemoveAll(e => AppList.Matches(e, name, p.Path)) == 0) _settings.SweepNever.Add(name);
        _settings.Save();
        _sweepByHand.Remove(p.Key);
        SweepRulesChanged();
    }

    /// <summary>A rule was changed: judged again at once, looked at again soon.</summary>
    private void SweepRulesChanged()
    {
        if (_sweeping) return;
        _sweepAt = 0;
        SweepChanged();
        _ = Again();
        async Task Again() { await LookAtPrograms(); SweepChanged(); }
    }

    private void SweepChanged()
    {
        _sweepTurn++;
        TickWidgets();
        if (HomePage.IsVisible) TickHome();
    }

    private static string SweepWhy(Sweep.Stay why) => why switch
    {
        Sweep.Stay.Admin => L.T("нужны права администратора"), Sweep.Stay.Never => L.T("в исключениях"), Sweep.Stay.Open => L.T("открыта"), Sweep.Stay.Front => L.T("в ней вы работали"),
        Sweep.Stay.Game => L.T("игра"), Sweep.Stay.Heard => L.T("сейчас звучит"), Sweep.Stay.Loading => L.T("скачивает файл"), Sweep.Stay.Shop => L.T("лаунчер игр"),
        Sweep.Stay.Device => L.T("программа устройства"), Sweep.Stay.Net => L.T("VPN или удалённый доступ"), Sweep.Stay.Guard => L.T("защита"), Sweep.Stay.Busy => L.T("занята делом"),
        Sweep.Stay.Small => L.T("почти ничего не берёт"), _ => "",
    };

    // ================================================================ it is done

    /// <summary>The button, the circle, the key: the list first, or at once.</summary>
    private void PressSweep()
    {
        if (_settings.SweepAsk) OpenHomePart("sweep"); else _ = SweepAtOnce(tell: true);
    }

    private async Task SweepAtOnce(bool tell)
    {
        if (_sweeping) return;
        for (int i = 0; _sweepLooking && i < 40; i++) await Task.Delay(50);
        _sweepByHand.Clear();
        // looked at twice, unless it was looked at a while ago: only so it is seen who has work in hand
        if (!SweepPretends && !SweepScan.CanCompare) { await LookAtPrograms(ears: false); await Task.Delay(450); }
        await LookAtPrograms();
        var chosen = _sweepNow.FindAll(SweepTicked);
        if (chosen.Count > 0) await SweepGo(chosen, _settings.SweepForce);
        else _sweepDone = null;
        if (!tell || _shutDown) return;
        var left = _sweepNow.Where(p => _sweepEnds.GetValueOrDefault(p.Key) is SweepCloser.End.Asks or SweepCloser.End.Refuses).Select(p => p.Name).ToList();
        if (_sweepDone is { } d)
            ShowToast(SweepGlyph, SweepDoneWords(d), left.Count > 0 ? L.F("Ждут ответа: {0}", string.Join(", ", left)) : L.T("Нажмите, чтобы посмотреть или вернуть"), () => OpenHomePart("sweep"), TintText("#2FD8B4"), ms: 6000);
        else ShowToast(SweepGlyph, L.T("Закрывать нечего"), L.T("Лишних программ сейчас нет"), () => OpenHomePart("sweep"), TintText("#2FD8B4"), ms: 3000);
    }

    /// <summary>"2,8 ГБ", "610 МБ".</summary>
    private static string SweepSize(long bytes) => bytes >= 1L << 30 ? DownloadWatcher.FormatBytes(bytes) : L.F("{0} МБ", Math.Max(1, bytes >> 20));

    private static string SweepDoneWords((int Closed, int Of, long Bytes) d) =>
        L.F("Закрыто: {0}", d.Closed) + (d.Closed < d.Of ? " " + L.F("из {0}", d.Of) : "") + (d.Bytes > 0 ? " · " + L.F("освободилось {0}", SweepSize(d.Bytes)) : "");

    private async Task SweepGo(List<Sweep.Program> chosen, bool force)
    {
        if (_sweeping || chosen.Count == 0) return;
        _sweeping = true;
        _sweepDone = null;
        foreach (var p in chosen) _sweepEnds[p.Key] = null;
        SweepChanged();
        Log.Write($"sweep: {chosen.Count} to close{(force ? ", by force" : "")}");   // which ones is nobody's business but the user's
        var clock = Stopwatch.StartNew();
        int closed = 0;
        long bytes = 0;
        try
        {
            // The largest first, and not all of them at once: each wakes up to say goodbye, and what Windows had put away of it comes back
            // into memory for that. Where there is hardly any left, all together are what the computer chokes on.
            var (used, whole) = MemoryNow();
            var room = new SemaphoreSlim(_sweptForGame ? 2 : used > whole * 0.85 ? 3 : 8);
            var all = new List<Task>();
            foreach (var p in chosen.OrderByDescending(p => p.Bytes))
            {
                await room.WaitAsync();
                var one = CloseOne(p);
                all.Add(one);
                _ = Task.WhenAny(one, Task.Delay(1500)).ContinueWith(_ => room.Release(), TaskScheduler.Default);   // (one that waits for an answer doesn't keep the others)
            }
            await Task.WhenAll(all);

            async Task CloseOne(Sweep.Program p)
            {
                // each on a thread of its own: it waits for answers, and the pool's threads are needed elsewhere
                var (how, end) = await Task.Factory.StartNew<(SweepCloser.Gone?, SweepCloser.End)>(() =>
                {
#if DEBUG
                    if (_sweepTold != null) { Thread.Sleep(120); return (null, p.Name.EndsWith('?') && !force ? SweepCloser.End.Asks : SweepCloser.End.Closed); }
#endif
                    if (SweepPretends) { Thread.Sleep(400 + p.Procs.Count * 40); return (null, SweepCloser.End.Closed); }
                    var gone = SweepCloser.Remember(p);
#if DEBUG
                    var took = Stopwatch.StartNew();
                    try { return (gone, SweepCloser.Close(p, force)); }
                    finally { if (_sweepReal) Log.Write($"own:    {p.Exe}: {took.ElapsedMilliseconds} ms"); }
#else
                    return (gone, SweepCloser.Close(p, force));
#endif
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                _sweepEnds[p.Key] = end;
                if (end == SweepCloser.End.Closed)
                {
                    closed++;
                    bytes += p.Bytes;
                    _sweepByHand.Remove(p.Key);
                    if (how != null) { _sweepGone.RemoveAll(g => g.Key == how.Key); _sweepGone.Add(how); }
                }
                SweepChanged();
            }
            if (_settings.SweepUnload && !SweepPretends) await UnloadWhatStays();
        }
        catch (Exception ex) { Log.Error("sweep", ex); }
        _sweepDone = (closed, chosen.Count, bytes);
        _sweeping = false;
        Log.Write($"sweep: {closed} closed in {clock.ElapsedMilliseconds} ms, {bytes >> 20} MB; {string.Join(", ", chosen.Select(p => _sweepEnds.GetValueOrDefault(p.Key)).Where(e => e != SweepCloser.End.Closed).GroupBy(e => e).Select(g => g.Key + " " + g.Count()))}");
        await Task.Delay(700);   // what has just ended is gone from Windows' list too
        await LookAtPrograms();
        SweepChanged();
    }

    /// <summary>What isn't played, heard or worked in gives back the memory it doesn't need this moment. (One that works would take it back at once, and there is nothing to be had of a small one.)</summary>
    private Task UnloadWhatStays()
    {
        var ids = _sweepNow.Where(p => _sweepEnds.GetValueOrDefault(p.Key) != SweepCloser.End.Closed && p.Why is not (Sweep.Stay.Game or Sweep.Stay.Front or Sweep.Stay.Heard or Sweep.Stay.Busy or Sweep.Stay.Admin) && p.Load < 0.05 && p.Bytes >= Sweep.SmallBytes)
            .SelectMany(p => p.Procs).Select(x => x.Id).ToList();
        return Task.Run(() => SweepCloser.Unload(ids));
    }

    /// <summary>What was closed is started again: what had been open first, and the next one once the computer has coped with the one before.</summary>
    private async Task SweepBack()
    {
        if (_sweepGone.Count == 0 || _sweeping || _sweepReturns != null) return;
        var all = _sweepGone.OrderByDescending(g => g.WasOpen).ToList();
        _sweepGone.Clear();
        _sweepDone = null;
        int back = 0, asked = 0;
        try
        {
            foreach (var g in all)
            {
                if (_sweeping || _shutDown) break;   // a clean-up again meanwhile: the others stay closed
                _sweepReturns = (asked++, all.Count);
                SweepChanged();
                if (await Task.Run(() => SweepCloser.Reopen(g))) back++;
                for (var wait = Stopwatch.StartNew(); await SystemStats.BusyFor(250) > 0.6 && wait.ElapsedMilliseconds < 5000;) { }
            }
        }
        finally
        {
            _sweepReturns = null;
            _sweepGone.AddRange(all.Skip(asked).Where(g => _sweepGone.All(o => o.Key != g.Key)));
        }
        Log.Write($"sweep: {back} of {all.Count} started again");
        if (!_shutDown) ShowToast(SweepGlyph, L.F("Возвращено программ: {0}", back), back < asked ? L.F("Не запустились: {0}", asked - back) : null, null, TintText("#2FD8B4"));
        _sweepAt = 0;
        SweepChanged();
    }

    // ---------------------------------------------------------------- by itself, with a game

    /// <summary>…and meanwhile only what has nothing to ask goes: its question would come up over the game (<see cref="Sweep.Rules.Quietly"/>).</summary>
    private bool _sweptForGame;

    private void SweepAsGameBegins()
    {
        if (!_settings.SweepWithGame || _sweeping || IsToolRun) return;
        Log.Write("sweep: a game has begun");
        _ = Quietly();
        async Task Quietly()
        {
            _sweptForGame = _sweepBackDue = true;
            try { await SweepAtOnce(tell: false); }
            finally { _sweptForGame = false; }
        }
    }

    private bool _sweepBackDue;

    private void SweepAsGameEnds()
    {
        if (!_sweepBackDue) return;
        _sweepBackDue = false;
        if (_settings.SweepBackAfter) _ = Back();
        async Task Back()
        {
            while (_sweptForGame && !_shutDown) await Task.Delay(300);   // over before the clean-up was
            await SweepBack();
        }
    }

    // ================================================================ the widget

    /// <summary>What shows it asks for a fresh look now and then: often while the list is open, seldom for a number on a card.</summary>
    private void FeedSweep(bool list)
    {
        // (the list's second look comes soon: only that tells what each program is doing)
        if (_sweeping || _sweepLooking || _sweepAt != 0 && Environment.TickCount64 - _sweepAt < (list ? _sweepLooks < 2 ? 600 : 2500 : 20_000)) return;
        if (list) _sweepLooks++;
        _ = LookAtPrograms(list);
    }

    private Action SweepWidget(Grid body)
    {
        var accent = Acc(0x0F, 0xA2, 0x87);
        bool small = _buildSize == WidgetSize.Small, tall = _buildShape is WidgetSize.Tall or WidgetSize.Large or WidgetSize.Grand;
        var amount = W("", small ? 25 : 32, FontWeights.Light, null, big: true);
        var said = W("", 11.5, FontWeights.SemiBold, Dim);
        said.TextWrapping = TextWrapping.Wrap;
        said.MaxHeight = 32;
        var broom = Glyph(SweepGlyph, small ? 17 : 23, Brushes.White);
        var key = WKey(broom, accent, null, PressSweep, small ? 40 : 56, small ? 40 : 56, name: L.T("Очистить фон"));
        var back = Pill(L.T("Вернуть закрытое"), () => _ = SweepBack(), null, double.NaN, 26);
        back.Padding = new Thickness(11, 0, 11, 0);
        back.HorizontalAlignment = HorizontalAlignment.Left;
        back.Margin = new Thickness(0, 7, 0, 0);
        back.Visibility = Visibility.Collapsed;
        if (small)
        {
            key.HorizontalAlignment = HorizontalAlignment.Right; key.VerticalAlignment = VerticalAlignment.Top;
            var icon = Caption(SweepGlyph, L.T("Фон"), Acc(0x2F, 0xD8, 0xB4));
            body.Children.Add(icon);
            body.Children.Add(key);
            body.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Children = { amount, said } });
        }
        else
        {
            key.VerticalAlignment = tall ? VerticalAlignment.Bottom : VerticalAlignment.Center;
            key.HorizontalAlignment = HorizontalAlignment.Right;
            body.Children.Add(Caption(SweepGlyph, L.T("Очистка фона"), Acc(0x2F, 0xD8, 0xB4)));
            body.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, tall ? 0 : 66, tall ? 66 : 0), Children = { amount, said, back } });
            body.Children.Add(key);
        }
        string last = "-";
        return () =>
        {
            FeedSweep(false);
            var goes = _sweepNow.FindAll(SweepTicked);
            var now = $"{_sweeping}|{_sweepAt == 0 && _sweepNow.Count == 0}|{goes.Count}|{goes.Sum(p => p.Bytes) >> 24}|{_sweepGone.Count}|{_sweepEnds.Values.Count(e => e != null)}|{_sweepReturns}";
            if (now == last) return;
            last = now;
            amount.Text = _sweeping ? "…" : _sweepAt == 0 && _sweepNow.Count == 0 ? "…" : goes.Count == 0 ? L.T("Чисто") : SweepSize(goes.Sum(p => p.Bytes));
            said.Text = _sweeping ? L.T("закрываю…") : _sweepReturns is { } r ? L.F("возвращаю… {0} из {1}", r.Done + 1, r.Of) : goes.Count == 0 ? L.T("лишнего сейчас нет") : small ? L.F("программ: {0}", goes.Count) : L.F("можно освободить, программ: {0}", goes.Count);
            back.Visibility = _sweepGone.Count > 0 && !_sweeping ? Visibility.Visible : Visibility.Collapsed;
        };
    }

    // ================================================================ opened: the list

    /// <summary>A choice on a card, in the card's own colours.</summary>
    private Border WChip(string label, bool on, Brush accent, Action press, double size = 12.5)
    {
        var word = new TextBlock { Text = label, FontSize = size, FontWeight = FontWeights.SemiBold };
        if (on) word.Foreground = Brushes.White; else word.SetResourceReference(TextBlock.ForegroundProperty, "WFg");
        var chip = new Border { CornerRadius = new CornerRadius(size + 1), Padding = new Thickness(size, size * 0.36, size, size * 0.44), Margin = new Thickness(0, 0, 6, 5), Cursor = Cursors.Hand, Child = word };
        if (on) chip.Background = accent; else chip.SetResourceReference(Border.BackgroundProperty, "WFill");
        System.Windows.Automation.AutomationProperties.SetName(chip, label);
        chip.MouseLeftButtonDown += (_, e) => e.Handled = true;
        chip.MouseLeftButtonUp += (_, e) => { e.Handled = true; press(); };
        return chip;
    }

    private Action SweepOpened(Grid body)
    {
        var accent = Acc(0x0F, 0xA2, 0x87);
        _sweepByHand.Clear();
        _sweepLooks = SweepScan.CanCompare ? 1 : 0;
        if (!_sweeping) { _sweepAt = 0; _sweepDone = null; }

        var memory = W("", 12, FontWeights.SemiBold, Dim);
        var (track, fill) = Bar(5, accent);
        var gear = WKey(Glyph("\uE713", 12, Dim), Brushes.Transparent, null, () => OpenSettingsAt(SweepHost), 26, 26, name: L.T("Настройки очистки"));
        var top = new DockPanel { Margin = new Thickness(0, -4, 0, 8) };
        DockPanel.SetDock(gear, Dock.Right); DockPanel.SetDock(memory, Dock.Left);
        track.Margin = new Thickness(12, 1, 12, 0); track.VerticalAlignment = VerticalAlignment.Center; memory.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(gear); top.Children.Add(memory); top.Children.Add(track);

        var modes = new WrapPanel();
        var keeps = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
        var list = new StackPanel();
        var scroll = new ClipScroll { Child = list, Margin = new Thickness(-6, 6, -6, 0), VerticalAlignment = VerticalAlignment.Top };
        var foot = new DockPanel { Height = 34, Margin = new Thickness(0, 10, 0, 0) };
        var root = new Grid();
        foreach (var h in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) root.RowDefinitions.Add(new RowDefinition { Height = h });
        Grid.SetRow(modes, 1); Grid.SetRow(keeps, 2); Grid.SetRow(scroll, 3); Grid.SetRow(foot, 4);
        foreach (UIElement e in new UIElement[] { top, modes, keeps, scroll, foot }) root.Children.Add(e);
        body.Children.Add(root);

        void Chips()
        {
            modes.Children.Clear();
            keeps.Children.Clear();
            foreach (var (id, name) in SweepModes) modes.Children.Add(WChip(name, _settings.SweepMode == id, accent, () => { if (_settings.SweepMode == id) return; _settings.SweepMode = id; _settings.Save(); _sweepByHand.Clear(); scroll.ScrollTo(0, now: true); SweepRulesChanged(); }));
            keeps.Visibility = SweepOnlyThese ? Visibility.Collapsed : Visibility.Visible;
            if (SweepOnlyThese) return;
            var say = W(L.T("Не трогать:"), 11.5, null, Dim);
            say.Margin = new Thickness(0, 4, 8, 0);
            keeps.Children.Add(say);
            foreach (var (name, about, get, set) in SweepKeeps)
            {
                var chip = WChip(name, get(), Solid(0x5E, 0x6A, 0x82), () => { set(!get()); _settings.Save(); _sweepByHand.Clear(); SweepRulesChanged(); }, 11);
                chip.ToolTip = about;
                keeps.Children.Add(chip);
            }
        }

        var rows = new Dictionary<string, (Border Row, Action<Sweep.Program> Show)>();
        string laid = "", chips = "", footed = "";
        List<string> order = [];

        void Rows()
        {
            // in the order they were first seen: a list that jumps under the cursor can't be ticked
            foreach (var p in _sweepNow.OrderByDescending(p => p.Bytes)) if (!order.Contains(p.Key)) order.Add(p.Key);
            var goes = _sweepNow.Where(p => p.Why == Sweep.Stay.Goes && !SweepOnlyThese).OrderBy(p => order.IndexOf(p.Key)).ToList();
            var stays = _sweepNow.Where(p => p.Why != Sweep.Stay.Goes || SweepOnlyThese).OrderBy(p => p.Why == Sweep.Stay.Admin).ThenBy(p => order.IndexOf(p.Key)).ToList();
            var now = _settings.SweepMode + "|" + string.Join("|", goes.Select(p => p.Key)) + "||" + string.Join("|", stays.Select(p => p.Key)) + (_sweepAt == 0);
            if (now != laid)
            {
                laid = now;
                list.Children.Clear();
                foreach (var key in rows.Keys.Where(k => _sweepNow.All(p => p.Key != k)).ToList()) rows.Remove(key);
                if (_sweepNow.Count == 0) list.Children.Add(Quiet(_sweepAt == 0 ? L.T("Смотрю, что запущено…") : L.T("Лишних программ сейчас нет")));
                void Head(string words) { var h = W(words, 11.5, FontWeights.SemiBold, Dim); h.Margin = new Thickness(6, list.Children.Count > 0 ? 9 : 0, 0, 3); list.Children.Add(h); }
                if (SweepOnlyThese && _sweepNow.Count > 0) Head(L.T("Отметьте, что закрывать: остров это запомнит"));
                foreach (var p in goes) list.Children.Add(RowOf(p));
                if (stays.Count > 0 && !SweepOnlyThese) Head(goes.Count > 0 ? L.T("Останутся. Отметьте, если закрыть и это") : L.T("По вашим правилам всё остаётся. Отметьте, что закрыть"));
                foreach (var p in stays) list.Children.Add(RowOf(p));
            }
            foreach (var p in _sweepNow) if (rows.TryGetValue(p.Key, out var row)) row.Show(p);
        }

        TextBlock Quiet(string words) { var t = W(words, 13, null, Dim); t.Margin = new Thickness(6, 4, 0, 0); t.TextWrapping = TextWrapping.Wrap; return t; }
        Border RowOf(Sweep.Program p) { if (!rows.TryGetValue(p.Key, out var r)) rows[p.Key] = r = SweepRow(p, accent); return r.Row; }

        void Foot()
        {
            var goes = _sweepNow.FindAll(SweepTicked);
            var now = $"{_sweeping}|{_sweepEnds.Values.Count(e => e != null)}|{goes.Count}|{goes.Sum(p => p.Bytes) >> 23}|{_sweepGone.Count}|{_sweepDone}|{_sweepReturns}";
            if (now == footed) return;
            footed = now;
            foot.Children.Clear();
            var words = W("", 12.5, FontWeights.SemiBold);
            words.VerticalAlignment = VerticalAlignment.Center;
            if (_sweeping) words.Text = L.F("Закрываю… {0} из {1}", _sweepEnds.Values.Count(e => e != null), _sweepEnds.Count);
            else if (_sweepReturns is { } r) words.Text = L.F("Возвращаю… {0} из {1}", r.Done + 1, r.Of);
            else
            {
                if (goes.Count > 0)
                {
                    var go = WKey(W(L.F("Закрыть {0}", goes.Count), 13, FontWeights.SemiBold, Brushes.White), accent, null, () => _ = SweepGo(_sweepNow.FindAll(SweepTicked), _settings.SweepForce), double.NaN, 34, name: L.T("Закрыть отмеченное"));
                    go.Padding = new Thickness(18, 0, 18, 0);
                    DockPanel.SetDock(go, Dock.Right);
                    foot.Children.Add(go);
                }
                if (_sweepGone.Count > 0)
                {
                    var back = Pill(L.F("Вернуть закрытое ({0})", _sweepGone.Count), () => _ = SweepBack(), null, double.NaN, 34);
                    back.Padding = new Thickness(14, 0, 14, 0); back.Margin = new Thickness(0, 0, 8, 0);
                    DockPanel.SetDock(back, Dock.Right);
                    foot.Children.Add(back);
                }
                words.Text = _sweepDone is { } d ? SweepDoneWords(d) : goes.Count == 0 ? "" : L.F("Освободится около {0}", SweepSize(goes.Sum(p => p.Bytes)));
            }
            foot.Children.Add(words);
        }

        int turn = -1;
        return () =>
        {
            FeedSweep(true);
            var (used, whole) = MemoryNow();
            memory.Text = L.F("Память: занято {0} из {1}", DownloadWatcher.FormatBytes(used), DownloadWatcher.FormatBytes(whole));
            if (track.ActualWidth > 0 && whole > 0) fill.Width = track.ActualWidth * Math.Clamp(used / (double)whole, 0, 1);
            var chosen = _settings.SweepMode + string.Join("", SweepKeeps.Select(k => k.Get()));
            if (chosen != chips) { chips = chosen; Chips(); }
            if (turn == _sweepTurn) return;
            turn = _sweepTurn;
            Rows();
            Foot();
        };
    }

    private static (string Id, string Name)[] SweepModes => [("all", L.T("Всё лишнее")), ("back", L.T("Только фон")), ("only", L.T("Только выбранные"))];

    /// <summary>What stays by its kind: a short name, what it is, the setting.</summary>
    private (string Name, string About, Func<bool> Get, Action<bool> Set)[] SweepKeeps =>
    [
        (L.T("Музыка и звонки"), L.T("Не трогать то, что сейчас звучит: музыку, видео, звонок"), () => _settings.SweepKeepHeard, v => _settings.SweepKeepHeard = v),
        (L.T("Занятые делом"), L.T("Не трогать то, что сейчас работает: пишет на диск, сжимает, кодирует, записывает, устанавливает"), () => _settings.SweepKeepBusy, v => _settings.SweepKeepBusy = v),
        (L.T("Лаунчеры"), L.T("Не трогать лаунчеры игр: Steam, Epic, Battle.net, Riot и другие"), () => _settings.SweepKeepShops, v => _settings.SweepKeepShops = v),
        (L.T("Устройства"), L.T("Не трогать программы мыши, клавиатуры, звука, видеокарты и панели задач"), () => _settings.SweepKeepDevices, v => _settings.SweepKeepDevices = v),
        (L.T("VPN"), L.T("Не трогать VPN, удалённый доступ и виртуальные машины"), () => _settings.SweepKeepNets, v => _settings.SweepKeepNets = v),
        (L.T("Мелочь"), L.T("Не трогать то, что почти ничего не берёт (меньше 40 МБ и без нагрузки), и окна папок: места не прибавится, а пропажу заметите"), () => _settings.SweepKeepSmall, v => _settings.SweepKeepSmall = v),
        (L.T("Активное окно"), L.T("Не трогать программу, в которой вы работали последней"), () => _settings.SweepKeepFront, v => _settings.SweepKeepFront = v),
    ];

    /// <summary>One program: its box, its icon, what it is and what it takes; on hover "never close it".</summary>
    private (Border Row, Action<Sweep.Program> Show) SweepRow(Sweep.Program first, Brush accent)
    {
        var now = first;
        var tick = Glyph("\uE73E", 9.5, Brushes.White);
        tick.HorizontalAlignment = HorizontalAlignment.Center;
        var box = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1.6), BorderBrush = accent, Child = tick, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        var sign = Glyph(first.Folders ? "\uE8B7" : "\uE756", 15, Dim);   // till its own icon is there, or if it has none
        sign.HorizontalAlignment = HorizontalAlignment.Center;
        var icon = new Grid { Width = 20, Height = 20, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, Children = { sign } };
        if (!first.Folders && !SweepPretends && System.IO.File.Exists(first.Path)) _ = Fetch();
        async Task Fetch()
        {
            try
            {
                if (await ShellIcons.GetAsync(first.Path, 32) is not { } own) return;
                var picture = new Image { Stretch = Stretch.Uniform, Source = own };
                RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
                icon.Children.Clear();
                icon.Children.Add(picture);
            }
            catch (Exception ex) { Log.Error("sweep: icon", ex); }
        }
        var name = W(first.Name, 13.5); name.VerticalAlignment = VerticalAlignment.Center;
        var about = W("", 11.5, null, Dim); about.VerticalAlignment = VerticalAlignment.Center; about.Margin = new Thickness(8, 1, 0, 0);
        var takes = W("", 12, null, Dim); takes.VerticalAlignment = VerticalAlignment.Center; takes.Margin = new Thickness(10, 0, 4, 0);
        var keys = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        var never = WKey(Glyph("\uE72E", 11, Dim), Brushes.Transparent, null, () => KeepFromSweep(now), 26, 24, name: L.T("Никогда не закрывать"));
        keys.Children.Add(never);
        var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { takes, keys } };
        var words = new DockPanel { LastChildFill = false, Children = { name, about } };
        var row = new DockPanel();
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(box); row.Children.Add(icon); row.Children.Add(right); row.Children.Add(words);
        var line = new Border { Child = row, Background = Brushes.Transparent, CornerRadius = new CornerRadius(10), Padding = new Thickness(6, 3, 4, 3), MinHeight = 32, Cursor = Cursors.Hand };
        System.Windows.Automation.AutomationProperties.SetName(line, first.Name);
        line.MouseEnter += (_, _) => { line.SetResourceReference(Border.BackgroundProperty, "WFill"); if (!_sweeping && now.Why != Sweep.Stay.Admin) keys.Visibility = Visibility.Visible; };
        line.MouseLeave += (_, _) => { line.Background = Brushes.Transparent; keys.Visibility = Visibility.Collapsed; };
        line.MouseLeftButtonDown += (_, e) => e.Handled = true;
        line.MouseLeftButtonUp += (_, e) => { e.Handled = true; TickSweep(now); };

        StackPanel? asks = null;
        void Show(Sweep.Program p)
        {
            now = p;
            bool on = SweepTicked(p), admin = p.Why == Sweep.Stay.Admin, closing = _sweepEnds.TryGetValue(p.Key, out var end);
            box.Background = on ? accent : Brushes.Transparent;
            tick.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            box.Opacity = admin ? 0.35 : 1;
            line.Cursor = admin ? null : Cursors.Hand;
            string what = closing && _sweeping && end == null ? L.T("закрываю…") : closing ? end switch
            {
                SweepCloser.End.Closed => L.T("закрыта"), SweepCloser.End.Asks => L.T("ждёт ответа"), SweepCloser.End.Refuses => L.T("просит подождать"), SweepCloser.End.Failed => L.T("не закрылась"), _ => "",
            } : SweepWhy(p.Why);
            if (what.Length == 0) what = p.Folders ? L.F("окон: {0}", p.Windows.Count) : p.Open ? p.Procs.Count > 1 ? L.F("процессов: {0}", p.Procs.Count) : "" : p.Procs.Count > 1 ? L.F("в фоне, процессов: {0}", p.Procs.Count) : L.T("в фоне");
            if (about.Text != what) about.Text = what;
            if (closing && end is SweepCloser.End.Asks or SweepCloser.End.Refuses) about.SetResourceReference(TextBlock.ForegroundProperty, "Warm"); else about.SetResourceReference(TextBlock.ForegroundProperty, "WDim");
            double load = Math.Min(100, p.Load / Environment.ProcessorCount * 100);
            var size = p.Folders ? "" : (load >= 1.5 ? $"{load:0}%  ·  " : "") + SweepSize(p.Bytes);
            if (takes.Text != size) takes.Text = size;
            name.Opacity = closing && end == SweepCloser.End.Closed ? 0.45 : 1;
            never.ToolTip = p.Why == Sweep.Stay.Never ? L.T("Убрать из исключений") : L.T("Никогда не закрывать");
            line.ToolTip = p.Folders ? null : p.Name + "\n" + p.Path;

            bool waits = closing && !_sweeping && end is SweepCloser.End.Asks or SweepCloser.End.Refuses or SweepCloser.End.Failed;
            if (waits && asks == null)
            {
                asks = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (p.Open) asks.Children.Add(Small(L.T("Показать"), () => { SweepCloser.Show(now); _pinnedOpen = false; SetMode(Mode.Compact); }));
                asks.Children.Add(Small(L.T("Закрыть силой"), () => _ = SweepGo([now], force: true)));
                right.Children.Insert(0, asks);
            }
            if (asks != null) asks.Visibility = waits ? Visibility.Visible : Visibility.Collapsed;
        }
        Button Small(string text, Action act) { var b = Pill(text, act, null, double.NaN, 24); b.Padding = new Thickness(10, 0, 10, 0); b.Margin = new Thickness(6, 0, 0, 0); return b; }
        Show(first);
        return (line, Show);
    }

    private (long Used, long Whole) MemoryNow()
    {
        if (SweepPretends) return (7_100_000_000, 8_589_934_592);
        return SystemStats.Memory();
    }
}
