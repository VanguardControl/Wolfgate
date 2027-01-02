using Robust.Shared.GameStates;

namespace Content.Shared._WG.Cathedral.Laws;

/// <summary>When the Shard's beadles fire: all of them in the world together, and their lanterns dip before it. Pure functions of the time.</summary>
public static class WGVolley
{
    /// <summary>Seconds from one volley to the next, how long one lasts, and how long before it the lanterns dip.</summary>
    public const double Every = 4, Lasts = 0.25, Dips = 1;

    /// <summary>Whether they may fire.</summary>
    public static bool Now(TimeSpan now) => now.TotalSeconds % Every < Lasts;

    /// <summary>When the next volley begins.</summary>
    public static TimeSpan Next(TimeSpan now) => TimeSpan.FromSeconds((Math.Floor(now.TotalSeconds / Every) + 1) * Every);

    /// <summary>How bright a lantern burns, 0 to 1.</summary>
    public static float Lantern(TimeSpan now)
    {
        var left = Every - now.TotalSeconds % Every;
        return left > Dips ? 1f : 0.3f;
    }
}

/// <summary>A beadle's lantern, which dips a second before each volley. The clients do it by the clock.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGBeadleLanternComponent : Component
{
    [DataField]
    public float Energy = 2.2f;
}
