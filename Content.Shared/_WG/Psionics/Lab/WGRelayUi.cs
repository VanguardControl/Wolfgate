using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Lab;

/// <summary>The observer's read-only instrument. There is no identity or character data on this channel.</summary>
[Serializable, NetSerializable]
public enum WGRelayUiKey : byte
{
    Trace,
}

/// <summary>Half-second bins of noise percentage and recent local discharges.</summary>
[Serializable, NetSerializable]
public sealed class WGRelayState : BoundUserInterfaceState
{
    public byte[] Noise = Array.Empty<byte>();
    public byte[] Casts = Array.Empty<byte>();
    public int LiveCoils;
    public int TotalCoils;
    public bool Hunt;
    public int Mats;
    public int Recording;
    public string? Reading;
}
