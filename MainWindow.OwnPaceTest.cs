#if DEBUG   // our own check: not in the release build
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; pace": the speed, the bounce and the capsule's rate do what they say, and pages come through any haste whole.</summary>
public partial class MainWindow
{
    /// <summary>"beat": how often the capsule is drawn at each of its rates, and what the island's thread does meanwhile.</summary>
    private async Task OwnBeatAsync(Action<string, bool> check)
    {
        _settings.LiteGraphics = false;
        SetMode(Mode.Compact);
        await Task.Delay(1500);
        // the capsule's rate: how often the character on it is drawn, calm and with a live background
        foreach (var backdrop in new[] { "none", "flow" })
        {
            _settings.Backdrop = backdrop; ApplyScene();
            var drawn = new Dictionary<int, double>();
            foreach (int rate in new[] { 0, 30, 60 })
            {
                _settings.CapsuleFps = rate; Character.CalmRate = CalmRate;
                await Task.Delay(1500);
                ResetCosts();
                int from = Character.Drawn; var clock = Stopwatch.StartNew();
                long frames = _islandFrames;
                await Task.Delay(3000);
                drawn[rate] = (Character.Drawn - from) / clock.Elapsed.TotalSeconds;
                Log.Write($"own: at {rate}: the island's thread: " + TopCosts(_costs, Stopwatch.GetTimestamp() - _costsFrom, 0).Replace(Environment.NewLine, " | ") + $" | frames of the island {_islandFrames - frames}");
            }
            check($"the character on the capsule ({Character.Mood}), {(backdrop == "none" ? "nothing behind it" : "a live background behind it")}: {drawn[0]:0} times a second usually, {drawn[30]:0} at 30, {drawn[60]:0} at 60", drawn[0] is > 3.5 and < 18 && drawn[30] is > 18 and < 34 && (drawn[60] > drawn[30] * 1.25 || drawn[60] > 20 && System.Windows.Media.RenderCapability.Tier >> 16 == 0));   // (without a graphics card it draws as often as it can)
        }
        _settings.Backdrop = ""; _settings.CapsuleFps = 0; Character.CalmRate = CalmRate; ApplyScene();
        await Task.Delay(300);
        check("back at the usual rate the finer beat is off", !_beating);
    }

    private async Task OwnPaceAsync(string folder, Action<string, bool> check)
    {
        _settings.LiteGraphics = false;
        Services.Motion.TestSystemReduced = false;   // a server's Windows asks for no motion
        ApplyGlass();
        _pinnedOpen = true;
        TabHome.IsChecked = true;
        SetMode(Mode.Compact);
        await Task.Delay(1500);

        async Task<(double Ms, double Past)> Open()
        {
            var clock = Stopwatch.StartNew();
            double goal = 0, past = 0;
            Expand();
            goal = _h.Target;
            await Task.Delay(20);
            while (!(_w.IsSettled && _h.IsSettled) && clock.ElapsedMilliseconds < 5000) { past = Math.Max(past, _h.Value - _h.Target); await Task.Delay(8); }
            double ms = clock.Elapsed.TotalMilliseconds;
            await Task.Delay(200);
            SetMode(Mode.Compact);
            await Task.Delay((int)Math.Max(1200, ms + 300));
            return (ms, past);
        }
        await Open();
        var times = new Dictionary<int, double>();
        foreach (int speed in new[] { 50, 100, 250 })
        {
            _settings.AnimationSpeed = speed; ApplyMotionLevel();
            times[speed] = (await Open()).Ms;
        }
        _settings.AnimationSpeed = 100;
        check($"it opens in {times[50]:0} ms at half speed, {times[100]:0} at the usual, {times[250]:0} at 2.5×", times[50] > times[100] * 1.45 && times[250] < times[100] * 0.68);
        var level = _settings.MotionLevel;
        _settings.MotionLevel = "full";   // (nothing swings as the program comes)
        ApplyMotionLevel();
        double full = (await Open()).Past;
        _settings.AnimationBounce = 40; ApplyMotionLevel();
        double some = (await Open()).Past;
        _settings.AnimationBounce = 0; ApplyMotionLevel();
        double none = (await Open()).Past;
        _settings.AnimationBounce = 100; ApplyMotionLevel();
        check($"it swings {full:0.0} px past its height as made, {some:0.0} at 40 %, {none:0.0} without bounce", full > some && some > none && none < 1);
        _settings.MotionLevel = "off"; ApplyMotionLevel();
        double off = (await Open()).Past;
        check($"without motion it goes straight there ({off:0.0} px past)", off < 1);
        // folded, the window is small. It grows as the island opens, and Windows has it drawn there and then, in the middle of setting out
        foreach (var how in new[] { "off", "full" })
        {
            _settings.MotionLevel = how; ApplyMotionLevel();
            SetMode(Mode.Compact);
            async Task Small() { await Task.Delay(1400); for (int i = 0; i < 20 && !_composed && Height > 600; i++) { ShrinkNow(); await Task.Delay(150); } }
            await Small();
            double small = Height;
            Expand();
            bool kept = OpenViewKept;
            await Task.Delay(50);
            bool still = OpenViewKept;
            check($"motion «{how}»: the window grows from {small:0} to {Height:0} as the island opens, and the open view stays laid out for its goal ({kept}, {still}, {ExpandedView.ActualWidth:0} wide)",
                (_composed || Height > small) && kept && still && Math.Abs(ExpandedView.ActualWidth - CurrentPage.Width) < 1);
            await Task.Delay(1500);
            SetMode(Mode.Compact);
            await Small();
            Island_MouseEnter(this, null!);
            double ready = Height;
            Expand();
            check($"motion «{how}»: under the cursor the window grows first ({ready:0}, then {Height:0})", ready == Height);
            await Task.Delay(1500);
        }
        SetMode(Mode.Compact);
        await Task.Delay(1000);
        _settings.MotionLevel = level; ApplyMotionLevel();

        await OwnBeatAsync(check);

        // haste: tabs asked for one after another before any has come
        Island.IsHitTestVisible = true;   // else nothing on it says whether it takes the mouse
        Expand();
        await Task.Delay(1200);
        var tabs = PageTabs.Where(t => t != TabChat && t != TabMusic).Append(TabSettings).ToArray();
        var rnd = new Random(5);
        string Whole()
        {
            var shown = AllPages.Where(p => p.Visibility != Visibility.Collapsed).ToList();
            var now = CurrentPage;
            return shown.Count == 1 && shown[0] == now && now.Opacity == 1 && now.IsHitTestVisible && now.CacheMode == null && _pageDue == null && now.Effect == null
                   && double.IsNaN(ExpandedView.Width) && ExpandedView.CacheMode == null && ExpandedView.IsHitTestVisible && ExpandedView.Margin == OpenMargin && Math.Abs(ExpandedView.Opacity - 1) < 0.001
                ? "" : $"{string.Join(", ", shown.Select(p => $"{p.Name} {p.Opacity:0.00} hit {p.IsHitTestVisible} kept {p.CacheMode != null}"))}; due {_pageDue?.Name}; the view {ExpandedView.Width}, kept {ExpandedView.CacheMode != null}, {ExpandedView.Opacity:0.00}, {ExpandedView.Margin}";
        }
        var wrong = new List<string>();
        for (int round = 0; round < 6; round++)
        {
            for (int i = 0; i < 12; i++) { tabs[rnd.Next(tabs.Length)].IsChecked = true; await Task.Delay(rnd.Next(5, 90)); }
            await Task.Delay(1700);
            if (Whole() is { Length: > 0 } w) wrong.Add(w);
        }
        check($"72 tabs in haste: the last one is there, whole{(wrong.Count > 0 ? ": " + string.Join(" | ", wrong.Take(2)) : "")}", wrong.Count == 0);
        // and the island opened and folded in haste, tabs in between
        wrong.Clear();
        for (int round = 0; round < 6; round++)
        {
            for (int i = 0; i < 8; i++)
            {
                if (rnd.Next(3) == 0) WarmOpenView();
                await Task.Delay(rnd.Next(5, 60));
                Expand(); await Task.Delay(rnd.Next(5, 260));
                if (rnd.Next(2) == 0) tabs[rnd.Next(tabs.Length)].IsChecked = true;
                await Task.Delay(rnd.Next(5, 120));
                SetMode(Mode.Compact); await Task.Delay(rnd.Next(5, 200));
            }
            Expand();
            await Task.Delay(1900);
            if (Whole() is { Length: > 0 } w) wrong.Add(w);
        }
        check($"48 times opened and folded in haste: open, it is whole{(wrong.Count > 0 ? ": " + string.Join(" | ", wrong.Take(2)) : "")}", wrong.Count == 0);
        SetMode(Mode.Compact);
        await Task.Delay(1500);
        check($"folded: the open view is put away ({ExpandedView.Visibility}), the capsule is there ({CompactView.Opacity:0.00})", ExpandedView.Visibility == Visibility.Collapsed && CompactView.Opacity == 1 && CompactView.Visibility == Visibility.Visible);
        WarmOpenView();
        await Task.Delay(300);
        bool warm = ExpandedView.Visibility == Visibility.Visible && ExpandedView.Opacity < 0.02 && _mode == Mode.Compact;
        await Task.Delay(5200);
        check($"drawn ahead under the cursor ({warm}), put away when nothing came of it ({ExpandedView.Visibility})", warm && ExpandedView.Visibility == Visibility.Collapsed && ExpandedView.CacheMode == null && ExpandedView.IsHitTestVisible);

        Island.IsHitTestVisible = false;

        // Settings
        TabSettings.IsChecked = true;
        Expand();
        await Task.Delay(1500);
        ShowSettingsPageOf(PaceHost);
        await Task.Delay(800);
        SettingsScroll.ScrollToVerticalOffset(SettingsScroll.VerticalOffset + PaceHost.TranslatePoint(new Point(0, -70), SettingsScroll).Y);
        await Task.Delay(500);
        Snap(folder, "pace-usual");
        // (its rows: speed, bounce, "how does it open")
        bool Row(int i) => PaceHost.Children[i].IsVisible;
        foreach (var chip in new[] { MotionFull, MotionOff })
        {
            chip.IsChecked = true;
            await Task.Delay(300);
            bool can = Row(1), speeds = Row(0) && Row(2);
            check($"motion «{chip.Content}»: how fast it opens can be chosen ({speeds}), how far it swings {(can ? "too" : "not")}", _settings.MotionLevel == (string)chip.Tag && speeds && can == (chip == MotionFull));
        }
        _settings.MotionLevel = level; ApplyMotionLevel(); RefreshMotionChoice(); MotionChosen?.Invoke();
        await Task.Delay(300);
        _capsuleLoad = 1.4; _loadRate = 60;
        foreach (var chip in Within(PaceHost).OfType<RadioButton>().Where(c => (string)c.Tag == "60")) chip.IsChecked = true;
        await Task.Delay(500);
        Snap(folder, "pace-60");
        check($"chosen in Settings: 60 ({_settings.CapsuleFps})", _settings.CapsuleFps == 60);
        foreach (var chip in Within(PaceHost).OfType<RadioButton>().Where(c => (string)c.Tag == "0")) chip.IsChecked = true;
        _capsuleLoad = -1;
        TabHome.IsChecked = true;
        await Task.Delay(900);
        Services.Motion.TestSystemReduced = null;
    }
}
#endif
