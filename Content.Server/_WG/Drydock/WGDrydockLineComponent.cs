using Robust.Shared.Network;

namespace Content.Server._WG.Drydock;

/// <summary>The ships waiting at a drydock operator for a berth, first come first served. Not saved.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGDrydockLineComponent : Component
{
    /// <summary>Who waits, first in line first.</summary>
    public List<WGDrydockWaiter> Waiting = new();

    /// <summary>Players who let a berth they had booked go unused, and when they may wait in line again.</summary>
    public Dictionary<NetUserId, TimeSpan> Barred = new();
}

/// <summary>A ship in line for a berth, with the work it is booked for once one is free.</summary>
public sealed class WGDrydockWaiter
{
    /// <summary>Ship that waits.</summary>
    public required EntityUid Ship;

    /// <summary>Who ordered the work and pays for it. For an AI in a cyborg, the AI.</summary>
    public required EntityUid Payer;

    /// <summary>Player in the payer's body as they ordered it.</summary>
    public NetUserId? PayerUser;

    /// <summary>The character of that player who is to pay.</summary>
    public (int Slot, string Name)? PayerCharacter;

    /// <summary>Helm the order was made from, if relayed.</summary>
    public EntityUid? Helm;

    /// <summary>Refit ordered, or null for a repair.</summary>
    public string? Upgrade;

    /// <summary>Refit tier ordered; 0 is the next one.</summary>
    public int Tier;

    /// <summary>Time the place in line lapses. Ordering again doesn't put it off.</summary>
    public TimeSpan Until;

    /// <summary>When the player went away, or null while they are here.</summary>
    public TimeSpan? AwaySince;
}
