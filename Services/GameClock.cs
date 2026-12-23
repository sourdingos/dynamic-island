namespace DynamicIsland.Services;

/// <summary>
/// Own: when a game is being played. It begins as the game's window comes to the front and ends as its program does. A short trip to
/// another window (a chat, a guide) is still the game; a long one is not, unless the player wants the time counted for as long as the
/// game is open, the way Steam does. Pure: who is in front and which programs are alive it is told.
/// </summary>
public sealed class GameClock
{
    /// <summary>Away from the game for no longer than this: it still counts.</summary>
    public const double ShortTrip = 300;
    /// <summary>Shorter ones were a look at the menu, not a session.</summary>
    public const int LeastSession = 60;

    public sealed record Session(Game Game, uint Pid, DateTime Start)
    {
        public uint Pid { get; set; } = Pid;
        /// <summary>Seconds of it that count.</summary>
        public double Seconds { get; set; }
        /// <summary>Seconds in another window since it was last in front.</summary>
        public double Away { get; set; }
        /// <summary>Hours of it the player has been told of.</summary>
        public double Told { get; set; }
    }

    public Session? Now { get; private set; }

    /// <summary>So many seconds have been played (its game).</summary>
    public event Action<Game, double>? Played;
    /// <summary>It is over.</summary>
    public event Action<Session>? Ended;

    /// <param name="front">the game in front now, if any, and its program</param>
    /// <param name="alive">is this program still running</param>
    /// <param name="whileOpen">counted for as long as it is open, in front or not</param>
    public void Tick(DateTime now, double passed, (Game Game, uint Pid)? front, Func<uint, bool> alive, bool whileOpen)
    {
        if (front is { } f)
        {
            if (Now is { } other && other.Game != f.Game) End();
            Now ??= new Session(f.Game, f.Pid, now);
            Now.Pid = f.Pid;
            // back from a short trip: it was a part of the game
            double counts = passed + (whileOpen || Now.Away > ShortTrip ? 0 : Now.Away);
            Now.Away = 0;
            Count(counts);
            return;
        }
        if (Now is not { } s) return;
        if (!alive(s.Pid)) { End(); return; }
        s.Away += passed;
        if (whileOpen) Count(passed);
    }

    private void Count(double seconds)
    {
        Now!.Seconds += seconds;
        if (seconds > 0) Played?.Invoke(Now.Game, seconds);
    }

    public void End()
    {
        if (Now is not { } s) return;
        Now = null;
        Ended?.Invoke(s);
    }

    /// <summary>Is it time to say "have a rest"? Once in every so many hours of one session.</summary>
    public bool TimeForRest(double hours)
    {
        if (Now is not { } s || hours <= 0 || s.Away > 0 || s.Seconds / 3600 < s.Told + hours) return false;
        s.Told += hours;
        return true;
    }
}
