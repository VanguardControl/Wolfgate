using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Progression;

/// <summary>
/// A shrine: where a psion with enough behind them goes deeper, and where they choose what they are. It floats on the
/// Undertow, so only someone looking into it finds it there.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGPsionicShrineComponent : Component
{
    /// <summary>How far from a shrine its trial can be stood, in tiles.</summary>
    public const float Reach = 2.5f;

    /// <summary>What this shrine asks.</summary>
    [DataField]
    public WGPsionicTrial Trial;

    /// <summary>How far round it the water bears someone who sees it, in tiles.</summary>
    [DataField]
    public float Water = 4f;

    /// <summary>Server only: when it will next answer each psion it has turned away.</summary>
    [DataField]
    public Dictionary<EntityUid, TimeSpan> TurnedAway = new();
}

/// <summary>Someone standing on the water round a shrine. Anyone who can't see the water sees them stand on nothing.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGPsionicAfloatComponent : Component;

/// <summary>An Esper lays a hand on a shrine: a click on it, whatever they hold, or a press with their eyes shut.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicShrineTouchEvent(NetEntity shrine) : EntityEventArgs
{
    public readonly NetEntity Shrine = shrine;
}
