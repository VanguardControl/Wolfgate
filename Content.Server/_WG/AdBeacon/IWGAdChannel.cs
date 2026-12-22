using Robust.Shared.Player;

namespace Content.Server._WG.AdBeacon;

/// <summary>Delivers adverts to one kind of recipient: a ship's grid or a player's session.</summary>
public interface IWGAdChannel<in TRecipient>
{
    /// <summary>Adds the players who would see the advert now. Asked before payment is taken.</summary>
    void GetReached(WGAdvert advert, TRecipient recipient, HashSet<ICommonSession> reached);

    /// <summary>Shows the recipient an advert that has been paid for.</summary>
    void Deliver(WGAdvert advert, TRecipient recipient);
}

/// <summary>An advert as handed to a channel, with the grid its beacon stands on.</summary>
public readonly record struct WGAdvert(EntityUid Ship, EntityUid Beacon, string Text, bool ShowShip);
