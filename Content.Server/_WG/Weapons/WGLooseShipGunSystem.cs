using System.Numerics;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared._WG.Weapons;
using Content.Shared.Construction.Components;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server._WG.Weapons;

/// <summary>
/// Lets a crowbar lever a loose ship gun, such as one wedged in a wall, onto a clear tile beside the user. Only for a gun a
/// wrench could unbolt and that is already unbolted, and never onto another ship than the one it lies on.
/// </summary>
public sealed partial class WGLooseShipGunSystem : EntitySystem
{
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    private const string Prying = "Prying";
    private const float Delay = 5f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HardpointAnchorableOnlyComponent, InteractUsingEvent>(OnInteractUsing);
        // A gun stuck inside a wall is out of ordinary reach, which stops at the wall.
        SubscribeLocalEvent<HardpointAnchorableOnlyComponent, RangedInteractEvent>(OnRangedInteract);
        SubscribeLocalEvent<HardpointAnchorableOnlyComponent, WGShipGunFreedDoAfterEvent>(OnFreed);
    }

    private void OnInteractUsing(Entity<HardpointAnchorableOnlyComponent> ent, ref InteractUsingEvent args)
    {
        if (!args.Handled)
            args.Handled = StartFreeing(ent, args.User, args.Used);
    }

    private void OnRangedInteract(Entity<HardpointAnchorableOnlyComponent> ent, ref RangedInteractEvent args)
    {
        if (!args.Handled)
            args.Handled = StartFreeing(ent, args.UserUid, args.UsedUid);
    }

    /// <summary>Starts levering a gun free. False if the tool or the gun is not for this.</summary>
    private bool StartFreeing(EntityUid gun, EntityUid user, EntityUid used)
    {
        if (!TryComp<ToolComponent>(used, out var tool)
            || !_tool.HasQuality(used, Prying, tool)
            || Transform(gun).Anchored
            || !CanReach(gun, user))
            return false;

        if (!CanFree(gun, user, used) || FindTile(gun, user) == null)
            return true;

        // No target: the do-after would check the way to it and stop at the wall the gun is stuck in.
        var doAfter = new DoAfterArgs(EntityManager, user, Delay / tool.SpeedModifier, new WGShipGunFreedDoAfterEvent(), gun, used: used)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            NeedHand = true,
        };
        if (_doAfter.TryStartDoAfter(doAfter))
            _tool.PlayToolSound(used, tool, null);

        return true;
    }

    /// <summary>Whether the user can reach a gun, past whatever it is stuck in.</summary>
    private bool CanReach(EntityUid gun, EntityUid user)
    {
        var stuckIn = _physics.GetEntitiesIntersectingBody(gun, (int) CollisionGroup.Impassable, false);
        return _interaction.InRangeUnobstructed(user, _transform.GetMapCoordinates(gun), predicate: uid => uid == gun || stuckIn.Contains(uid));
    }

    private void OnFreed(Entity<HardpointAnchorableOnlyComponent> ent, ref WGShipGunFreedDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } tool)
            return;

        args.Handled = true;
        TryFree(ent, args.User, tool);
    }

    /// <summary>Moves a loose gun to a clear tile beside the user, if they may and there is one.</summary>
    public bool TryFree(EntityUid gun, EntityUid user, EntityUid tool)
    {
        if (!CanReach(gun, user) || !CanFree(gun, user, tool) || FindTile(gun, user) is not { } tile)
            return false;

        if (TryComp<PullableComponent>(gun, out var pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(gun, pullable);

        _transform.SetCoordinates(gun, tile);
        _physics.SetLinearVelocity(gun, Vector2.Zero);
        _physics.SetAngularVelocity(gun, 0f);
        return true;
    }

    /// <summary>The rule for unbolting a gun: it has to be one a wrench unbolts, and nothing may refuse the attempt.</summary>
    private bool CanFree(EntityUid gun, EntityUid user, EntityUid tool)
    {
        if (Transform(gun).Anchored || _containers.IsEntityInContainer(gun) || !TryComp<AnchorableComponent>(gun, out var anchorable))
            return false;

        var flags = anchorable.Flags;
        if ((flags & AnchorableFlags.Unanchorable) == 0)
            return false;

        var attempt = new UnanchorAttemptEvent(user, tool);
        RaiseLocalEvent(gun, attempt);
        return !attempt.Cancelled;
    }

    /// <summary>
    /// The clear tile beside the user nearest the gun, or null with a popup. It is on the grid the gun lies on; only a gun
    /// adrift in space comes onto the user's.
    /// </summary>
    private EntityCoordinates? FindTile(EntityUid gun, EntityUid user)
    {
        if (Transform(user).GridUid is not { } gridUid
            || !TryComp<MapGridComponent>(gridUid, out var grid)
            || Transform(gun).GridUid is { } on && on != gridUid)
        {
            _popup.PopupEntity(Loc.GetString("wg-loose-ship-gun-other-grid"), gun, user);
            return null;
        }

        var centre = _map.TileIndicesFor(gridUid, grid, Transform(user).Coordinates);
        var gunPos = _transform.GetWorldPosition(gun);
        EntityCoordinates? best = null;
        var bestDistance = float.MaxValue;
        for (var x = -1; x <= 1; x++)
        {
            for (var y = -1; y <= 1; y++)
            {
                var index = centre + new Vector2i(x, y);
                if (index == centre)
                    continue;

                var tile = _map.GetTileRef(gridUid, grid, index);
                if (tile.Tile.IsEmpty || _turf.IsTileBlocked(tile, CollisionGroup.MachineMask))
                    continue;

                var coordinates = _map.GridTileToLocal(gridUid, grid, index);
                var distance = (_transform.ToMapCoordinates(coordinates).Position - gunPos).LengthSquared();
                if (distance >= bestDistance || !_interaction.InRangeUnobstructed(user, coordinates))
                    continue;

                best = coordinates;
                bestDistance = distance;
            }
        }

        if (best == null)
            _popup.PopupEntity(Loc.GetString("wg-loose-ship-gun-no-room"), gun, user);

        return best;
    }
}
