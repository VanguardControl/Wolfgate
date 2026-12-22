using System.Diagnostics.CodeAnalysis;
using Content.Server.CartridgeLoader;
using Content.Shared._WG.AdBeacon;
using Content.Shared._WG.Cyborgs;
using Content.Shared._WG.Newbie;
using Content.Shared.CartridgeLoader;
using Content.Shared.Mobs.Systems;
using Content.Shared.PDA;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.AdBeacon;

/// <summary>Shows ships' adverts to people as PDA notifications.</summary>
public sealed partial class WGPdaAdvertSystem : EntitySystem, IWGAdChannel<ICommonSession>
{
    [Dependency] private CartridgeLoaderSystem _cartridgeLoader = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private WGAdBeaconSystem _ads = default!;
    [Dependency] private WGNewbieSystem _newbie = default!;

    public override void Initialize()
    {
        base.Initialize();

        _ads.PeopleChannel = this;
    }

    public void GetReached(WGAdvert advert, ICommonSession recipient, HashSet<ICommonSession> reached)
    {
        if (TryGetPda(recipient, out _))
            reached.Add(recipient);
    }

    public void Deliver(WGAdvert advert, ICommonSession recipient)
    {
        if (!TryGetPda(recipient, out var pda))
            return;

        // A notification escapes its message but not its header, and players write ship names.
        _cartridgeLoader.SendNotification(pda.Value, FormattedMessage.EscapeText(GetHeader(advert)), advert.Text);
    }

    private string GetHeader(WGAdvert advert)
    {
        var name = Name(advert.Ship);
        if (!_ads.NamesShip(advert) || string.IsNullOrWhiteSpace(name))
            return Loc.GetString("wg-ad-broadcast-anonymous");

        var position = _ads.GetPosition(advert);
        return Loc.GetString("wg-ad-pda-sender",
            ("ship", _newbie.TagShipName(advert.Ship, name)),
            ("x", MathF.Round(position.X)),
            ("y", MathF.Round(position.Y)));
    }

    /// <summary>Finds a PDA that shows a living player its notifications: a cyborg's own, or one not in a bag.</summary>
    private bool TryGetPda(ICommonSession session, [NotNullWhen(true)] out EntityUid? pda)
    {
        pda = null;
        if (session.AttachedEntity is not { } body || _mobState.IsDead(body))
            return false;

        if (HasComp<WGBorgPdaComponent>(body) && NotificationsOn(body))
        {
            pda = body;
            return true;
        }

        if (!TryComp<ContainerManagerComponent>(body, out var containers))
            return false;

        foreach (var container in _containers.GetAllContainers(body, containers))
        {
            foreach (var item in container.ContainedEntities)
            {
                if (!HasComp<PdaComponent>(item) || !NotificationsOn(item))
                    continue;

                pda = item;
                return true;
            }
        }

        return false;
    }

    private bool NotificationsOn(EntityUid pda)
    {
        return TryComp<CartridgeLoaderComponent>(pda, out var loader) && loader.NotificationsEnabled;
    }
}
