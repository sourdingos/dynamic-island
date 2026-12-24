using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>Own: «Развлечения» → Игры: how much is played, the card of a game, putting games on the shelf, how they are counted.</summary>
public partial class MainWindow
{
    private const string ShopSteam = "Steam";

    private static string ShopName(string shop) => shop switch
    {
        "steam" => ShopSteam, "epic" => "Epic Games", "gog" => "GOG", "ubisoft" => "Ubisoft Connect", "ea" => "EA app", "xbox" => "Xbox", "riot" => "Riot", "battlenet" => "Battle.net", "rockstar" => "Rockstar",
        "wargaming" => "Wargaming", "hoyoplay" => "HoYoPlay", _ => "",
    };

    private OnShelf OnShelfOf(Game g)
    {
        long all = g.Total();
        bool now = _gameClock?.Now?.Game == g;
        var line = now ? L.T("играете сейчас") : all >= 60 ? PlayShort(all) + (g.Last is { } last ? " · " + AgoShort(last, DateTime.Now) : "") : g.State == "planned" ? L.T("в планах") : ShopName(g.Shop) is { Length: > 0 } shop ? shop : L.T("ещё не играли");
        AskGameCover(g);
        bool coming = g.Cover.Length == 0 && (_coverNow == g || _coverless.Contains(g)) && !(g.CoverAsked is { } asked && DateTime.Now - asked < TimeSpan.FromDays(14));
        return new(g.Id, g.Name, line, g.Cover, w => GameFaceOf(g, w), g.State, g.Loved, false, "", -1, CanStart(g) ? ("\uE768", L.T("Играть"), () => StartGame(g)) : null)
        { Start = CanStart(g) ? () => StartGame(g) : null, Mark = g.Icon, Coming = coming, Score = g.Score };
    }

    /// <summary>Under its cover or in place of it: the icon is looked for only where there is no cover.</summary>
    private FrameworkElement GameFaceOf(Game g, double width)
    {
        AskGameCover(g);
        return CoverFace(g.Name, g.Cover.Length > 0 ? "" : g.Icon.Length > 0 ? g.Icon : g.Exe, width);
    }

    // ================================================================ over the shelf: how much is played

    private UIElement GamesHead()
    {
        FreshenSteam();
        var today = DateTime.Today;
        int day = Games.On(today), week = Games.In(today, 7), month = Games.In(today, 30);
        var total = new TextBlock { Text = day < 60 ? L.T("0 мин") : DayUsage.Spell(day), FontSize = 24, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)FindResource("DisplayFont"), Margin = new Thickness(0, 1, 0, 1) };
        total.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        var left = new StackPanel
        {
            Width = 176, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Style = (Style)FindResource("Caption"), Text = L.T("Сегодня в играх") }, total,
                new TextBlock { Style = (Style)FindResource("Muted"), FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Text = !_settings.TrackGames ? L.T("Счёт времени выключен") : week < 60 ? L.T("За неделю ни одной игры") : L.F("За неделю {0}, за месяц {1}", PlayTime(week), PlayTime(month)) },
            },
        };
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(left);
        var bars = GameDays(null, 14, 44);
        bars.Margin = new Thickness(6, 0, 16, 0);
        bars.VerticalAlignment = VerticalAlignment.Center;
        bars.Cursor = Cursors.Hand;
        bars.Background = Brushes.Transparent;
        bars.MouseLeftButtonUp += (_, _) => { if (!_justDragged) GoFun(StatsView); };
        Grid.SetColumn(bars, 1);
        row.Children.Add(bars);

        // the one being played, or the last one: a click away
        var g = _gameClock?.Now?.Game ?? Games.Show("", "").FirstOrDefault(x => x.Last != null && CanStart(x));
        if (g != null)
        {
            bool now = _gameClock?.Now?.Game == g;
            var name = new TextBlock { Text = g.Name, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 128 };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            var play = new Button { Style = (Style)FindResource("PlayButton"), Content = "\uE768", Width = 34, Height = 34, FontSize = 13, ToolTip = L.T("Играть"), Margin = new Thickness(8, 0, 0, 0), Focusable = false, Visibility = now ? Visibility.Collapsed : Visibility.Visible };
            System.Windows.Automation.AutomationProperties.SetName(play, L.F("Играть: {0}", g.Name));
            play.Click += (_, _) => StartGame(g);
            var thumb = Thumb(g.Cover, GameFaceOf(g, 38), 38, 52);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), Children = { name, new TextBlock { Style = (Style)FindResource("Muted"), FontSize = 11, Text = now ? L.F("идёт {0}", DayUsage.Spell((int)_gameClock!.Now!.Seconds)) : g.Last is { } l ? AgoWords(l, DateTime.Now) : "" } } };
            var one = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent, Cursor = Cursors.Hand, Children = { thumb, words, play } };
            one.MouseLeftButtonUp += (_, _) => { if (!_justDragged) GoFun(g.Id); };
            Grid.SetColumn(one, 2);
            row.Children.Add(one);
        }
        return new Border { Style = (Style)FindResource("Tile"), Child = row };
    }

    /// <summary>A cover with rounded corners; what stands in for it is seen till its picture is read, and if there is none.</summary>
    private static Grid Thumb(string cover, FrameworkElement face, double w, double h, double round = 8)
    {
        var picture = new Image { Width = w, Height = h, Stretch = Stretch.UniformToFill };
        picture.Loaded += (_, _) => { if (picture.Source == null) CoverArt.Show(picture, cover, w); };
        return new Grid { Width = w, Height = h, Clip = new RectangleGeometry(new Rect(0, 0, w, h), round, round), Children = { face, picture } };
    }

    /// <summary>The last days as bars, today on the right: in one game or in all of them.</summary>
    private Grid GameDays(Game? only, int days, double tall)
    {
        var bars = new Grid();
        var today = DateTime.Today;
        var all = Enumerable.Range(0, days).Select(i => today.AddDays(i - days + 1)).Select(d => (Day: d, Seconds: only == null ? Games.On(d) : only.Days.GetValueOrDefault(GameShelf.KeyOf(d)))).ToList();
        int most = Math.Max(3600, all.Max(a => a.Seconds));
        for (int i = 0; i < days; i++)
        {
            bars.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var (d, seconds) = all[i];
            var bar = new Border { Height = seconds > 0 ? Math.Max(4, tall * seconds / most) : 3, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(2.5), Margin = new Thickness(2, 0, 2, 0) };
            bar.SetResourceReference(Border.BackgroundProperty, seconds > 0 ? "Accent" : "TrackBg");
            if (seconds > 0 && d != today) bar.Opacity = 0.62;
            var mark = new TextBlock { Text = d.ToString("ddd", Loc.Culture)[..1].ToUpper(Loc.Culture), FontSize = 9, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) };
            mark.SetResourceReference(TextBlock.ForegroundProperty, d == today ? "Fg" : "Fg3");
            var column = new StackPanel { Background = Brushes.Transparent, Children = { new Border { Height = tall, Child = bar }, mark }, ToolTip = d.ToString("ddd, d MMMM", Loc.Culture) + " · " + (seconds > 0 ? DayUsage.Spell(seconds) : L.T("не играли")) };
            Grid.SetColumn(column, i);
            bars.Children.Add(column);
        }
        return bars;
    }

    // ================================================================ a game's card

    private UIElement GameCard(Game g)
    {
        var now = DateTime.Now;
        void Changed() { Games.Changed(); Games.Save(); }

        // ---- the name can be put right where it stands
        var name = new TextBox { Text = g.Name, FontSize = 18, FontWeight = FontWeights.SemiBold, Background = Brushes.Transparent, BorderThickness = default, Padding = default, Margin = new Thickness(-2, 0, 0, 0), TextWrapping = TextWrapping.Wrap, MaxLength = 90, ToolTip = L.T("Название можно поправить") };
        name.SetResourceReference(ForegroundProperty, "Fg");
        name.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "Fg");
        void KeepName() { var n = name.Text.Trim(); if (n.Length > 0 && n != g.Name) { g.Name = n; Changed(); } }
        name.LostKeyboardFocus += (_, _) => KeepName();
        name.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Keyboard.ClearFocus(); } };
        _funKeep += KeepName;
        var heart = MarkButton("\uEB52", "\uEB51", "#FF5C8A", L.T("Любимая"), () => g.Loved, v => { g.Loved = v; Changed(); });
        DockPanel.SetDock(heart, Dock.Right);
        heart.VerticalAlignment = VerticalAlignment.Top;

        var facts = new List<string>();
        if (ShopName(g.Shop) is { Length: > 0 } shop) facts.Add(shop);
        facts.Add(g.Total() >= 60 ? L.F("всего {0}", PlayTime(g.Total())) : L.T("ещё не играли"));
        if (_gameClock?.Now?.Game == g) facts.Add(L.F("сейчас идёт {0}", DayUsage.Spell((int)_gameClock.Now.Seconds)));
        else if (g.Last is { } last) facts.Add(L.F("последний раз {0}", AgoWords(last, now)));
        if (g.State == "finished" && g.Finished is { } done) facts.Add(L.F("пройдена {0}", AgoWords(done, now)));

        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        if (CanStart(g))
        {
            var play = new Button { Style = (Style)FindResource("AccentPill"), Content = L.T("Играть"), Padding = new Thickness(20, 7, 20, 7), Margin = new Thickness(0, 0, 6, 0), Focusable = false };
            play.Click += (_, _) => StartGame(g);
            buttons.Children.Add(play);
        }
        if (g.Folder.Length > 0 || g.Exe.Length > 0) buttons.Children.Add(CardLink(L.T("Папка"), () => OpenGameFolder(g)));
        if (g.Shop == "steam") buttons.Children.Add(CardLink(L.T("Страница в Steam"), () => OpenPage("https://store.steampowered.com/app/" + g.ShopId)));

        var beside = new StackPanel
        {
            Children =
            {
                new DockPanel { Children = { heart, name } },
                new TextBlock { Style = (Style)FindResource("Muted"), Text = string.Join(" · ", facts), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) },
                buttons,
                StateChoice(GameShelf.States, () => g.State, s => { Games.SetState(g, s, DateTime.Now); Changed(); }),
                ScoreChoice(() => g.Score, n => { g.Score = n; Changed(); }),
                CardNote(L.T("Где остановились, что осталось сделать…"), () => g.Note, t => { g.Note = t; Changed(); }),
            },
        };

        var whole = new StackPanel();
        var cover = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        var search = CardLink(L.T("Найти обложку"), () => { });
        search.Click += (_, _) =>
        {
            if (whole.Children.OfType<Border>().FirstOrDefault(b => b.Tag as string == "cover") is { } open) { whole.Children.Remove(open); Remeasure(); return; }
            var choice = CoverChoice(g);
            choice.Tag = "cover";
            choice.Margin = new Thickness(0, 10, 0, 0);
            whole.Children.Insert(1, choice);
            Remeasure();
        };
        cover.Children.Add(search);
        cover.Children.Add(CardLink(L.T("Своя обложка…"), () => PickCover(g.Id, file => { g.Cover = file; Changed(); RenderFun(); })));
        cover.Children.Add(CardLink(L.T("Поделиться"), () => GoFun(ShareView + ":" + g.Id)));
        cover.Children.Add(CardLink(L.T("Статистика"), () => GoFun(StatsView + ":" + g.Id)));
        var top = new Border { Style = (Style)FindResource("Tile"), Child = CardFrame(g.Cover, GameFaceOf(g, 138), cover, beside) };

        // ---- its time
        var time = new StackPanel();
        int week = Games.In(now, 7, g), fortnight = Games.In(now, 14, g);
        time.Children.Add(new TextBlock { Style = (Style)FindResource("Caption"), Text = L.T("Две недели") + (fortnight >= 60 ? " · " + PlayTime(fortnight) + (week != fortnight && week >= 60 ? L.F(", из них за последние 7 дней {0}", PlayTime(week)) : "") : ""), Margin = new Thickness(0, 0, 0, 8) });
        time.Children.Add(GameDays(g, 14, 46));

        var before = new TextBox { Style = (Style)FindResource("SoftBox"), Width = 62, Height = 28, MaxLength = 6, Text = g.Before == 0 ? "" : (g.Before / 60.0).ToString("0.#", Loc.Culture), TextAlignment = TextAlignment.Center };
        void KeepBefore()
        {
            if (!double.TryParse(before.Text.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var hours)) hours = before.Text.Trim().Length == 0 ? 0 : -1;
            if (hours is < 0 or > 99999 || Math.Abs(hours - g.Before / 60.0) < 0.05) return;
            g.Before = (int)Math.Round(hours * 60);
            Changed();
        }
        before.LostKeyboardFocus += (_, _) => KeepBefore();
        _funKeep += KeepBefore;
        var beforeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        TextBlock Word(string t, Thickness m) { var w = new TextBlock { Text = t, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = m }; w.SetResourceReference(TextBlock.ForegroundProperty, "Fg2"); return w; }
        beforeRow.Children.Add(Word(g.Shop == "steam" && g.Before > 0 ? L.T("До острова и на других компьютерах, по данным Steam") : L.T("Наиграно до того, как остров начал считать"), new Thickness(0, 0, 8, 0)));
        beforeRow.Children.Add(before);
        beforeRow.Children.Add(Word(L.T("ч"), new Thickness(6, 0, 0, 0)));
        time.Children.Add(beforeRow);

        if (g.Sessions.Count > 0)
        {
            time.Children.Add(new TextBlock { Style = (Style)FindResource("Caption"), Text = L.T("Последние сеансы"), Margin = new Thickness(0, 14, 0, 4) });
            foreach (var s in g.Sessions.Take(6))
            {
                var drop = NoteTool("\uE711", L.T("Не считать этот сеанс: его время уйдёт из статистики"), () => { Games.Drop(g, s); Changed(); RenderFun(); }, 24);
                drop.FontSize = 9;
                DockPanel.SetDock(drop, Dock.Right);
                var length = Word(DayUsage.Spell(s.Seconds), new Thickness(0, 0, 8, 0));
                DockPanel.SetDock(length, Dock.Right);
                time.Children.Add(new DockPanel { Children = { drop, length, Word(AgoWords(s.Start, now) + ", " + s.Start.ToString("HH:mm", Loc.Culture), default) } });
            }
        }

        var end = new WrapPanel { Margin = new Thickness(4, 8, 0, 0) };
        end.Children.Add(SureButton(L.T("Это не игра"), L.T("Больше не считать?"), () => { g.Ignored = true; Changed(); LeaveFunCard(); GoFun(""); }));
        end.Children.Add(SureButton(L.T("Убрать с полки"), L.T("Удалить вместе со временем?"), () => { _funKeep = null; Games.Games.Remove(g); CoverArt.Forget(g.Id); _lastFront = ("", null); Changed(); GoFun(""); }));
        foreach (var part in new UIElement[] { top, new Border { Style = (Style)FindResource("Tile"), Margin = new Thickness(0, 10, 0, 0), Child = time }, end }) whole.Children.Add(part);
        return whole;
    }

    private Button CardLink(string text, Action click)
    {
        var b = new Button { Style = (Style)FindResource("GhostPill"), Content = text, Padding = new Thickness(11, 6, 11, 6), FontSize = 12, Focusable = false, HorizontalAlignment = HorizontalAlignment.Left };
        b.Click += (_, _) => click();
        return b;
    }

    private static void OpenPage(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Write("page: " + ex.GetType().Name); }
    }

    /// <summary>A picture of the user's own: a copy of it is kept, the file itself may go.</summary>
    private void PickCover(string id, Action<string> take)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = L.T("Обложка"), Filter = L.T("Изображения") + "|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.gif" };
        if (dlg.ShowDialog(this) != true) return;
        byte[] bytes;
        try { bytes = new FileInfo(dlg.FileName).Length > 30_000_000 ? [] : File.ReadAllBytes(dlg.FileName); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { bytes = []; }
        var file = bytes.Length == 0 ? "" : CoverArt.Keep(id, bytes);
        if (file.Length == 0) { ShowToast("\uE783", L.T("Эту картинку не прочитать"), Path.GetFileName(dlg.FileName), ms: 3500); return; }
        take(file);
    }

    // ================================================================ putting games on the shelf

    private UIElement GamesAdd()
    {
        // ---- by name: what one means to play some day
        var name = new TextBox { Style = (Style)FindResource("SoftBox"), Height = 34, MaxLength = 90, Text = _funAddWords };
        _funAddWords = "";
        var said = new TextBlock { Style = (Style)FindResource("Muted"), Margin = new Thickness(2, 6, 0, 0), Visibility = Visibility.Collapsed };
        void Plan()
        {
            var n = name.Text.Trim();
            if (n.Length == 0) { name.Focus(); return; }
            var there = Games.Games.Find(g => GameShelf.Plain(g.Name) == GameShelf.Plain(n));
            var g = there ?? new Game { Name = n, State = "planned" };
            if (there == null) Games.Games.Insert(0, g);
            g.Ignored = false;
            Games.Changed();
            Games.Save();
            ShowNew("games", g.Id, GameShelf.Fits(g, _funFilter["games"]));
            CountAdded();
            said.Text = there == null ? L.F("«{0}» теперь в планах.", n) : L.F("«{0}» уже на полке.", there.Name);
            said.Visibility = Visibility.Visible;
            name.Clear();
            Remeasure();
        }
        var plan = new Button { Style = (Style)FindResource("AccentPill"), Content = L.T("В планы"), Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(8, 0, 0, 0), Focusable = false };
        plan.Click += (_, _) => Plan();
        name.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Plan(); } };
        DockPanel.SetDock(plan, Dock.Right);
        var byName = SettingsTile(L.T("ПО НАЗВАНИЮ"), new DockPanel { Children = { plan, AtelierPlaceholder(name, L.T("Во что хотите поиграть")) } }, said);

        // ---- Steam's games with their hours
        var steamSaid = SettingsHint(_settings.GamesFromSteam ? L.T("Подключено: часы обновляются сами, когда вы открываете полку.") : L.T("Остров прочитает файлы Steam на этом компьютере: названия, часы, обложки. Входить в аккаунт не нужно, в интернет ничего не уходит."));
        var steam = new Button { Style = (Style)FindResource(_settings.GamesFromSteam ? "ToolChip" : "AccentPill"), Content = _settings.GamesFromSteam ? L.T("Обновить сейчас") : L.T("Взять игры и часы из Steam"), HorizontalAlignment = HorizontalAlignment.Left, Focusable = false, Padding = new Thickness(16, 7, 16, 7) };
        steam.Click += async (_, _) =>
        {
            steam.IsEnabled = false;
            steamSaid.Text = L.T("Читаю…");
            int fresh = await TakeFromSteam();
            steam.IsEnabled = true;
            if (fresh >= 0) { _settings.GamesFromSteam = true; _settings.Save(); }
            steamSaid.Text = fresh < 0 ? L.T("Steam на этом компьютере не нашёлся, или в нём ещё ни во что не играли.") : fresh == 0 ? L.T("Новых игр нет, часы обновлены.") : L.F("Новых игр на полке: {0}. Часы дальше обновляются сами.", fresh);
            Remeasure();
        };

        // ---- what is installed, whatever shop it is from
        var list = new StackPanel();
        var looking = SettingsHint(L.T("Ищу установленные игры…"));
        list.Children.Add(looking);
        var hand = new Button { Style = (Style)FindResource("ToolChip"), Content = L.T("Указать программу игры…"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0), Focusable = false };
        hand.Click += (_, _) => PickGame();
        var here = SettingsTile(L.T("УСТАНОВЛЕНЫ НА ЭТОМ КОМПЬЮТЕРЕ"), list, hand);
        async void Look()
        {
            IReadOnlyList<GameFinder.Found> found;
            try { found = await InstalledGames(TimeSpan.FromSeconds(20)); }
            catch (Exception ex) { Log.Write("games: look: " + ex.GetType().Name + ": " + ex.Message); found = []; }
            list.Children.Clear();
            var fresh = found.Where(f => Games.Same(f) is not { Ignored: false }).ToList();
            if (found.Count == 0) list.Children.Add(SettingsHint(L.T("В Steam, Epic, GOG, Ubisoft, EA, Xbox, Riot и Battle.net игр не нашлось. Игру не из магазина можно указать самому.")));
            else if (fresh.Count == 0) list.Children.Add(SettingsHint(L.F("Найдено игр: {0}, все уже на полке.", found.Count)));
            else
            {
                if (fresh.Count > 1)
                {
                    var all = new Button { Style = (Style)FindResource("ToolChip"), Content = L.F("Поставить на полку все ({0})", fresh.Count), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6), Focusable = false };
                    all.Click += (_, _) => { foreach (var f in fresh) TakeInstalled(f); Games.Save(); Look(); };
                    list.Children.Add(all);
                }
                foreach (var f in fresh.Take(60))
                {
                    var add = new Button { Style = (Style)FindResource("ToolChip"), Content = L.T("На полку"), Focusable = false };
                    add.Click += (_, _) => { TakeInstalled(f); Games.Save(); add.Content = L.T("Уже там"); add.IsEnabled = false; };
                    DockPanel.SetDock(add, Dock.Right);
                    var from = new TextBlock { Style = (Style)FindResource("Muted"), Text = ShopName(f.Shop), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0), FontSize = 11.5 };
                    DockPanel.SetDock(from, Dock.Right);
                    var words = new TextBlock { Text = f.Name, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                    words.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
                    list.Children.Add(new DockPanel { Margin = new Thickness(0, 2, 0, 2), Children = { add, from, words } });
                }
            }
            Remeasure();
        }
        Look();
        Dispatcher.BeginInvoke(() => { if (IsActive) name.Focus(); }, DispatcherPriority.Input);
        return new StackPanel { Children = { byName, SettingsTile(ShopSteam, steamSaid, steam), here } };
    }

    private void TakeInstalled(GameFinder.Found f)
    {
        var g = Games.Take(f);
        g.Ignored = false;
        ShowNew("games", g.Id, GameShelf.Fits(g, _funFilter["games"]));
        CountAdded();
        if (g.Shop == "steam" && g.Cover.Length == 0 && SteamFiles.Root() is { } root) g.Cover = SteamFiles.Cover(root, g.ShopId) ?? "";
    }

    /// <summary>A game from no shop: its program (or a shortcut to it), shown by hand.</summary>
    private void PickGame()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = L.T("Программа игры"), Filter = L.T("Программы") + "|*.exe;*.lnk", DereferenceLinks = true };
        if (dlg.ShowDialog(this) != true) return;
        var exe = dlg.FileName;
        if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return;
        var g = Games.ByProgram(exe) ?? Games.Take(new GameFinder.Found(GameFinder.NameOf(exe), "", "", "", exe, exe));
        g.Ignored = false;
        if (g.Exe.Length == 0) g.Exe = exe;
        _notGames.Remove(exe);
        _lastFront = ("", null);
        Games.Changed();
        Games.Save();
        ShowNew("games", g.Id, GameShelf.Fits(g, _funFilter["games"]));
        GoFun(g.Id);
    }

    // ================================================================ how they are counted

    private UIElement GamesSetup()
    {
        var kinds = SettingsChoice(L.T("Считать"), "GamesWhileOpen", [("", L.T("Пока играете")), ("open", L.T("Пока игра открыта"))], () => _settings.GamesWhileOpen ? "open" : "", v => _settings.GamesWhileOpen = v == "open");
        var rest = SettingsChoice(L.T("Перерыв"), "GameRest", [("0", L.T("Не напоминать")), ("1", L.T("Каждый час")), ("2", L.T("Каждые 2 ч")), ("3", L.T("Каждые 3 ч"))], () => _settings.GameRest.ToString(), v => _settings.GameRest = int.Parse(v));
        var count = SettingsTile(L.T("ВРЕМЯ В ИГРАХ"),
            SettingsSwitch(L.T("Считать время в играх"), () => _settings.TrackGames, v => _settings.TrackGames = v),
            SettingsHint(L.T("Остров смотрит, чья программа сейчас на переднем плане, поэтому магазин не важен: Steam, Epic, GOG, Riot, Battle.net, Xbox или игра без магазина. Читается только путь к программе. Всё хранится на этом компьютере.")),
            kinds,
            SettingsHint(L.T("«Пока играете»: только когда игра перед вами; отошли в чат или браузер не дольше чем на 5 минут — тоже считается. «Пока игра открыта»: всё время, как в Steam.")),
            rest,
            SettingsSwitch(L.T("После игры показать, сколько она длилась"), () => _settings.GameSummary, v => _settings.GameSummary = v));
        var ignored = Games.Games.Where(g => g.Ignored).ToList();
        var covers = CoversTile();
        covers.Margin = new Thickness(0, 10, 0, 0);
        var all = new StackPanel { Children = { count, covers, ShelvesTile(manga: false) } };
        if (ignored.Count > 0)
        {
            var rows = new List<UIElement> { SettingsHint(L.T("Эти программы остров за игры не считает.")) };
            foreach (var g in ignored)
            {
                var back = new Button { Style = (Style)FindResource("ToolChip"), Content = L.T("Вернуть"), Focusable = false };
                back.Click += (_, _) => { g.Ignored = false; Games.Changed(); Games.Save(); RenderFun(); };
                DockPanel.SetDock(back, Dock.Right);
                var words = new TextBlock { Text = g.Name, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
                words.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
                rows.Add(new DockPanel { Margin = new Thickness(0, 2, 0, 2), Children = { back, words } });
            }
            all.Children.Add(SettingsTile(L.T("НЕ ИГРЫ"), [.. rows]));
        }
        return all;
    }
}
