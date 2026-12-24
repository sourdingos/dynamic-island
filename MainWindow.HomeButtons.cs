using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: a quick action as a tile of its own on Home, beside the widgets: an icon in one cell, with its name in more.
/// The block they come in can be taken apart into such tiles and put together again; while Home is changed every button in it
/// has a cross of its own.
/// </summary>
public partial class MainWindow
{
    private sealed class HomeButton
    {
        public required Border Tile, Circle;
        public required TextBlock Icon;
        public TextBlock? Name;
        public required (int Cols, int Rows) Cells;
        public bool On;
    }

    private readonly Dictionary<string, HomeButton> _homeButtons = [];

    /// <summary>A button's name in Home's order: "a:region".</summary>
    private static string ButtonKey(string action) => "a:" + action;
    private static bool IsButton(string key) => key.StartsWith("a:", StringComparison.Ordinal);

    private HomeButton MakeHomeButton(string id, (int Cols, int Rows) cells)
    {
        // one cell: the icon; lower than it is wide: the name beside it; else the name under it
        bool tall = cells.Rows > 1;
        double round = tall ? Math.Min(38 + 26 * (Math.Min(cells.Rows, cells.Cols + 1) - 1), 92) : 38;
        var icon = new TextBlock { FontFamily = (FontFamily)FindResource("IconFont"), FontSize = round * 0.42, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var circle = new Border { Width = round, Height = round, CornerRadius = new CornerRadius(round / 2), Child = icon, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        TextBlock? name = null;
        UIElement inside = circle;
        if (cells != (1, 1))
        {
            name = new TextBlock
            {
                FontSize = 12.5, FontWeight = FontWeights.Medium, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 36,
                VerticalAlignment = VerticalAlignment.Center, TextAlignment = tall ? TextAlignment.Center : TextAlignment.Left, Margin = tall ? new Thickness(4, 8, 4, 0) : new Thickness(9, 0, 0, 0),
            };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            if (tall) inside = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { circle, name } };
            else
            {
                var row = new DockPanel { Margin = new Thickness(11, 0, 6, 0) };
                DockPanel.SetDock(circle, Dock.Left);
                row.Children.Add(circle); row.Children.Add(name);
                inside = row;
            }
        }
        var tile = new Border { Style = (Style)FindResource("Tile"), Padding = new Thickness(0), Child = inside, Uid = ButtonKey(id) };
        PressTile(tile, circle, () => _ = RunAction(id));
        var made = new HomeButton { Tile = tile, Circle = circle, Icon = icon, Name = name, Cells = cells };
        PaintHomeButton(id, made);
        return made;
    }

    /// <summary>A tile of Home that is a button as a whole: it lights up under the pointer, and what is in it gives way when it is pressed.</summary>
    private void PressTile(Border tile, FrameworkElement inside, Action press)
    {
        tile.Cursor = Cursors.Hand;
        bool pressed = false;
        tile.MouseEnter += (_, _) => tile.SetResourceReference(Border.BackgroundProperty, "TileBgHover");
        tile.MouseLeave += (_, _) => { pressed = false; tile.SetResourceReference(Border.BackgroundProperty, "TileBg"); };
        tile.MouseLeftButtonDown += (_, _) => pressed = true;
        tile.MouseLeftButtonUp += (_, e) =>
        {
            if (!pressed || _justDragged) return;
            pressed = false;
            e.Handled = true;
            Squeeze(inside);
            press();
        };
    }

    private void PaintHomeButton(string id, HomeButton b)
    {
        var (glyph, label, on) = ActionFace(id);
        var (top, bottom) = ActionColors.GetValueOrDefault(id, ("#3A9BFF", "#0A6CE0"));
        b.On = on;
        b.Icon.Text = glyph;
        b.Icon.Foreground = on ? Brushes.White : TintText(top);
        b.Circle.Background = on ? TintBrush(id == "dnd" ? bottom : "#FF453A", 0xFF) : TintBrush(top, 0x2A);
        if (b.Name != null) b.Name.Text = label;
        b.Tile.ToolTip = b.Name != null ? null : label;
        System.Windows.Automation.AutomationProperties.SetName(b.Tile, label);
    }

    // ---------------------------------------------------------------- the block taken apart, put together

    /// <summary>Every button of the block becomes a tile, where the block stood: the large ones with their names.</summary>
    private void SplitActions()
    {
        var ids = _settings.Actions.Where(id => AllActions.Any(a => a.Id == id)).Distinct().Where(id => !_settings.HomeButtons.ContainsKey(id)).ToList();
        foreach (var id in ids) _settings.HomeButtons[id] = WideActions.Contains(id) ? "wide" : "icon";
        ShowBoard(_homeBoard.Split("ActionsGrid", ids.Select(id => (ButtonKey(id), WideActions.Contains(id) ? 2 : 1, 1))));
        _settings.HomeActions = false;
        HomeChanged("", _homeBoard);
    }

    /// <summary>All the separate buttons go (back) into the block, in the order they stand, after what is in it.</summary>
    private void GatherActions()
    {
        _settings.Actions = (_settings.HomeActions ? _settings.Actions : []).Concat(_homeBoard.Order().Where(IsButton).Select(k => k[2..])).Distinct().ToList();
        var board = _homeBoard.Gather(IsButton, "ActionsGrid");
        _settings.HomeButtons.Clear();
        _settings.HomeActions = true;
        HomeChanged("ActionsGrid", board);
    }

    private void TakeActionAway(string id)
    {
        _settings.Actions = _settings.Actions.Where(a => a != id).ToList();
        if (_settings.Actions.Count == 0) { _settings.HomeActions = false; HomeChanged(""); return; }
        HomeChanged(_homeChosen);
    }

    /// <summary>While Home is changed: a cross on every button of the block.</summary>
    private void PlaceActionCrosses(Grid frame)
    {
        var layer = frame.Children.OfType<Canvas>().FirstOrDefault();
        if (layer == null) frame.Children.Add(layer = new Canvas());
        var buttons = ActionsGrid.Children.OfType<Button>().ToList();
        var key = string.Join("|", buttons.Select(b => b.Uid)) + ActionsGrid.ActualWidth.ToString("0") + _settings.ActionsRound;
        if (layer.Tag as string == key) return;
        layer.Tag = key;
        layer.Children.Clear();
        foreach (var b in buttons)
        {
            string id = b.Uid;
            var at = b.TranslatePoint(new Point(), ActionsGrid);
            bool wide = IsWideAction(id);
            var cross = HomeCross(20, L.T("Убрать") + ": " + AllActions.First(a => a.Id == id).Label, () => TakeActionAway(id));
            // on the corner of a wide one, beside the circle of a round one
            Canvas.SetLeft(cross, at.X + (wide ? b.ActualWidth - 25 : b.ActualWidth / 2 + 13));
            Canvas.SetTop(cross, at.Y + (wide ? 5 : 3));
            layer.Children.Add(cross);
        }
    }

    /// <summary>The round cross that takes something away from Home.</summary>
    private Border HomeCross(double size, string tip, Action press)
    {
        var x = new TextBlock { Text = "\uE711", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = size * 0.41, FontWeight = FontWeights.Bold, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var off = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = new SolidColorBrush(Color.FromRgb(0xE5, 0xE5, 0xEA)), Child = x, Cursor = Cursors.Hand, ToolTip = tip };
        System.Windows.Automation.AutomationProperties.SetName(off, tip);
        off.MouseLeftButtonDown += (_, e) => { e.Handled = true; off.CaptureMouse(); };
        off.MouseLeftButtonUp += (_, e) => { e.Handled = true; bool on = off.IsMouseOver; off.ReleaseMouseCapture(); if (on) press(); };
        return off;
    }
}
