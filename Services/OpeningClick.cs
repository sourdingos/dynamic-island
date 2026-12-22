namespace DynamicIsland.Services;

/// <summary>
/// Picks the click that opens a see-through island out of the mouse's events; every other click is left to the window
/// underneath. A double click: the first one goes through at once (nothing waits for it), the second is taken. A right
/// click is taken whole. A double right click: the first is held back for a moment, and when no second one follows it
/// is given to the window after all. No clock and no Windows calls of its own, so it can be tested.
/// </summary>
public sealed class OpeningClick(OpeningClick.Kind kind, int doubleMs, int slop = 6)
{
    public enum Kind { None, Double, Right, RightDouble }

    public enum Event { Move, LeftDown, LeftUp, RightDown, RightUp }

    /// <summary>A held click given back to the window: only pressed (it is still being held) or the whole of it.</summary>
    public enum Replay { None, Press, Click }

    /// <summary>
    /// Take: the window underneath doesn't hear of this event. Open: the island opens now. Back: give the held click
    /// back, at X, Y.
    /// </summary>
    public readonly record struct Answer(bool Take = false, bool Open = false, Replay Back = Replay.None, int X = 0, int Y = 0);

    private enum Held { Nothing, Pressed, Clicked, Opening }

    private Held _held;
    private bool _first;   // a double click: its first click has gone through
    private long _at;
    private int _x, _y;

    /// <summary>A click is held back: <see cref="Late"/> has to be asked when the time for the second one is over.</summary>
    public bool Waiting => _held is Held.Pressed or Held.Clicked;

    /// <summary>A button's release still belongs to the island: the mouse must be followed until then.</summary>
    public bool Busy => _held != Held.Nothing;

    public int WaitMs => doubleMs;

    /// <summary>One event of the mouse; inside: the cursor is over the island.</summary>
    public Answer On(Event e, int x, int y, long ms, bool inside) => kind switch
    {
        Kind.Double => Double(e, x, y, ms, inside),
        Kind.Right => Right(e, x, y, inside),
        Kind.RightDouble => RightDouble(e, x, y, ms, inside),
        _ => default,
    };

    private Answer Double(Event e, int x, int y, long ms, bool inside)
    {
        switch (e)
        {
            case Event.LeftDown when _first && inside && ms - _at <= doubleMs && Near(x, y):
                _first = false;
                _held = Held.Opening;
                return new(Take: true);
            case Event.LeftDown:
                _first = inside;
                Remember(x, y, ms);
                return default;
            case Event.LeftUp when _held == Held.Opening:
                _held = Held.Nothing;
                return new(Take: true, Open: true);
            case Event.RightDown:
                _first = false;
                return default;
            default:
                return default;
        }
    }

    private Answer Right(Event e, int x, int y, bool inside)
    {
        switch (e)
        {
            case Event.RightDown when inside:
                Remember(x, y, 0);
                _held = Held.Opening;
                return new(Take: true);
            case Event.RightUp when _held == Held.Opening:
                _held = Held.Nothing;
                return new(Take: true, Open: inside);   // let go elsewhere: changed their mind
            default:
                return default;
        }
    }

    private Answer RightDouble(Event e, int x, int y, long ms, bool inside)
    {
        switch (e)
        {
            case Event.RightDown when _held == Held.Clicked && ms - _at <= doubleMs && Near(x, y):
                _held = Held.Opening;
                return new(Take: true);
            case Event.RightDown:
            {
                // an earlier click still held is an ordinary one: it goes back first
                var back = _held == Held.Clicked ? new Answer(inside, false, Replay.Click, _x, _y) : new Answer(inside);
                _held = inside ? Held.Pressed : Held.Nothing;
                Remember(x, y, ms);
                return back;
            }
            case Event.RightUp when _held == Held.Pressed:
                _held = Held.Clicked;
                return new(Take: true);
            case Event.RightUp when _held == Held.Opening:
                _held = Held.Nothing;
                return new(Take: true, Open: inside);
            case Event.Move when _held == Held.Pressed && !Near(x, y):
                // the button is held and the mouse moves: a drag, not a click
                _held = Held.Nothing;
                return new(false, false, Replay.Press, _x, _y);
            default:
                return default;
        }
    }

    /// <summary>The time for a second click may be over: what was held back goes to the window.</summary>
    public Answer Late(long ms)
    {
        if (!Waiting || ms - _at < doubleMs) return default;
        var back = _held == Held.Pressed ? Replay.Press : Replay.Click;
        _held = Held.Nothing;
        return new(false, false, back, _x, _y);
    }

    private void Remember(int x, int y, long ms) => (_x, _y, _at) = (x, y, ms);

    private bool Near(int x, int y) => Math.Abs(x - _x) <= slop && Math.Abs(y - _y) <= slop;
}
