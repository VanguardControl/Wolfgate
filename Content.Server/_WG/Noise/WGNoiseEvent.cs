using Robust.Shared.Map;

namespace Content.Server._WG.Noise;

/// <summary>What made a noise. Speech is never one.</summary>
[Flags]
public enum WGNoiseKind : byte
{
    None = 0,
    Gunfire = 1 << 0,
    Blast = 1 << 1,
    Machine = 1 << 2,
    Device = 1 << 3,
}

/// <summary>
/// Raised broadcast when something loud happens. <paramref name="Range"/> is how far it carries, and
/// <paramref name="Strength"/> how loud it is at its source, where one gunshot is about a third.
/// </summary>
[ByRefEvent]
public readonly record struct WGNoiseEvent(
    MapCoordinates At,
    float Range,
    float Strength,
    WGNoiseKind Kind,
    EntityUid? Source = null,
    EntityUid? User = null,
    MapCoordinates? Toward = null);
