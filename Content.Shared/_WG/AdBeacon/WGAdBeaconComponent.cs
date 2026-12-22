using Robust.Shared.Serialization;

namespace Content.Shared._WG.AdBeacon;

/// <summary>A machine that plays an advert for its ship or shop to ships and people who come into range.</summary>
[RegisterComponent]
public sealed partial class WGAdBeaconComponent : Component
{
    /// <summary>The advert, as plain text.</summary>
    [DataField]
    public string Text = string.Empty;

    /// <summary>Who the advert is played to.</summary>
    [DataField]
    public WGAdAudience Audience = WGAdAudience.Both;

    /// <summary>Metres the advert reaches ships.</summary>
    [DataField]
    public float ShipRange = WGAdBeaconCVars.ShipRange.DefaultValue;

    /// <summary>Metres the advert reaches people.</summary>
    [DataField]
    public float PeopleRange = WGAdBeaconCVars.PeopleRange.DefaultValue;

    /// <summary>Whether the advert carries the ship's name and coordinates.</summary>
    [DataField]
    public bool ShowShip;

    /// <summary>Whether the beacon is switched on. Set it through <c>WGAdBeaconSystem.TrySetEnabled</c>.</summary>
    [DataField]
    public bool Enabled;
}

/// <summary>Who an advert is played to.</summary>
[Flags, Serializable, NetSerializable]
public enum WGAdAudience : byte
{
    Ships = 1 << 0,
    People = 1 << 1,
    Both = Ships | People,
}
