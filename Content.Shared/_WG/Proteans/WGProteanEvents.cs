using Content.Shared.Actions;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Proteans;

/// <summary>A dormant Protean throws its seed toward the target.</summary>
public sealed partial class WGProteanLurchActionEvent : WorldTargetActionEvent;

/// <summary>Raised on a Protean about to collapse into its seed, before its body or gear moves.</summary>
[ByRefEvent]
public record struct WGProteanCollapsingEvent;

/// <summary>What a Protean looks like as a puddle, picked in the creator.</summary>
[Serializable, NetSerializable]
public enum WGProteanPuddle : byte
{
    Slime,
    Spill,
}
