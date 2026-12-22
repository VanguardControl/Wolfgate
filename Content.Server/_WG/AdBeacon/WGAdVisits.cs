using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.Server._WG.AdBeacon;

/// <summary>Everyone one advertiser, a ship or a station's beacon, has reached.</summary>
internal sealed class WGAdvertiserState
{
    public readonly Dictionary<WGAdRecipient, WGAdVisit> Visits = new();

    public EntityCoordinates BeaconPosition;

    public float ShipRange;
    public float PeopleRange;
}

/// <summary>One recipient's current or last stay in range of an advertiser.</summary>
internal sealed class WGAdVisit
{
    public bool InRange { get; private set; } = true;

    /// <summary>Whether this stay hasn't had the advert yet.</summary>
    public bool IsDue => InRange && !_played;

    private bool _played;

    private TimeSpan? _lastPlayed;

    public void Leave()
    {
        InRange = false;
    }

    public void Return(TimeSpan now, TimeSpan cooldown)
    {
        InRange = true;
        _played = OnCooldown(now, cooldown);
    }

    public void Play(TimeSpan now)
    {
        _played = true;
        _lastPlayed = now;
    }

    public bool OnCooldown(TimeSpan now, TimeSpan cooldown)
    {
        return _lastPlayed is { } last && now - last < cooldown;
    }
}

/// <summary>A ship by its grid, or a player by account so that a new body changes nothing.</summary>
internal readonly record struct WGAdRecipient(EntityUid Ship, NetUserId Player)
{
    public bool IsShip => Ship.IsValid();

    public static WGAdRecipient ForShip(EntityUid ship)
    {
        return new WGAdRecipient(ship, default);
    }

    public static WGAdRecipient ForPlayer(NetUserId player)
    {
        return new WGAdRecipient(EntityUid.Invalid, player);
    }
}
