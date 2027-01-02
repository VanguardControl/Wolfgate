using System.Linq;
using Content.Server._WG.Cathedral.Slipway;
using Content.Server._WG.Cathedral.Strange;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.Cathedral.World;

/// <summary>Who is on the Shard, and who has ever stood on it this round.</summary>
public sealed partial class WGCathedralWorldSystem
{
    private static readonly TimeSpan CountEvery = TimeSpan.FromSeconds(1);

    [Dependency] private SharedPopupSystem _popup = default!;

    /// <summary>Everyone who has stood on its ground this round, and those who have since they last came to it.</summary>
    private readonly HashSet<NetUserId> _setFoot = new();
    private readonly HashSet<NetUserId> _ashore = new();
    private readonly HashSet<NetUserId> _here = new();

    /// <summary>The ship each of them was last aboard of there, by its name.</summary>
    private readonly Dictionary<NetUserId, string> _cameBy = new();
    private TimeSpan _nextCount;

    /// <summary>Whether a player has stood on the Shard's ground this round.</summary>
    public bool HasSetFoot(NetUserId user)
    {
        return _setFoot.Contains(user);
    }

    /// <summary>The name of the ship somebody was last aboard of on the Shard, if they came by one.</summary>
    public string? CameBy(EntityUid mob)
    {
        return TryComp<ActorComponent>(mob, out var actor) ? _cameBy.GetValueOrDefault(actor.PlayerSession.UserId) : null;
    }

    /// <summary>Tells the rest of the module of whoever has stepped off a ship onto the Shard, and of whoever has gone.</summary>
    private void CountVisitors(Entity<WGCathedralWorldComponent> world, TimeSpan now)
    {
        if (now < _nextCount || world.Comp.Network == null)
            return;

        _nextCount = now + CountEvery;
        _here.Clear();
        foreach (var (session, mob, outside) in Present())
        {
            if (HasComp<GhostComponent>(mob) || HasComp<WGPilgrimComponent>(mob) || !HasComp<MobStateComponent>(mob))
                continue;

            _here.Add(session.UserId);
            // Aboard a hull that has landed is not on the ground yet.
            var xform = Transform(outside);
            if (!IsAshore(xform))
            {
                if (xform.GridUid is { } hull && Name(hull) is { Length: > 0 } name && !IsTheirs(hull))
                    _cameBy[session.UserId] = name;
                continue;
            }

            // Whoever drives about hasn't set foot on it.
            if (outside != mob || !_ashore.Add(session.UserId))
                continue;

            var arrived = new WGCathedralArrivedEvent(world, session, mob, _setFoot.Add(session.UserId));
            RaiseLocalEvent(ref arrived);
        }

        if (_ashore.Count == 0)
            return;

        foreach (var user in _ashore)
        {
            if (_here.Contains(user))
                continue;

            var left = new WGCathedralLeftEvent(world, user);
            RaiseLocalEvent(ref left);
        }

        _ashore.IntersectWith(_here);
    }

    /// <summary>Whether a hull is one that nobody can have come by: the Convoy's, the Mirror Dock's, or one that was put together at the steeple and is still tied up there.</summary>
    private bool IsTheirs(EntityUid hull)
    {
        return HasComp<WGConvoyShipComponent>(hull) || HasComp<WGMirrorShipComponent>(hull)
            || TryGetGround(out var ground) && CompOrNull<WGSlipwayComponent>(ground)?.Moored.Any(ship => ship.Grid == hull) == true;
    }

    /// <summary>Whether somebody stands on the Shard itself, its upper storeys and crypts among it, and not aboard a hull that is there.</summary>
    public bool IsAshore(TransformComponent xform)
    {
        return xform.GridUid is { } grid && (grid == xform.MapUid
            || TryGetGround(out var ground) && ground.Value.Comp.Decks.ContainsValue(grid));
    }

    /// <summary>Shows somebody a line, or everybody in a vehicle. Whoever looks out of one doesn't see what is over their own head.</summary>
    public void Show(EntityUid who, string text, PopupType type = PopupType.Small)
    {
        if (TryComp<VehicleInteriorComponent>(who, out var vehicle))
        {
            foreach (var inside in vehicle.Passengers)
            {
                Show(inside, text, type);
            }
        }
        else if (Outside(who) != who)
            _popup.PopupCursor(text, who, type);
        else
            _popup.PopupEntity(text, who, who, type);
    }

    private void ForgetVisitors()
    {
        _setFoot.Clear();
        _ashore.Clear();
        _here.Clear();
        _cameBy.Clear();
    }
}

/// <summary>Raised broadcast as a player steps onto the Shard's ground, once for each visit.</summary>
[ByRefEvent]
public readonly record struct WGCathedralArrivedEvent(Entity<WGCathedralWorldComponent> World, ICommonSession Session, EntityUid Mob, bool FirstTime);

/// <summary>Raised broadcast once a player who had set foot on the Shard is no longer on it.</summary>
[ByRefEvent]
public readonly record struct WGCathedralLeftEvent(Entity<WGCathedralWorldComponent> World, NetUserId User);
