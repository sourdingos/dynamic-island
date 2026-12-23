using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Services;
using DynamicIsland.Views;

namespace DynamicIsland;

/// <summary>
/// Own: the small parts of the capsule and its circles (MainWindow.Mini.cs) as tiles of Home: a value, a switch, a button of the
/// player in a single cell; larger, with its name and what it says now.
/// </summary>
public partial class MainWindow
{
    private sealed record HomeMini(Border Tile, Mini Part, TextBlock? Name, TextBlock? Says, (int Cols, int Rows) Cells);

    private readonly Dictionary<string, HomeMini> _homeMinis = [];

    /// <summary>Its name in Home's order: "m:cpu".</summary>
    private static string MiniKey(string id) => "m:" + id;
    private static bool IsMini(string key) => key.StartsWith("m:", StringComparison.Ordinal);

    /// <summary>Those that make sense on Home: what the quick actions have is offered as buttons, and the clock and the tabs are in the island's head.</summary>
    private IEnumerable<MiniKind> HomeMiniKinds => MiniKinds.Where(k => k.Group == MiniValues || k.Group == MiniMusic && k.Id != "song" || k.Group == MiniSwitches && AllActions.All(a => a.Id != k.Id) || k.Id == "timer");

    private HomeMini? MakeHomeMini(string id, (int Cols, int Rows) cells)
    {
        bool tall = cells.Rows > 1, alone = cells == (1, 1);
        double round = tall ? Math.Min(42 + 28 * (Math.Min(cells.Rows, cells.Cols + 1) - 1), 100) : alone ? 46 : 42;
        string look = _settings.HomeMinis.GetValueOrDefault(id, "");
        // words of its own beside the circle: only a round look there
        if (KindOf(new MiniPart { Id = id }) is not { } kind) return null;
        if (look.Length == 0 || !kind.AllLooks.Contains(look)) look = Array.Find(kind.AllLooks, l => l is not ("value" or "graph" or "name" or "text")) ?? kind.AllLooks[0];
        if (MakeMini(new MiniPart { Id = id, Look = look }, round, alone: true) is not { } made) return null;
        made = Awake(made, made.Part);
        made.View.ContextMenu = null;   // that menu is the circles'
        made.View.IsHitTestVisible = false;   // the whole tile is the button
        made.View.HorizontalAlignment = HorizontalAlignment.Center; made.View.VerticalAlignment = VerticalAlignment.Center;
        TextBlock? name = null, says = null;
        UIElement inside = made.View;
        if (!alone)
        {
            name = new TextBlock { Text = kind.Name, FontSize = 12.5, FontWeight = FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis };
            says = new TextBlock { FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            says.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = tall ? new Thickness(6, 8, 6, 0) : new Thickness(9, 0, 0, 0), Children = { name, says } };
            if (tall)
            {
                name.TextAlignment = says.TextAlignment = TextAlignment.Center;
                inside = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { made.View, words } };
            }
            else
            {
                var row = new DockPanel { Margin = new Thickness(10, 0, 8, 0) };
                DockPanel.SetDock(made.View, Dock.Left);
                row.Children.Add(made.View); row.Children.Add(words);
                inside = row;
            }
        }
        var tile = new Border { Style = (Style)FindResource("Tile"), Padding = new Thickness(0), Child = inside, Uid = MiniKey(id), ToolTip = kind.Name };
        tile.ToolTipOpening += (_, _) => tile.ToolTip = kind.Tip?.Invoke() is { Length: > 0 } more ? kind.Name + ": " + more : kind.Name;
        System.Windows.Automation.AutomationProperties.SetName(tile, kind.Name);
        if (kind.Press != null)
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
                Squeeze(made.View);
                made.View.Press?.Invoke();
            };
        }
        if (kind.Wheel != null) tile.MouseWheel += (_, e) => { e.Handled = true; made.View.Wheel?.Invoke(e.Delta > 0 ? 1 : -1); };
        var mini = new HomeMini(tile, made, name, says, cells);
        TellMini(mini);
        return mini;
    }

    /// <summary>The words beside the circle say what it doesn't show itself.</summary>
    private static void TellMini(HomeMini m)
    {
        if (m.Says == null) return;
        var f = m.Part.View.Shown;
        string says = f.Text.Length > 0 && f.Text != m.Part.Kind.Name ? f.Text : m.Part.Kind.Tip?.Invoke() ?? "";
        if (m.Says.Text != says) m.Says.Text = says;
        m.Says.Visibility = says.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
