using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Own: covers for games that came without one. A game that is seen (on the shelf, in a widget) is looked after once: its icon is
/// found in its folder, its cover by <see cref="GameCovers"/>, one game after another; and in its card the player can look for
/// another cover, by any name.
/// </summary>
public partial class MainWindow
{
    private GameCovers? _gameCovers;
    private GameCovers CoverFinder => _gameCovers ??= new GameCovers();
    /// <summary>A test run asks nobody, unless it has brought an internet of its own.</summary>
    private bool NoCoverFinder => App.TestRun && _gameCovers == null;

    private readonly Queue<Game> _coverless = new();
    /// <summary>Looked after already since the start.</summary>
    private readonly HashSet<string> _coversDone = [];
    private bool _findingCovers;
    private DateTime _coversShown;
    /// <summary>What the search in the settings goes through: done, of how many, found.</summary>
    private (int Done, int Of, int Found) _coversGo;

    private void AskGameCover(Game g)
    {
        if (NoCoverFinder || !_coversDone.Add(g.Id)) return;
        _coverless.Enqueue(g);
        if (!_findingCovers) _ = FindCovers();
    }

    /// <summary>All games without a cover, those too that were not found the last time.</summary>
    private void AskAllCovers()
    {
        if (NoCoverFinder) return;
        foreach (var g in Games.Games.Where(g => !g.Ignored && g.Cover.Length == 0)) { g.CoverAsked = null; if (!_coverless.Contains(g)) _coverless.Enqueue(g); _coversDone.Add(g.Id); }
        _coversGo = (0, _coverless.Count, 0);
        if (!_findingCovers) _ = FindCovers();
    }

    private async Task FindCovers()
    {
        _findingCovers = true;
        try
        {
            while (_coverless.TryDequeue(out var g))
            {
                try { if (await FindCover(g)) { _coversGo.Found++; ShowCovers(); } }
                catch (Exception ex) { Log.Write("covers: " + ex.GetType().Name + ": " + ex.Message); }
                _coversGo.Done++;
                CoversMoved?.Invoke();
            }
        }
        finally { _findingCovers = false; }
        Games.Save();
        ShowCovers(last: true);
        CoversMoved?.Invoke();
    }

    /// <summary>The page that tells how the search goes.</summary>
    private Action? CoversMoved;

    /// <returns>is there anything new to be seen</returns>
    private async Task<bool> FindCover(Game g)
    {
        if (g.Cover.Length > 0)
        {
            string had = g.Cover;
            if (await Task.Run(() => File.Exists(had))) return false;
            g.Cover = "";   // the shop has tidied its pictures away
            g.CoverAsked = null;
        }
        bool fresh = false;
        if (g.Icon.Length == 0 || !File.Exists(g.Icon))
        {
            var icon = await Task.Run(() => GameFinder.IconFile(g));
            fresh = icon != g.Icon;
            g.Icon = icon;
        }
        if (g.CoverAsked is { } asked && DateTime.Now - asked < TimeSpan.FromDays(14)) return fresh;
        if (g.Shop == "steam" && await Task.Run(() => SteamFiles.Root() is { } root ? SteamFiles.Cover(root, g.ShopId) : null) is { Length: > 0 } own) g.Cover = own;
        else if (await CoverFinder.FirstAsync(g, _settings.GameCoversOnline, CancellationToken.None) is { } bytes) await TakeCover(g, bytes);
        // nobody has answered (no internet): it is asked again the next time
        if (_settings.GameCoversOnline && (g.Cover.Length > 0 || CoverFinder.Silent.Count < 3)) g.CoverAsked = DateTime.Now;
        Games.Changed();
        if (!App.TestRun) await Task.Delay(350);   // no more than a few questions a second
        return fresh || g.Cover.Length > 0;
    }

    /// <summary>This picture is the game's cover now (a banner or a logo is made into one).</summary>
    private static async Task<bool> TakeCover(Game g, byte[] bytes)
    {
        if (await CoverArt.UprightAsync(bytes) is not { } ready || CoverArt.Keep(g.Id, ready) is not { Length: > 0 } file) return false;
        g.Cover = file;
        return true;
    }

    /// <summary>The shelf shows what has come: not for each game, that would make it flicker. (The widgets see to it themselves.)</summary>
    private void ShowCovers(bool last = false)
    {
        if (!last && DateTime.Now - _coversShown < TimeSpan.FromSeconds(1.5) || !FunPage.IsVisible || !GamesOpen || _mode != Mode.Expanded) return;
        _coversShown = DateTime.Now;
        if (_funView.Length == 0) { RefreshFunHead(); FillShelf(sameOrder: true); }
    }

    // ================================================================ chosen by the player

    /// <summary>In a game's card: pictures found by its name, or by another one, to choose from.</summary>
    private Border CoverChoice(Game g)
    {
        var name = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 32, MaxLength = 90, Text = g.Name };
        var find = new Button { Style = (Style)FindResource("ToolChip"), Content = L.T("Найти"), Margin = new Thickness(8, 0, 0, 0), Focusable = false };
        var said = SettingsHint("");
        var rows = new WrapPanel { Margin = new Thickness(0, 8, -8, 0) };
        CancellationTokenSource? asked = null;
        async void Look()
        {
            asked?.Cancel();
            var stop = asked = new CancellationTokenSource();
            var words = name.Text.Trim();
            if (words.Length == 0 || NoCoverFinder) return;
            said.Text = L.T("Ищу в Steam, GOG и Википедии…");
            rows.Children.Clear();
            Remeasure();
            List<GameCovers.Offer> offers;
            try { offers = await CoverFinder.AllAsync(g, words, stop.Token); }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { Log.Write("covers: " + ex.GetType().Name + ": " + ex.Message); offers = []; }
            var silent = CoverFinder.Silent.ToList();
            int shown = 0;
            foreach (var o in offers)
            {
                byte[]? bytes = null;
                foreach (var p in o.Pictures) { try { bytes = await CoverFinder.PictureAsync(p, stop.Token); } catch (OperationCanceledException) { return; } if (bytes is { Length: > 0 }) break; }
                if (bytes == null || await CoverArt.UprightAsync(bytes) is not { } ready || CoverArt.Decode(ready, 180) is not { } picture) continue;
                if (stop.IsCancellationRequested) return;
                shown++;
                var face = new Border { Width = 92, Height = 127, CornerRadius = new CornerRadius(10), Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill } };
                var from = new TextBlock { Style = (Style)FindResource("Muted"), Text = o.Source, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
                var one = new StackPanel { Width = 92, Margin = new Thickness(0, 0, 8, 8), Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = o.Name, Children = { face, from } };
                System.Windows.Automation.AutomationProperties.SetName(one, o.Source + ": " + o.Name);
                one.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    if (CoverArt.Keep(g.Id, ready) is not { Length: > 0 } file) return;
                    g.Cover = file;
                    Games.Changed();
                    Games.Save();
                    RenderFun();
                };
                rows.Children.Add(one);
                if (shown is 1 or 6) Remeasure();
            }
            said.Text = (shown > 0 ? L.T("Нажмите на подходящую.") : L.T("По этому названию ничего не нашлось. Попробуйте другое, например английское."))
                + (silent.Count > 0 ? " " + L.F("Не ответили: {0}.", string.Join(", ", silent)) : "");
            Remeasure();
        }
        find.Click += (_, _) => Look();
        name.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Look(); } };
        DockPanel.SetDock(find, Dock.Right);
        Look();
        return SettingsTile(L.T("ОБЛОЖКА"), new DockPanel { Children = { find, name } }, said, rows);
    }

    /// <summary>In the settings of the games: whether the open pages may be asked, and all that are missing at once.</summary>
    private Border CoversTile()
    {
        var said = SettingsHint("");
        var all = new Button { Style = (Style)FindResource("ToolChip"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0), Focusable = false };
        void Tell()
        {
            int without = Games.Games.Count(g => !g.Ignored && g.Cover.Length == 0);
            var (done, of, found) = _coversGo;
            all.Content = L.F("Найти недостающие ({0})", without);
            all.IsEnabled = !_findingCovers && without > 0;
            said.Text = _findingCovers && of > 0 ? L.F("Ищу: {0} из {1}, нашлось {2}.", Math.Min(done + 1, of), of, found)
                : of > 0 ? L.F("Нашлось {0} из {1}.", found, of) + (_gameCovers?.Silent.Count > 0 ? " " + L.F("Не ответили: {0}.", string.Join(", ", _gameCovers.Silent)) : "")
                : without == 0 ? L.T("Обложки есть у всех игр.") : L.F("Без обложки: {0}. Вместо неё стоит значок игры.", without);
        }
        all.Click += (_, _) => { AskAllCovers(); Tell(); };
        CoversMoved = () => { if (said.IsVisible) Tell(); };
        Tell();
        return SettingsTile(L.T("ОБЛОЖКИ"),
            SettingsSwitch(L.T("Искать обложки в интернете"), () => _settings.GameCoversOnline, v => _settings.GameCoversOnline = v),
            SettingsHint(L.T("Когда у игры нет обложки, остров ищет её по названию в Steam, GOG и Википедии. Туда уходит только название игры. Без этого он берёт лишь то, что хранят на компьютере Steam, Epic и Xbox.")),
            said, all);
    }
}
