using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media.Animation;

namespace DynamicIsland.Services;

/// <summary>
/// Own: animations that run without end, and stop when told to. BeginAnimation(p, null) only lets go of one: WPF goes on
/// ticking it, and waking up to draw, until the garbage collector happens to find its clock — minutes, at rest. (The folded
/// island was drawn 55 times a second instead of 9 after such a "stop".) Here the clock itself is kept and taken out.
/// </summary>
public static class Endless
{
    private static readonly ConditionalWeakTable<DependencyObject, Dictionary<DependencyProperty, AnimationClock>> Running = new();

    /// <summary>Runs it on this property, in place of the endless one that ran there.</summary>
    public static void Run(DependencyObject on, DependencyProperty property, AnimationTimeline animation)
    {
        var mine = Running.GetOrCreateValue(on);
        mine.TryGetValue(property, out var old);
        var clock = animation.CreateClock();
        mine[property] = clock;
        Apply(on, property, clock);
        old?.Controller?.Remove();
    }

    /// <summary>Stops what runs on this property (an animation of any kind); it goes back to its own value.</summary>
    public static void Stop(DependencyObject on, DependencyProperty property)
    {
        if (Running.TryGetValue(on, out var mine) && mine.Remove(property, out var clock)) clock.Controller?.Remove();
        Apply(on, property, null);
    }

    public static bool Runs(DependencyObject on, DependencyProperty property) => Running.TryGetValue(on, out var mine) && mine.ContainsKey(property);

    private static void Apply(DependencyObject on, DependencyProperty property, AnimationClock? clock) => ((IAnimatable)on).ApplyAnimationClock(property, clock);
}
