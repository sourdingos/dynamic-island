#if DEBUG   // a look at a finished download's card: not in the release build
using System.IO;
using System.Windows;
using System.Windows.Interop;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>"--run own &lt;folder&gt; files": a finished download under the capsule, its line running out, held by the pointer, clicked; several at once; under the open island.</summary>
public partial class MainWindow
{
    private async Task OwnFilesAsync(string folder, Action<string, bool> check)
    {
        var files = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "atoll-files-" + Environment.ProcessId)).FullName;
        string New(string name, int kb) { var p = Path.Combine(files, name); File.WriteAllBytes(p, new byte[kb * 1024]); return p; }
        var shown = new List<string>();
        SafeShell.TestShown = shown.Add;
        try
        {
            _settings.DownloadCard = "under"; _settings.DownloadCardSeconds = 4;
            _pinnedOpen = false; SetMode(Mode.Compact);
            await Task.Delay(1200);
            int missed = HomeMissed.Count;
            var pdf = New("Договор аренды помещения с приложениями и актом, итоговая версия.pdf", 1840);
            Downloaded(pdf);
            await Task.Delay(700);
            var card = _cards.Single();
            var isl = AlarmCardPlace();
            Rect At(SideToast c) => new(c.PointToScreen(new Point(0, 0)), c.PointToScreen(new Point(c.ActualWidth, c.ActualHeight)));
            var at = At(card);
            check($"a card under the capsule ({Of(at)} under {Of(isl)}), the island as it was ({_mode}), a notice kept on Home", card.TestState.Shown && at.Top >= isl.Bottom - 12 && at.Top < isl.Bottom + 20 && Math.Abs(at.X + at.Width / 2 - isl.X - isl.Width / 2) < 3 && _mode == Mode.Compact && HomeMissed.Count == missed + 1);
            check($"a long name keeps its end ({card.TestState.Title})", card.TestState.Title.EndsWith(".pdf") && card.TestState.Title.Length <= 34);
            double a = card.TestBar.Part ?? 0;
            await Task.Delay(700);
            double b = card.TestBar.Part ?? 0;
            check($"its line runs out ({a:0.00} -> {b:0.00})", a is > 0.6 and < 0.95 && b < a - 0.1);
            SnapScreen(folder, "files-card");
            card.TestHold(true);
            double held = card.TestBar.Part ?? 0;
            await Task.Delay(4200);
            check($"under the pointer it waits, and its line too ({held:0.00} -> {card.TestBar.Part:0.00})", card.TestState.Shown && Math.Abs(held - (card.TestBar.Part ?? 0)) < 0.01 && !card.TestBar.Running);
            card.TestHold(false);
            await Task.Delay(400);
            check($"the pointer gone, it goes on from there ({card.TestBar.Part:0.00})", card.TestBar.Running && card.TestBar.Part < held);
            card.TestClick();
            await Task.Delay(300);
            check($"a click shows the file in its folder ({string.Join(", ", shown.Select(Path.GetFileName))}), the card goes, Home's notice too", shown is [var one] && one == pdf && !card.TestState.Shown && HomeMissed.Count == missed);

            // several at once
            await Task.Delay(700);
            foreach (var (name, kb) in new[] { ("фото с дачи.jpg", 3200), ("архив.zip", 48000), ("setup.exe", 91000), ("таблица.xlsx", 24) }) { Downloaded(New(name, kb)); await Task.Delay(150); }
            await Task.Delay(700);
            var tops = _cards.Select(c => At(c)).ToList();
            check($"four at once: three cards, one under another ({string.Join(", ", _cards.Select(c => c.TestState.Title))})", _cards.Count == 3 && tops.Zip(tops.Skip(1)).All(p => p.Second.Top > p.First.Top + 30) && _cards[^1].TestState.Title == "таблица.xlsx");
            SnapScreen(folder, "files-several");
            for (int i = 0; i < 80 && _cards.Count > 0; i++) await Task.Delay(100);
            check($"their time over, they are gone ({string.Join("; ", _cards.Select(c => $"{c.TestState.Title} shown {c.TestState.Shown}, bar {c.TestBar}, over {c.IsMouseOver}, at {Of(At(c))}"))})", _cards.Count == 0 && _fileCards.Count == 3);

            // under the open island, and a light one
            TabHome.IsChecked = true; _pinnedOpen = true; Expand();
            await Task.Delay(1300);
            Downloaded(pdf);
            await Task.Delay(800);
            check($"the island open: the card is under it, the island stays ({_mode})", _mode == Mode.Expanded && _cards.Count >= 1 && At(_cards[0]).Top > AlarmCardPlace().Bottom - 14 || SideToast.ScreenOf(AlarmCardPlace()).Height < 700);
            SnapScreen(folder, "files-open");
            _cards[0].Hide(animate: false);
            _pinnedOpen = false; SetMode(Mode.Compact);
            await Task.Delay(1000);

            // the other choices
            _settings.DownloadCard = "none"; Downloaded(pdf); await Task.Delay(400);
            check("not shown: only Home's notice", _cards.Count == 0 && _mode == Mode.Compact && HomeMissed.Count > missed);
            _settings.DownloadCard = "on"; Downloaded(pdf); await Task.Delay(900);
            check($"on the island itself, as it was before ({_mode})", _mode == Mode.Toast && _cards.Count == 0);
            await Task.Delay(1200);
            _settings.DownloadCard = "under";
            _fullscreenFront = true; Downloaded(pdf);
            check("over a film or a game: nothing on the screen", _cards.Count == 0);
            _fullscreenFront = false;

            TabSettings.IsChecked = true; _pinnedOpen = true; Expand();
            await Task.Delay(700);
            ShowSettingsPageOf(SignalsHost);
            await Task.Delay(500);
            (SignalsHost.Children[^1] as FrameworkElement)!.BringIntoView();
            await Task.Delay(600);
            Snap(folder, "files-settings");
        }
        finally
        {
            SafeShell.TestShown = null;
            _settings.DownloadCardSeconds = 8;
            HomeMissed.Clear();
            Directory.Delete(files, true);
        }
    }

    /// <summary>The top of the screen as it is seen.</summary>
    private static void SnapScreen(string folder, string name)
    {
        using var bmp = Grab(420);
        bmp.Save(Path.Combine(folder, name + ".png"));
    }
}
#endif
