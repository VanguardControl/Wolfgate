using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Undertow;

/// <summary>Another psion as a looking psion sees them: a glow in their own colour.</summary>
[Serializable, NetSerializable]
public readonly record struct WGUndertowGlow(NetEntity Entity, NetEntity Map, Vector2 Position, Color Colour, bool Sunk);

/// <summary>What disturbed the water.</summary>
[Serializable, NetSerializable]
public enum WGUndertowRippleKind : byte
{
    Gunfire,
    Blast,
    Other,
    Death,
}

/// <summary>Noise as weather: where something loud, or a death, happened lately.</summary>
[Serializable, NetSerializable]
public readonly record struct WGUndertowRipple(NetEntity Map, Vector2 Position, float Strength, WGUndertowRippleKind Kind, float Age);

/// <summary>The psions a looking psion can see, sent to them alone about twice a second.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicUndertowSightEvent(List<WGUndertowGlow> glows, Perception.WGFieldSample? field) : EntityEventArgs
{
    public readonly List<WGUndertowGlow> Glows = glows;
    public readonly Perception.WGFieldSample? Field = field;
}

/// <summary>Disturbances near a looking psion, sent to them alone as they happen and when they start to look.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicUndertowRippleEvent(List<WGUndertowRipple> ripples) : EntityEventArgs
{
    public readonly List<WGUndertowRipple> Ripples = ripples;
}
