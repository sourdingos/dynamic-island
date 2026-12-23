namespace DynamicIsland.Services;

/// <summary>The order of what is on Home: the blocks it always had, the widgets and buttons of the user's among them. Where each stands: <see cref="HomeBoard"/>.</summary>
public static class HomeLayout
{
    /// <summary>The blocks Home always had, by their names, in the order they come in at first.</summary>
    public static readonly string[] Blocks = ["ActionsGrid", "HomeMusic", "HomeWeather", "ClaudePlanTile", "HomeMissed", "HomeApps"];

    /// <summary>
    /// The order of everything on Home. kept: as it was saved, or null; before: the order from before there were widgets
    /// (its "HomeStrips" was the music with the weather, weatherFirst: the other way round). A block or a widget the
    /// order doesn't know goes where a new one goes; what isn't there any more is left out.
    /// </summary>
    public static List<string> Order(List<string>? kept, List<string>? before, bool weatherFirst, IEnumerable<string> widgets)
    {
        var order = new List<string>();
        foreach (var k in kept ?? before ?? [])
        {
            if (k == "HomeStrips") order.AddRange(weatherFirst ? ["HomeWeather", "HomeMusic"] : ["HomeMusic", "HomeWeather"]);
            else order.Add(k);
        }
        var all = widgets.ToList();
        order = order.Where(k => Blocks.Contains(k) || all.Contains(k)).Distinct().ToList();
        if (kept == null && before == null && weatherFirst) order = ["ActionsGrid", "HomeWeather", "HomeMusic", "ClaudePlanTile", "HomeMissed", "HomeApps"];
        for (int i = 0; i < Blocks.Length; i++)
            if (!order.Contains(Blocks[i]))
            {
                // after the block it follows at first
                int after = i == 0 ? -1 : order.IndexOf(Blocks[i - 1]);
                order.Insert(after + 1, Blocks[i]);
            }
        foreach (var w in all) if (!order.Contains(w)) order.Insert(NewPlace(order), w);
        return order;
    }

    /// <summary>Where a new widget goes: after the last tile among the cells (the music, the weather, another widget, a button).</summary>
    public static int NewPlace(List<string> order) => 1 + order.FindLastIndex(k => k is "HomeMusic" or "HomeWeather" || k.StartsWith("w:", StringComparison.Ordinal) || k.StartsWith("a:", StringComparison.Ordinal));
}
