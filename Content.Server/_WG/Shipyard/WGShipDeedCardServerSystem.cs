using Content.Server._WG.ShipAccess;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.Shipyard;
using Robust.Shared.Player;

namespace Content.Server._WG.Shipyard;

/// <summary>Deletes a deed card once its deed is off it, and takes a ship's registration off an owner who gives it up.</summary>
public sealed partial class WGShipDeedCardServerSystem : EntitySystem
{
    [Dependency] private WGShipAccessServerSystem _access = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShuttleDeedComponent, ComponentRemove>(OnDeedRemoved);
        SubscribeLocalEvent<ShipDeedUnassignedEvent>(OnUnassigned);
    }

    /// <summary>A sold, given up, moved or revoked deed leaves a blank card that is good for nothing.</summary>
    private void OnDeedRemoved(Entity<ShuttleDeedComponent> ent, ref ComponentRemove args)
    {
        if (HasComp<WGShipDeedCardComponent>(ent) && !TerminatingOrDeleted(ent))
            QueueDel(ent);
    }

    private void OnUnassigned(ref ShipDeedUnassignedEvent args)
    {
        if (!TryComp<ActorComponent>(args.Actor, out var actor) || !TryComp<WGShipAccessComponent>(args.Shuttle, out var comp))
            return;

        var ship = new Entity<WGShipAccessComponent>(args.Shuttle, comp);
        if (_access.RemoveOwnerUser(ship, actor.PlayerSession.UserId))
            _access.OwnersChanged(ship);
    }
}
