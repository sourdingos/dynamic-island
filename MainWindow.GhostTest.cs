#if DEBUG   // the see-through island with a real mouse: not in the release build
using System.Runtime.InteropServices;
using System.Windows;
using DynamicIsland.Services;
using Forms = System.Windows.Forms;

namespace DynamicIsland;

/// <summary>
/// "--run ghost": a window of its own under the island and real mouse events (it takes the mouse for half a minute): what
/// reaches that window, what opens the island, the key, a drag from elsewhere.
/// </summary>
public partial class MainWindow
{
    private async Task RunGhostTestAsync()
    {
        Settings.ReadOnly = true;
        _settings.NewYearMode = "off"; _settings.Hidden = false; _settings.SmartIsland = false; _settings.HideInFullscreen = false; _settings.GameStats = false; _settings.HideInApps.Clear();
        _settings.ExpandOnHover = true; _settings.YieldToCursor = true; _settings.DoubleClickAction = "none"; _settings.LiteGraphics = true;
        int bad = 0;
        void Check(string what, bool ok) { if (!ok) bad++; Log.Write($"ghost: {what} -> {(ok ? "ok" : "FAIL")}"); }

        await Task.Delay(3500);
        var c = Island.PointToScreen(new Point(Island.ActualWidth / 2, Island.ActualHeight / 2));
        int x = (int)c.X, y = (int)c.Y, left = 0, right = 0, wheel = 0, moves = 0;
        var under = new Forms.Form
        {
            FormBorderStyle = Forms.FormBorderStyle.None, StartPosition = Forms.FormStartPosition.Manual, ShowInTaskbar = false,
            Bounds = new System.Drawing.Rectangle(x - 400, 0, 800, 500), BackColor = System.Drawing.Color.SteelBlue,
        };
        under.MouseDown += (_, e) => { if (e.Button == Forms.MouseButtons.Left) left++; else if (e.Button == Forms.MouseButtons.Right) right++; };
        under.MouseWheel += (_, _) => wheel++;
        under.MouseMove += (_, _) => moves++;
        under.Show();
        under.Activate();

        void Send(uint flags, int px, int py, int data = 0)
        {
            int w = Forms.SystemInformation.PrimaryMonitorSize.Width, h = Forms.SystemInformation.PrimaryMonitorSize.Height;
            var input = new Native.INPUT { type = 0, u = new Native.INPUTUNION { mi = new Native.MOUSEINPUT { dx = (int)Math.Ceiling(px * 65536.0 / w), dy = (int)Math.Ceiling(py * 65536.0 / h), mouseData = (uint)data, dwFlags = 0x8001 | flags } } };
            Native.SendInput(1, [input], Marshal.SizeOf<Native.INPUT>());
        }
        // as a hand moves it: the last step is a small one, after the window has made up its mind about the cursor
        async Task Move(int px, int py, int wait = 300) { Send(0, px - 2, py); await Task.Delay(70); Send(0, px, py); await Task.Delay(wait); }
        async Task Click(bool rightButton = false)
        {
            Send(rightButton ? 0x8u : 0x2u, x, y); await Task.Delay(30);
            Send(rightButton ? 0x10u : 0x4u, x, y); await Task.Delay(30);
        }
        async Task Fold()
        {
            _pinnedOpen = false; await Move(x, y + 450);
            if (_mode != Mode.Compact) SetMode(Mode.Compact);
            await Task.Delay(900);
            left = right = wheel = 0;
        }
        bool Through() => (Native.GetWindowLong(_hwnd, Native.GWL_EXSTYLE) & WS_EX_TRANSPARENT) != 0;
        string St() => $"mode {_mode}, through {Through()}, opacity {Root.Opacity:0.00}, under it: left {left}, right {right}, wheel {wheel}, moves {moves}; island {IslandOnScreen(0)}, slow {_gaze.IsEnabled}";

        // as it was without the setting: the cursor's rest on it opens it
        _settings.Ghost = false;
        await Fold(); await Move(x, y + 60);
        for (int i = 0; i < 8; i++) await Move(x + i, y, 100);
        await Task.Delay(900);
        Check("off: it opens under the cursor as before: " + St(), _mode == Mode.Expanded);

        _settings.Ghost = true; _settings.GhostOpen = "double"; _settings.GhostOpacity = 10;
        await Fold();
        Check("on, the cursor away: solid: " + St(), _mode == Mode.Compact && Root.Opacity > 0.95 && Through());
        moves = 0;
        await Move(x + 10, y); await Move(x, y, 1500);
        Check("the cursor rests on it: a trace of it, folded, the window below feels the mouse: " + St(), _mode == Mode.Compact && Root.Opacity < 0.15 && Through() && moves > 0);
        await Click(); await Task.Delay(900);
        Check("one click: the window's: " + St(), _mode == Mode.Compact && left == 1);
        Send(0x800, x, y, 120); await Task.Delay(300);
        Check("the wheel: the window's: " + St(), wheel == 1 && _mode == Mode.Compact);
        left = 0;
        await Click(); await Click(); await Task.Delay(900);
        Check("a double click: opens, the window got the first one only: " + St(), _mode == Mode.Expanded && left == 1 && Root.Opacity > 0.95);
        Send(0, x, y + 640); await Task.Delay(1300);
        Check("the cursor gone in one leap: folded again: " + St(), _mode == Mode.Compact);
        await Fold();
        await Move(x, y); await Click(); await Move(x + 40, y, 20); Send(0x2, x + 40, y); await Task.Delay(30); Send(0x4, x + 40, y); await Task.Delay(700);
        Check("two clicks apart from each other: both the window's: " + St(), _mode == Mode.Compact && left == 2);

        _settings.GhostOpen = "right";
        await Fold(); await Move(x, y); await Click(); await Click(); await Task.Delay(500);
        Check("right chosen: a double left click is the window's: " + St(), _mode == Mode.Compact && left == 2);
        await Click(rightButton: true); await Task.Delay(900);
        Check("a right click opens it, the window heard nothing: " + St(), _mode == Mode.Expanded && right == 0);

        _settings.GhostOpen = "rightdouble";
        await Fold(); await Move(x, y); await Click(rightButton: true); await Task.Delay(800);
        Check("double right chosen: one right click still reaches the window: " + St(), _mode == Mode.Compact && right == 1);
        Native.GetCursorPos(out var at);
        Check($"and the cursor stayed ({at.X - x:+0;-0;0}, {at.Y - y:+0;-0;0})", Math.Abs(at.X - x) < 2 && Math.Abs(at.Y - y) < 2);
        right = 0;
        await Click(rightButton: true); await Click(rightButton: true); await Task.Delay(900);
        Check("a double one opens it, the window heard nothing: " + St(), _mode == Mode.Expanded && right == 0);

        _settings.GhostOpen = "none";
        await Fold(); await Move(x, y); await Click(); await Click(); await Click(rightButton: true); await Task.Delay(700);
        Check("no click chosen: all of them the window's: " + St(), _mode == Mode.Compact && left == 2 && right == 1 && _ghostClicks == null);

        // the keys
        void Key(ushort vk, bool up) => Native.SendInput(1, [new Native.INPUT { type = 1, u = new Native.INPUTUNION { ki = new Native.KEYBDINPUT { wVk = vk, dwFlags = up ? 2u : 0u } } }], Marshal.SizeOf<Native.INPUT>());
        PickKey(OpenKey, "F9");
        await Fold(); Key(0x78, false); Key(0x78, true); await Task.Delay(900);
        Check("F9 opens it: " + St(), _mode == Mode.Expanded && _settings.OpenHotkey == "F9");
        Key(0x78, false); Key(0x78, true); await Task.Delay(900);
        Check("and folds it: " + St(), _mode == Mode.Compact);
        PickKey(OpenKey, "Ctrl+Alt+S");
        Check("a key of its own is refused: " + OpenKey.Trouble, _settings.OpenHotkey == "F9" && OpenKey.Trouble != null);
        bool taken = Native.RegisterHotKey(new System.Windows.Interop.WindowInteropHelper(this).Handle, 77, Hotkeys.Ctrl | Hotkeys.Alt, 0x59);
        PickKey(OpenKey, "Ctrl+Alt+Y");
        Check($"a key that is taken (by a stand-in: {taken}) is refused: " + OpenKey.Trouble, _settings.OpenHotkey == "F9" && OpenKey.Trouble != null);
        Native.UnregisterHotKey(_hwnd, 77);

        // a notice: the click does what it is for
        _settings.GhostOpen = "double";
        bool done = false;
        await Fold(); ShowToast("\uE8BD", "Сообщение", "Привет", () => done = true, ms: 6000); await Task.Delay(1200); await Move(x, y);
        Check("a notice under the cursor is see-through too: " + St(), _mode == Mode.Toast && Root.Opacity < 0.15 && Through());
        await Click(); await Click(); await Task.Delay(700);
        Check("a double click on it does what the notice is for: " + St(), done && _mode == Mode.Compact);

        // something dragged from elsewhere
        await Fold(); await Move(x - 200, y + 300); Send(0x2, x - 200, y + 300); await Task.Delay(120);
        await Move(x, y, 400);
        Check("brought here with the button held: it takes the mouse: " + St(), !Through() && Root.Opacity > 0.95);
        Send(0x4, x, y); await Task.Delay(400);
        Check("let go: see-through again: " + St(), Through() && Root.Opacity < 0.15 && _mode == Mode.Compact);

        // put away and back, and switched off
        HideIsland(animate: true); await Task.Delay(1200);
        Check("put away: the handle is solid: " + St(), Root.Opacity > 0.95 && _hidden);
        ShowIsland(); await Move(x, y + 300, 1200); await Move(x, y);
        Check("back: see-through again: " + St(), Root.Opacity < 0.15);
        _settings.Ghost = false; await Move(x, y + 300, 700);
        Check("switched off: solid: " + St(), Root.Opacity > 0.95 && _ghostClicks == null);

        under.Close();
        Log.Write($"ghost: done, {bad} bad");
        Application.Current.Shutdown();
    }
}
#endif
