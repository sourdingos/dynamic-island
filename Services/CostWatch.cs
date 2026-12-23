namespace DynamicIsland.Services;

/// <summary>
/// Own: is something that goes on by itself too dear for this computer? What it costs can't be known beforehand (the graphics
/// driver, a recorder that looks into every picture), so the processor time is looked at now and then: too much several times
/// running, and it is stopped for one look; if the program then spends clearly less, it was that, and it stays stopped.
/// Pure: whoever uses it says how much was spent.
/// </summary>
public sealed class CostWatch(double tooMuch = 0.5, double itsShare = 0.3, int times = 4)
{
    public enum Verdict { GoOn, TryWithout, NotToBlame, TooDear }

    private double _spent;
    private int _heavy;
    private bool _without, _known;

    /// <summary>Cores spent with it and without it, once it was tried.</summary>
    public (double With, double Without) Weighed { get; private set; }

    /// <summary>One look: how many cores the program has kept busy since the last one.</summary>
    public Verdict Look(double cores)
    {
        if (_known) return Verdict.GoOn;
        if (_without)
        {
            _without = false;
            _known = true;
            Weighed = (_spent / times, cores);
            return Weighed.With - Weighed.Without >= itsShare ? Verdict.TooDear : Verdict.NotToBlame;
        }
        if (cores < tooMuch) { _heavy = 0; _spent = 0; return Verdict.GoOn; }
        _spent += cores;
        if (++_heavy < times) return Verdict.GoOn;
        _without = true;
        return Verdict.TryWithout;
    }
}
