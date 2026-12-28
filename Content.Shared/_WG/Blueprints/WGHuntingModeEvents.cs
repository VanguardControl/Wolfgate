using Robust.Shared.Serialization;

namespace Content.Shared._WG.Blueprints;

/// <summary>Tells a client whether technology is recovered by pattern hunts: when that changes, and once on joining.</summary>
[Serializable, NetSerializable]
public sealed class WGHuntingModeEvent(bool hunting) : EntityEventArgs
{
    public readonly bool Hunting = hunting;
}

/// <summary>Raised, by ref and broadcast, on the server and on each client once <c>SharedResearchSystem.WGHunting</c> has changed there.</summary>
[ByRefEvent]
public readonly record struct WGHuntingModeChangedEvent(bool Hunting);
