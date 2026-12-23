using System.Linq;
using Content.Server._WG.Planets.Hop;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.Database;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Robust.Server.Physics;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Map.Events;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics.Joints;
using Robust.Shared.Player;

namespace Content.Server._WG.DockingTube;

// What ends a passage before its crew takes it in: damage, a load on the dock, a jump, a hull split or a save.
public sealed partial class WGDockingTubeSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ShuttleSystem _shuttles = default!;

    /// <summary>Set when a piece, a tile or a housing may be gone; the next update looks at every passage that is out.</summary>
    private bool _checkAll;

    /// <summary>Grids that may hold passage floor whose tube is gone.</summary>
    private readonly HashSet<EntityUid> _sweep = new();

    private void InitializeTearing()
    {
        SubscribeLocalEvent<WGDockingTubeComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGDockingTubeComponent, EntityTerminatingEvent>(OnHousingGone);
        SubscribeLocalEvent<WGDockingTubeComponent, AnchorStateChangedEvent>(OnHousingAnchor);
        SubscribeLocalEvent<WGDockingTubePartComponent, EntityTerminatingEvent>(OnPartGone);
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
        SubscribeLocalEvent<GridSplitEvent>(OnGridSplit);
        SubscribeLocalEvent<BeforeSerializationEvent>(OnBeforeSave);
        SubscribeLocalEvent<WGPlanetHopAttemptEvent>(OnHopAttempt);
        SubscribeLocalEvent<FTLComponent, ComponentStartup>(OnJumpSpool);
    }

    /// <summary>A ship saved while something stood in the hatch comes back with it open.</summary>
    private void OnStartup(Entity<WGDockingTubeComponent> ent, ref ComponentStartup args)
    {
        if (!IsShut(ent))
            Activate(ent, ent.Comp.WatchTime);
    }

    /// <summary>Tears off every passage of a grid, for something about to take the hull apart.</summary>
    public void TearAll(EntityUid grid)
    {
        foreach (var tube in OutOn(uid => uid == grid))
        {
            Tear(tube, "wg-docking-tube-torn-hit");
        }
    }

    /// <summary>
    /// Tears off every passage of the ships about to jump together, and any other ship's passage docked to one of them,
    /// while they are still where they were.
    /// </summary>
    public void TearForJump(EntityUid ship)
    {
        if (_out.Count == 0)
            return;

        foreach (var tube in JumpingWith(ship))
        {
            Tear(tube, "wg-docking-tube-torn-jump");
        }
    }

    private void OnJumpSpool(Entity<FTLComponent> ent, ref ComponentStartup args)
    {
        if (_out.Count == 0 || !HasComp<MapGridComponent>(ent))
            return;

        foreach (var tube in JumpingWith(ent))
        {
            Warn(tube, "wg-docking-tube-warn-jump");
        }
    }

    private List<Entity<WGDockingTubeComponent>> JumpingWith(EntityUid ship)
    {
        var group = new HashSet<EntityUid>();
        _shuttles.GetAllDockedShuttles(ship, group);
        return OutOn(group.Contains, true);
    }

    /// <summary>The passages that are out on a grid that matches, or also those docked to one.</summary>
    private List<Entity<WGDockingTubeComponent>> OutOn(Predicate<EntityUid> match, bool docked = false)
    {
        var tubes = new List<Entity<WGDockingTubeComponent>>();
        foreach (var uid in _out)
        {
            if (!TryComp<WGDockingTubeComponent>(uid, out var comp))
                continue;

            if (Transform(uid).GridUid is { } own && match(own) || docked && DockedGrid(comp) is { } other && match(other))
                tubes.Add((uid, comp));
        }

        return tubes;
    }

    private EntityUid? DockedGrid(WGDockingTubeComponent comp)
    {
        return comp.FittedPort is { } port && TryComp<DockingComponent>(port, out var docking) && docking.DockedWith is { } with
            ? Transform(with).GridUid
            : null;
    }

    private void OnHopAttempt(ref WGPlanetHopAttemptEvent args)
    {
        var ship = args.Uid;
        if (args.Cancelled || OutOn(uid => uid == ship, true).Count == 0)
            return;

        args.Cancelled = true;
        args.Reason = Loc.GetString("wg-docking-tube-refuse-hop");
    }

    /// <summary>A saved ship never has a passage out. A lone item being saved is no business of its ship's.</summary>
    private void OnBeforeSave(BeforeSerializationEvent args)
    {
        foreach (var uid in _out.ToArray())
        {
            if (!TryComp<WGDockingTubeComponent>(uid, out var comp))
                continue;

            var xform = Transform(uid);
            if (xform.GridUid is { } grid && args.Entities.Contains(grid) || xform.MapUid is { } map && args.Entities.Contains(map))
                Stow((uid, comp));
        }
    }

    private void OnPartGone(Entity<WGDockingTubePartComponent> ent, ref EntityTerminatingEvent args)
    {
        _checkAll |= _out.Count > 0;
        _portsChanged |= HasComp<DockingComponent>(ent);
    }

    private void OnHousingAnchor(Entity<WGDockingTubeComponent> ent, ref AnchorStateChangedEvent args)
    {
        _checkAll |= _out.Count > 0;
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        if (_out.Count == 0 || _checkAll)
            return;

        var floor = FloorType;
        foreach (var change in args.Changes)
        {
            if (change.OldTile.TypeId != floor)
                continue;

            _checkAll = true;
            return;
        }
    }

    private void OnGridSplit(ref GridSplitEvent args)
    {
        if (_out.Count == 0)
            return;

        _checkAll = true;
        _sweep.Add(args.Grid);
        _sweep.UnionWith(args.NewGrids);
    }

    /// <summary>However a housing goes, its passage is torn off with it. The floor is taken up on the next update.</summary>
    private void OnHousingGone(Entity<WGDockingTubeComponent> ent, ref EntityTerminatingEvent args)
    {
        if (Transform(ent).GridUid is { } grid)
        {
            if (TerminatingOrDeleted(grid))
            {
                _out.Remove(ent);
                return;
            }

            ReleaseReserve(ent);
            _sweep.Add(grid);
        }

        // Paused, it is on a sold or doomed hull that is being deleted piece by piece.
        if (_out.Contains(ent) && !Paused(ent))
        {
            AnnounceTear(ent, "wg-docking-tube-torn-hit");
            UndockPort(ent.Comp);
        }

        _out.Remove(ent);

        foreach (var part in Parts(ent.Comp))
        {
            if (Transform(part).GridUid is { } partGrid)
                _sweep.Add(partGrid);
            QueueDel(part);
        }
    }

    private List<EntityUid> Parts(WGDockingTubeComponent comp)
    {
        var parts = comp.Sections.Where(uid => !TerminatingOrDeleted(uid)).ToList();
        if (comp.FittedPort is { } port && !TerminatingOrDeleted(port))
            parts.Add(port);
        return parts;
    }

    /// <summary>Tears passages that lost a piece since the last update, and clears up after housings that are gone.</summary>
    private void CheckBroken()
    {
        if (_checkAll)
        {
            _checkAll = false;
            foreach (var uid in _out.ToArray())
            {
                if (!TryComp<WGDockingTubeComponent>(uid, out var comp) || IsWhole((uid, comp)))
                    continue;

                // On a hull being deleted piece by piece, what is in the passage goes with the hull.
                if (Paused(uid))
                    _checkAll = true;
                else
                    Tear((uid, comp), "wg-docking-tube-torn-hit");
            }
        }

        if (_sweep.Count == 0)
            return;

        var grids = _sweep.ToArray();
        _sweep.Clear();
        foreach (var grid in grids)
        {
            if (!TerminatingOrDeleted(grid) && Paused(grid))
                _sweep.Add(grid);
            else
                SweepFloor(grid);
        }
    }

    private bool IsWhole(Entity<WGDockingTubeComponent> ent)
    {
        if (!TryGetMount(ent, out var mount))
            return false;

        var floor = FloorType;
        for (var i = 1; i <= ent.Comp.Sections.Count; i++)
        {
            if (!Stands(ent.Comp.Sections[i - 1]) || !_maps.TryGetTile(mount.GridComp, mount.Tile(i), out var tile) || tile.TypeId != floor)
                return false;
        }

        return ent.Comp.FittedPort is not { } port || Stands(port);

        bool Stands(EntityUid part)
        {
            return !TerminatingOrDeleted(part) && Transform(part) is { Anchored: true } xform && xform.GridUid == mount.Grid;
        }
    }

    /// <summary>
    /// Looks at a passage that is out: docked, whether the ships pull on it more than it holds; not docked, whether its
    /// port has shut. An overloaded one warns first and tears at the next look.
    /// </summary>
    private void Watch(Entity<WGDockingTubeComponent> ent)
    {
        var comp = ent.Comp;
        comp.NextStep = _timing.CurTime + comp.WatchTime;
        if (comp.FittedPort is not { } port || !TryComp<DockingComponent>(port, out var docking))
        {
            _checkAll = true;
            return;
        }

        if (!docking.Docked)
        {
            comp.Strained = false;
            TryShut(port);
            if (IsShut(port))
                RemComp<WGDockingTubeActiveComponent>(ent);
            return;
        }

        if (_timing.CurTime < comp.WatchFrom)
            return;

        if (!comp.Settled)
        {
            Settle(docking);
            comp.Settled = true;
            return;
        }

        if (!IsOverloaded(comp, docking))
        {
            comp.Strained = false;
            Ease(comp, docking);
            return;
        }

        if (comp.Strained)
        {
            Tear(ent, "wg-docking-tube-torn-pull");
            return;
        }

        comp.Strained = true;
        Warn(ent, "wg-docking-tube-warn-pull");
    }

    private bool IsOverloaded(WGDockingTubeComponent comp, DockingComponent docking)
    {
        if (docking.DockJoint is not WeldJoint joint
            || !TryComp<PhysicsComponent>(joint.BodyAUid, out var bodyA)
            || !TryComp<PhysicsComponent>(joint.BodyBUid, out var bodyB)
            || !bodyA.Awake && !bodyB.Awake)
            return false;

        if (joint.GetReactionForce(StepRate()).Length() > comp.TearForce)
            return true;

        var turned = new Angle(Turn(joint) - joint.ReferenceAngle);
        return Math.Abs(Angle.ShortestDistance(turned, Angle.Zero).Degrees) > TurnLimit(comp, joint, bodyA, bodyB);
    }

    private double Turn(WeldJoint joint)
    {
        return _transform.GetWorldRotation(joint.BodyBUid).Theta - _transform.GetWorldRotation(joint.BodyAUid).Theta;
    }

    /// <summary>
    /// Takes how the two hulls lie now as the dock's rest. Ships dock up to 15 degrees askew and are then pressed flush,
    /// which would leave the dock's spring loaded for as long as they stay.
    /// </summary>
    private void Settle(DockingComponent docking)
    {
        if (docking.DockJoint is WeldJoint joint)
            joint.ReferenceAngle = (float) Turn(joint);
    }

    /// <summary>Moves the dock's rest a little towards how the two hulls lie now.</summary>
    private void Ease(WGDockingTubeComponent comp, DockingComponent docking)
    {
        if (docking.DockJoint is not WeldJoint joint)
            return;

        var most = MathHelper.DegreesToRadians(comp.EaseAngle);
        var off = (float) Angle.ShortestDistance(new Angle(joint.ReferenceAngle), new Angle(Turn(joint))).Theta;
        joint.ReferenceAngle += Math.Clamp(off, -most, most);
    }

    /// <summary>
    /// How far one ship may turn against the other, in degrees. The dock's spring is set by the ships' mass alone, so its
    /// swing after a leftover spin grows with their inertia about the port: about 6 degrees for a small shuttle and 45
    /// for a capital ship, at <see cref="WGDockingTubeComponent.DockSpin"/>.
    /// </summary>
    private static float TurnLimit(WGDockingTubeComponent comp, WeldJoint joint, PhysicsComponent bodyA, PhysicsComponent bodyB)
    {
        var inverseMass = bodyA.InvMass + bodyB.InvMass;
        if (inverseMass <= 0f || joint.Stiffness <= 0f)
            return comp.TearAngle;

        var give = Give(bodyA, joint.LocalAnchorA) + Give(bodyB, joint.LocalAnchorB);
        if (give <= 0f)
            return comp.TearAngle;

        var swing = comp.DockSpin / MathF.Sqrt(give * joint.Stiffness);
        return MathF.Max(comp.TearAngle, MathF.Min(swing, comp.MaxTearAngle));

        // Inverse inertia about the port, with the mass that swings on it. None for a hull that can't move.
        float Give(PhysicsComponent body, System.Numerics.Vector2 anchor)
        {
            return body.InvMass <= 0f || body.InvI <= 0f
                ? 0f
                : 1f / (1f / body.InvI + (anchor - body.LocalCenter).LengthSquared() / inverseMass);
        }
    }

    /// <summary>Physics steps a second, which turns a joint's last impulse into a force.</summary>
    private float StepRate()
    {
        float rate = _timing.TickRate;
        return rate * MathF.Max(1f, MathF.Ceiling(_cfg.GetCVar(CVars.TargetMinimumTickrate) / rate));
    }

    /// <summary>Tells everyone in the passage, and anyone at the hatch, that it is about to go.</summary>
    private void Warn(Entity<WGDockingTubeComponent> ent, string message)
    {
        var text = Loc.GetString(message);
        _popup.PopupEntity(text, ent, PopupType.LargeCaution);
        TellInside(ent, text);
    }

    private void TellInside(Entity<WGDockingTubeComponent> ent, string text)
    {
        if (!TryGetMount(ent, out var mount))
            return;

        for (var i = 1; i <= ent.Comp.Sections.Count; i++)
        {
            _found.Clear();
            _lookup.GetLocalEntitiesIntersecting(mount.Grid, mount.Tile(i), _found, 0f, LookupFlags.Uncontained, mount.GridComp);
            foreach (var uid in _found)
            {
                if (HasComp<ActorComponent>(uid))
                    _popup.PopupEntity(text, uid, uid, PopupType.LargeCaution);
            }
        }
    }

    /// <summary>
    /// Rips the passage off: the ships come apart, its pieces and floor are gone, and whoever and whatever was in it is
    /// in space. The housing has to be welded before it goes out again.
    /// </summary>
    private void Tear(Entity<WGDockingTubeComponent> ent, string message)
    {
        if (!_out.Contains(ent))
            return;

        AnnounceTear(ent, message);
        ent.Comp.Torn = true;
        Dismantle(ent);
        Activate(ent, ent.Comp.WatchTime);
    }

    /// <summary>Tells everyone in and near a passage that it has torn, and logs it. Said at a spot, as the housing may be gone too.</summary>
    private void AnnounceTear(Entity<WGDockingTubeComponent> ent, string message)
    {
        var text = Loc.GetString(message);
        var coords = Transform(ent).Coordinates;
        TellInside(ent, text);
        _popup.PopupCoordinates(text, coords, PopupType.LargeCaution);
        _audio.PlayPvs(ent.Comp.TearSound, coords);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(ent):tube} was torn off ({message})");
    }

    private void UndockPort(WGDockingTubeComponent comp)
    {
        if (comp.FittedPort is { } port && TryComp<DockingComponent>(port, out var docking))
            _docking.Undock((port, docking));
    }

    /// <summary>Takes the passage in at once, with its air kept and what was in it moved into the ship.</summary>
    private void Stow(Entity<WGDockingTubeComponent> ent)
    {
        if (TryGetMount(ent, out var mount))
        {
            var inboard = _maps.GridTileToLocal(mount.Grid, mount.GridComp, InboardTile(mount));
            foreach (var uid in Inside(mount, 1, ent.Comp.Sections.Count))
            {
                var xform = Transform(uid);
                if (xform.Anchored)
                    _transform.Unanchor(uid, xform);
                _transform.SetCoordinates(uid, inboard);
            }

            if (ent.Comp.FittedPort != null)
                TakeAirBack(ent.Comp, mount);
        }

        Dismantle(ent);
        Activate(ent, ent.Comp.WatchTime);
    }

    /// <summary>The tile behind the hatch if there is room on it, else the hatch's own.</summary>
    private Vector2i InboardTile(Mount mount)
    {
        var behind = mount.Tile(-1);
        if (!HasFloor(mount.GridComp, behind))
            return mount.Base;

        foreach (var uid in _maps.GetAnchoredEntities(mount.Grid, mount.GridComp, behind))
        {
            if (TryComp<PhysicsComponent>(uid, out var body) && body is { CanCollide: true, Hard: true })
                return mount.Base;
        }

        return behind;
    }

    /// <summary>Undocks the port, deletes the pieces, takes up the floor and shuts the hatch.</summary>
    private void Dismantle(Entity<WGDockingTubeComponent> ent)
    {
        var comp = ent.Comp;
        UndockPort(comp);

        var grids = new HashSet<EntityUid>();
        if (Transform(ent).GridUid is { } own)
            grids.Add(own);

        var parts = Parts(comp);
        comp.Sections.Clear();
        comp.FittedPort = null;
        comp.Strained = false;
        comp.State = WGDockingTubeState.Stowed;
        _out.Remove(ent);

        foreach (var part in parts)
        {
            if (Transform(part).GridUid is { } grid)
                grids.Add(grid);
            Del(part);
        }

        foreach (var grid in grids)
        {
            SweepFloor(grid);
        }

        _hatches.SetLocked(ent, true);
        TryShut(ent);
    }
}
