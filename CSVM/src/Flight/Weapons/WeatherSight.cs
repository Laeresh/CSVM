namespace CSVM.Flight.Weapons;

/// <summary>The flown weather's cut to every AI notice range: a pilot's attack radius, a gun's detection range, a leashed
/// plane's engage range. Each takes <see cref="Share"/> of its length when the watcher or the target is below
/// <see cref="Ceiling"/>, and its whole length when both are above it. It multiplies with a career night's share, which
/// is already in the range handed in. It settles once per launch, which is why it is a static.</summary>
public static class WeatherSight
{
    /// <summary>The share of its range a watcher notices at inside the weather; 1 cuts nothing.</summary>
    public static float Share { get; private set; } = 1f;

    /// <summary>The top of the weather in metres; null when no weather cuts sight.</summary>
    public static float? Ceiling { get; private set; }

    /// <summary>Sets the launch's cut. A share of 1 or no ceiling cuts nothing.</summary>
    public static void Set(float share, float? ceiling) => (Share, Ceiling) = (share, ceiling);

    /// <summary>Back to no cut, for the next session.</summary>
    public static void Clear() => Set(1f, null);

    /// <summary><paramref name="range"/> as the launch's weather leaves it for a watcher at height <paramref name="watcherY"/>
    /// and a target at <paramref name="targetY"/>.</summary>
    public static float Range(float range, float watcherY, float targetY) => Cut(range, watcherY, targetY, Share, Ceiling);

    /// <summary><paramref name="range"/> times <paramref name="share"/> when either height is below <paramref name="ceiling"/>,
    /// else <paramref name="range"/> exactly.</summary>
    public static float Cut(float range, float watcherY, float targetY, float share, float? ceiling) =>
        share != 1f && ceiling is { } top && (watcherY < top || targetY < top) ? range * share : range;
}
