using Content.Server.Administration.Managers;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.NpcCrew.Components;
using Content.Server.NPC.HTN;
using Content.Server.Shuttles.Events;
using Content.Shared._Goobstation.Construction;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Cleanup;
using Content.Shared._WG.Drydock;
using Content.Shared.Construction.Components;
using Content.Shared.Ghost;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Projectiles;
using Robust.Shared.Console;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Placement;
using Robust.Shared.Player;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cleanup;

/// <summary>
/// Marks the hulls staff made or worked on and those a player built on, for good; and those something came aboard from
/// elsewhere or a player's ship docked to, as visited.
/// </summary>
public sealed partial class WGHullSweepSystem
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IConsoleHost _console = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<MetaDataComponent> _metaQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<WGHullTouchedComponent> _touchedQuery = default!;

    /// <summary>How long an admin ghost has to stay on a hull before it counts as theirs.</summary>
    public static readonly TimeSpan AdminStay = TimeSpan.FromSeconds(20);

    /// <summary>The hull each admin ghost is on, and since when.</summary>
    private readonly Dictionary<EntityUid, (EntityUid Grid, TimeSpan Since)> _adminStays = new();

    /// <summary>The tick a command by staff or the console last ran in; a grid made in that tick is taken for its work.</summary>
    private GameTick _staffTick;

    private void InitializeTouch()
    {
        SubscribeLocalEvent<GridInitializeEvent>(OnGridInitialize);
        SubscribeLocalEvent<PlacementEntityEvent>(OnPlacedEntity);
        SubscribeLocalEvent<PlacementTileEvent>(OnPlacedTiles);
        SubscribeLocalEvent<GhostComponent, ContactInteractionEvent>(OnGhostContact);
        SubscribeLocalEvent<EntParentChangedMessage>(OnParentChanged);
        SubscribeLocalEvent<DockEvent>(OnDock);
        SubscribeLocalEvent<MapGridComponent, WGBuiltOnEvent>(OnBuiltOn);
        SubscribeLocalEvent<ActorComponent, ConstructedEvent>(OnConstructed);
        SubscribeLocalEvent<FlatpackComponent, WGFlatpackUnpackedEvent>(OnUnpacked);
        SubscribeLocalEvent<AnchorableComponent, UserAnchoredEvent>(OnAnchored);
        _console.AnyCommandExecuted += OnCommand;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _console.AnyCommandExecuted -= OnCommand;
    }

    /// <summary>
    /// Marks a hull as visited, so the sweep leaves it longer once everybody has gone. With <paramref name="lasting"/> the
    /// sweep never takes it: for what makes a hull for staff or a player, or turns it into somebody's.
    /// </summary>
    public void MarkTouched(EntityUid grid, bool lasting = false)
    {
        if (_touchedQuery.TryComp(grid, out var mark))
        {
            mark.Lasting |= lasting;
            return;
        }

        if (!TerminatingOrDeleted(grid))
            EnsureComp<WGHullTouchedComponent>(grid).Lasting = lasting;
    }

    /// <summary>Marks the hull a player put something up on by hand, with an RCD or with a ship repair tool.</summary>
    private void OnBuiltOn(Entity<MapGridComponent> ent, ref WGBuiltOnEvent args)
    {
        if (HasComp<ActorComponent>(args.User))
            MarkTouched(ent, lasting: true);
    }

    /// <summary>Marks the hull a player put a structure up on from the construction menu. An item made there isn't one.</summary>
    private void OnConstructed(Entity<ActorComponent> ent, ref ConstructedEvent args)
    {
        if (!HasComp<ItemComponent>(args.Entity) && _xformQuery.TryComp(args.Entity, out var xform) && xform.GridUid is { } grid)
            MarkTouched(grid, lasting: true);
    }

    /// <summary>Marks the hull a flatpack was unpacked on. Only players unpack them.</summary>
    private void OnUnpacked(Entity<FlatpackComponent> ent, ref WGFlatpackUnpackedEvent args)
    {
        if (_xformQuery.TryComp(args.Spawned, out var xform) && xform.GridUid is { } grid)
            MarkTouched(grid, lasting: true);
    }

    /// <summary>Marks the hull a player bolted something down on.</summary>
    private void OnAnchored(Entity<AnchorableComponent> ent, ref UserAnchoredEvent args)
    {
        if (HasComp<ActorComponent>(args.User) && _xformQuery.TryComp(ent, out var xform) && xform.GridUid is { } grid)
            MarkTouched(grid, lasting: true);
    }

    private void MarkBuilt(EntityCoordinates where)
    {
        if (where.IsValid(EntityManager) && _transform.GetGrid(where) is { } grid)
            MarkTouched(grid, lasting: true);
    }

    /// <summary>Marks both hulls of a docking a player ordered from a helm, whoever the ships belong to and wherever that player is.</summary>
    public void MarkDocked(EntityUid? ship, EntityUid? target)
    {
        if (ship is not { } a || target is not { } b)
            return;

        MarkTouched(a);
        MarkTouched(b);
    }

    /// <summary>
    /// Marks both hulls when an owned ship docks by any other way, such as a jump. An NPC ship's docking marks nothing, as
    /// the event doesn't say which of the two came to the other.
    /// </summary>
    private void OnDock(DockEvent args)
    {
        if (!IsNpcShip(args.GridAUid) && !IsNpcShip(args.GridBUid) && (IsOwned(args.GridAUid) || IsOwned(args.GridBUid)))
            MarkDocked(args.GridAUid, args.GridBUid);
    }

    private bool IsNpcShip(EntityUid grid)
    {
        return (HasComp<WGEncounterGridComponent>(grid) || HasComp<WGCrewShipProfileComponent>(grid)) && !HasComp<ShuttleDeedComponent>(grid);
    }

    /// <summary>Raised just before a command runs, so what it loads comes later in the same tick.</summary>
    private void OnCommand(IConsoleShell shell, string name, string argStr, string[] args)
    {
        if (shell.Player is not { } player || _admins.IsAdmin(player, includeDeAdmin: true))
            _staffTick = _timing.CurTick;
    }

    private void OnGridInitialize(GridInitializeEvent args)
    {
        if (_staffTick == _timing.CurTick)
            MarkTouched(args.EntityUid, lasting: true);
    }

    /// <summary>Only staff and mappers can use the placement tools.</summary>
    private void OnPlacedEntity(PlacementEntityEvent args)
    {
        foreach (var (_, coordinates) in args.Entities)
        {
            MarkBuilt(coordinates);
        }
    }

    private void OnPlacedTiles(PlacementTileEvent args)
    {
        foreach (var (grid, _, indices) in args.Grids)
        {
            if (indices.Count > 0)
                MarkTouched(grid, lasting: true);
        }
    }

    /// <summary>An admin ghost used something. Any other ghost can't.</summary>
    private void OnGhostContact(Entity<GhostComponent> ent, ref ContactInteractionEvent args)
    {
        if (ent.Comp.CanGhostInteract && _xformQuery.TryComp(args.Other, out var xform) && xform.GridUid is { } grid)
            MarkTouched(grid, lasting: true);
    }

    /// <summary>Marks the hull an admin ghost has stayed on for long enough; one just passing through marks nothing.</summary>
    private void NoteAdminGhost(EntityUid uid, GhostComponent ghost)
    {
        if (!ghost.CanGhostInteract)
            return;

        if (!_xformQuery.TryComp(uid, out var xform) || xform.GridUid is not { } grid)
        {
            _adminStays.Remove(uid);
            return;
        }

        if (!_adminStays.TryGetValue(uid, out var stay) || stay.Grid != grid)
        {
            _adminStays[uid] = (grid, _timing.CurTime);
            return;
        }

        if (_timing.CurTime - stay.Since >= AdminStay)
            MarkTouched(grid);
    }

    /// <summary>
    /// Marks a hull once an item, or something that can be dragged such as a crate, comes to lie on it from off the hull:
    /// thrown, dropped, delivered or drifted there.
    /// </summary>
    // Raised for every entity that changes hands, so it goes from the cheapest check to the dearest. Most grids things
    // move about on are marked already, and stop at the second.
    private void OnParentChanged(ref EntParentChangedMessage args)
    {
        // Spawned there or brought out of nullspace, as everything a hull is loaded with is.
        if (args.OldParent is not { } old || !old.IsValid() || old == args.Transform.ParentUid)
            return;

        var grid = args.Transform.ParentUid;
        if (_touchedQuery.HasComp(grid) || !_gridQuery.HasComp(grid))
            return;

        // A piece that breaks off takes what lay on it along; whether it is somebody's comes from the hull it was.
        if (!_metaQuery.TryComp(grid, out var meta)
            || meta.EntityLifeStage >= EntityLifeStage.Terminating
            || meta.CreationTick == _timing.CurTick)
            return;

        // Taken out of a locker aboard, or let go by one of the hull's own crew.
        if (_xformQuery.TryComp(old, out var oldXform) && oldXform.GridUid == grid)
            return;

        var uid = args.Entity;
        if (!HasComp<ItemComponent>(uid) && !HasComp<PullableComponent>(uid)
            || HasComp<ProjectileComponent>(uid)
            || HasComp<TimedDespawnComponent>(uid)
            || HasComp<HTNComponent>(uid))
            return;

        MarkTouched(grid);
    }
}
