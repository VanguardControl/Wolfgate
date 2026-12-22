using System.Linq;
using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Proteans;
using Content.Shared.Administration.Logs;
using Content.Shared.Atmos;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Proteans;

/// <summary>
/// Plugging a hull breach: a Protean pours part of itself over a missing tile, or against the open side of a floor, and it
/// holds air until something solid takes its place or its time is up (<see cref="WGProteanPatchComponent"/>). The patch is
/// a tile of its own over a hole, so it can be walked on and plating goes straight over it, with an entity on it that keeps
/// the time and closes the sides that face space.
/// </summary>
public sealed partial class WGProteanPlugSystem : EntitySystem
{
    [Dependency] private AirtightSystem _airtight = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WGProteanSeatSystem _seats = default!;
    [Dependency] private WGProteanSoundSystem _sounds = default!;
    [Dependency] private WGProteanWorkSystem _work = default!;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    private static readonly AtmosDirection[] Sides =
    {
        AtmosDirection.North, AtmosDirection.South, AtmosDirection.East, AtmosDirection.West,
    };

    /// <summary>
    /// How many of a hole's four sides have to be hull for it to hold. One would let a Protean build a bridge out from a
    /// straight hull; any breach has a tile with two, and filling that gives the next one two.
    /// </summary>
    private const int Holds = 2;

    /// <summary>Holes to give back once the patch over them is gone. Setting a tile while something is being deleted isn't safe.</summary>
    private readonly List<(EntityUid Grid, Vector2i Tile, string Patch, string Under)> _reopen = new();

    private List<Entity<MapGridComponent>> _near = new();

    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanWorkComponent, WGProteanPlugActionEvent>(OnPlug);
        SubscribeLocalEvent<WGProteanControlledComponent, WGProteanPlugActionEvent>(OnDriverPlug);
        SubscribeLocalEvent<WGProteanWorkComponent, WGProteanPlugDoAfterEvent>(OnPlugged);
        SubscribeLocalEvent<WGProteanPatchComponent, MapInitEvent>(OnPatchInit);
        SubscribeLocalEvent<WGProteanPatchComponent, EntityTerminatingEvent>(OnPatchTerminating);
        SubscribeLocalEvent<WGProteanPatchComponent, ExaminedEvent>(OnPatchExamined);
        SubscribeLocalEvent<WGProteanPatchComponent, GetVerbsEvent<InteractionVerb>>(OnPatchVerbs);
        SubscribeLocalEvent<WGProteanPatchComponent, WGProteanTakeUpDoAfterEvent>(OnTakenUp);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_reopen.Count > 0)
        {
            var reopen = _reopen.ToArray();
            _reopen.Clear();
            foreach (var (grid, tile, patch, under) in reopen)
            {
                Reopen(grid, tile, patch, under);
            }
        }

        var now = _timing.CurTime;
        if (now < _nextUpdate)
            return;

        _nextUpdate = now + UpdateInterval;
        var query = EntityQueryEnumerator<WGProteanPatchComponent>();
        while (query.MoveNext(out var uid, out var patch))
        {
            UpdatePatch((uid, patch), now);
        }
    }

    /// <summary>
    /// Ends a patch that something solid has replaced, that has lost its tile or that has run out, and otherwise closes
    /// whichever sides face space now.
    /// </summary>
    private void UpdatePatch(Entity<WGProteanPatchComponent> ent, TimeSpan now)
    {
        if (now >= ent.Comp.ExpiresAt)
        {
            _popup.PopupCoordinates(Loc.GetString("wg-protean-patch-gone"), _transform.GetMoverCoordinates(ent), PopupType.MediumCaution);
            _sounds.Play(ent, WGProteanSound.Puddle);
            QueueDel(ent);
            return;
        }

        if (!Seal(ent))
        {
            QueueDel(ent);
            return;
        }

        if (now < ent.Comp.ExpiresAt - ent.Comp.WarnTime || now < ent.Comp.NextWarning)
            return;

        ent.Comp.NextWarning = now + ent.Comp.WarnInterval;
        _popup.PopupEntity(Loc.GetString("wg-protean-patch-failing"), ent, PopupType.MediumCaution);
    }

    /// <summary>
    /// Closes the patch's sides that face space. False when there is nothing left for it to do: it is off its tile, or a
    /// floor lies where it was and nothing beside it is open, or something else stands there and holds the air.
    /// </summary>
    private bool Seal(Entity<WGProteanPatchComponent> ent)
    {
        var xform = Transform(ent);
        if (!xform.Anchored || xform.GridUid is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid)
            || !TryComp(ent, out AirtightComponent? airtight))
            return false;

        var tile = _transform.GetGridTilePositionOrDefault((ent.Owner, xform), grid);
        if (IsOpen(grid, tile))
            return false;

        var open = OpenSides(grid, tile);
        var ours = _map.TryGetTile(grid, tile, out var current) && current.TypeId == _tiles[ent.Comp.Tile.Id].TileId;
        if (!ours && (open == AtmosDirection.Invalid || HoldsWithout((gridUid, grid), tile, ent, open)))
            return false;

        _airtight.WGSetBlockedDirections((ent, airtight), open);
        return true;
    }

    /// <summary>Whether something else on the tile closes all of these sides, such as a wall built where the patch is.</summary>
    private bool HoldsWithout(Entity<MapGridComponent> grid, Vector2i tile, EntityUid patch, AtmosDirection sides)
    {
        var blocked = AtmosDirection.Invalid;
        var anchored = _map.GetAnchoredEntities(grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (uid != patch && TryComp(uid, out AirtightComponent? airtight) && airtight.AirBlocked)
                blocked |= airtight.AirBlockedDirection;
        }

        return (blocked & sides) == sides;
    }

    /// <summary>Whether a tile is a hole or lattice, which space comes through.</summary>
    private bool IsOpen(MapGridComponent grid, Vector2i tile)
    {
        return !_map.TryGetTile(grid, tile, out var there) || there.IsEmpty || _turf.IsSpace(there);
    }

    private AtmosDirection OpenSides(MapGridComponent grid, Vector2i tile)
    {
        var open = AtmosDirection.Invalid;
        foreach (var side in Sides)
        {
            if (IsOpen(grid, tile.Offset(side)))
                open |= side;
        }

        return open;
    }

    /// <summary>The patch on a tile, if there is one.</summary>
    public Entity<WGProteanPatchComponent>? PatchOn(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchored = _map.GetAnchoredEntities(grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (TryComp(uid, out WGProteanPatchComponent? patch) && !TerminatingOrDeleted(uid.Value) && !EntityManager.IsQueuedForDeletion(uid.Value))
                return (uid.Value, patch);
        }

        return null;
    }

    /// <summary>Why a tile can't be plugged, or null when it can.</summary>
    public LocId? Refusal(Entity<MapGridComponent> grid, Vector2i tile)
    {
        // A planet's ground is a grid too, and there is no space on the other side of it.
        if (HasComp<MapComponent>(grid) || HasComp<BiomeComponent>(grid))
            return "wg-protean-plug-planet";

        if (TryComp(Transform(grid).MapUid, out MapAtmosphereComponent? air) && !air.Space)
            return "wg-protean-plug-sound";

        var open = OpenSides(grid.Comp, tile);
        if (IsOpen(grid.Comp, tile))
            return Sides.Count(side => !open.IsFlagSet(side)) < Holds ? "wg-protean-plug-edge" : null;

        foreach (var side in Sides)
        {
            if (open.IsFlagSet(side) && !_atmos.IsTileAirBlocked(grid, tile, side, grid.Comp))
                return null;
        }

        return "wg-protean-plug-sound";
    }

    private void OnDriverPlug(Entity<WGProteanControlledComponent> ent, ref WGProteanPlugActionEvent args)
    {
        if (_work.Driver(ent) is { } protean)
            OnPlug(protean, ref args);
    }

    private void OnPlug(Entity<WGProteanWorkComponent> ent, ref WGProteanPlugActionEvent args)
    {
        if (args.Handled || !_work.TryBody(ent, out var body))
            return;

        args.Handled = StartPlug(ent, body, args.Target);
    }

    /// <summary>Starts pouring over the breach at the spot, or drawing in the patch that is there. Refusals are told at once.</summary>
    public bool StartPlug(Entity<WGProteanWorkComponent> ent, EntityUid body, EntityCoordinates target)
    {
        if (GridAt(_transform.ToMapCoordinates(target)) is not { } grid)
        {
            _seats.Tell(ent, Loc.GetString("wg-protean-plug-edge"));
            return false;
        }

        var tile = _map.TileIndicesFor(grid, _transform.ToMapCoordinates(target));
        if (!Reaches(ent, body, grid, tile))
        {
            _seats.Tell(ent, Loc.GetString("wg-protean-work-far"));
            return false;
        }

        if (PatchOn(grid, tile) is { } patch)
            return StartTakeUp(patch, ent, body);

        if (!CanPlug(ent, grid, tile))
            return false;

        var args = new DoAfterArgs(EntityManager, body, ent.Comp.PlugTime,
            new WGProteanPlugDoAfterEvent(GetNetEntity(grid.Owner), tile), ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            RequireCanInteract = body == ent.Owner,
            DuplicateCondition = DuplicateConditions.SameEvent,
        };
        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-protean-plug-start", ("name", Identity.Entity(body, EntityManager))), body,
            Filter.PvsExcept(ent), true);
        return true;
    }

    /// <summary>The grid a spot belongs to. A hole belongs to whichever grid has the most hull around it.</summary>
    private Entity<MapGridComponent>? GridAt(MapCoordinates spot)
    {
        if (_map.TryFindGridAt(spot, out var uid, out var found))
            return (uid, found);

        _near.Clear();
        _map.FindGridsIntersecting(spot.MapId, Box2.CenteredAround(spot.Position, new Vector2(2f, 2f)), ref _near);
        Entity<MapGridComponent>? best = null;
        var most = 0;
        foreach (var grid in _near)
        {
            var open = OpenSides(grid.Comp, _map.TileIndicesFor(grid, spot));
            var held = Sides.Count(side => !open.IsFlagSet(side));
            if (held <= most)
                continue;

            most = held;
            best = grid;
        }

        return best;
    }

    private bool Reaches(Entity<WGProteanWorkComponent> ent, EntityUid body, Entity<MapGridComponent> grid, Vector2i tile)
    {
        return _interaction.InRangeUnobstructed(body, _map.GridTileToLocal(grid, grid.Comp, tile), ent.Comp.Reach);
    }

    /// <summary>Whether the tile can be plugged and there is enough of the Protean for it, telling it why not.</summary>
    private bool CanPlug(Entity<WGProteanWorkComponent> ent, Entity<MapGridComponent> grid, Vector2i tile)
    {
        var refusal = Refusal(grid, tile);
        if (refusal == null && TryComp(ent, out WGNanomassComponent? nanomass)
            && _nanomass.GetMass(ent) - ent.Comp.PlugCost < nanomass.ThinThreshold)
            refusal = "wg-protean-not-enough";

        if (refusal is not { } line)
            return true;

        _seats.Tell(ent, Loc.GetString(line));
        return false;
    }

    private void OnPlugged(Entity<WGProteanWorkComponent> ent, ref WGProteanPlugDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || _work.Body(ent) != args.User
            || !TryGetEntity(args.Grid, out var gridUid) || !TryComp(gridUid, out MapGridComponent? gridComp))
            return;

        args.Handled = true;
        var grid = new Entity<MapGridComponent>(gridUid.Value, gridComp);
        if (!Reaches(ent, args.User, grid, args.Tile) || PatchOn(grid, args.Tile) != null || !CanPlug(ent, grid, args.Tile))
            return;

        _nanomass.SpendMass(ent.Owner, ent.Comp.PlugCost);
        var patch = Lay(grid, args.Tile, ent.Comp.Patch);
        _sounds.Play(patch, WGProteanSound.Plug);
        _seats.Tell(ent, Loc.GetString("wg-protean-plug-done"));
        _adminLog.Add(LogType.WGProtean, LogImpact.Low,
            $"{ToPrettyString(ent.Owner):player} plugged a breach on {ToPrettyString(gridUid.Value):grid} at {args.Tile} from {ToPrettyString(args.User):host}");
    }

    /// <summary>Lays a patch on a tile, over the hole if it is one.</summary>
    public EntityUid Lay(Entity<MapGridComponent> grid, Vector2i tile, EntProtoId proto)
    {
        var under = _turf.GetContentTileDefinition(_map.GetTileRef(grid, tile).Tile);
        var hole = IsOpen(grid.Comp, tile);
        if (hole)
        {
            // The entity needs a tile to stand on, so this goes first.
            _map.SetTile(grid, tile, new Tile(_tiles[TileOf(proto)].TileId));
        }

        var patch = SpawnAttachedTo(proto, _map.GridTileToLocal(grid, grid.Comp, tile));
        var comp = EnsureComp<WGProteanPatchComponent>(patch);
        if (hole)
            comp.Under = under.ID;

        Seal((patch, comp));
        return patch;
    }

    /// <summary>The tile a patch prototype lays.</summary>
    private string TileOf(EntProtoId proto)
    {
        return _proto.Index(proto).TryComp(out WGProteanPatchComponent? comp, Factory) ? comp.Tile.Id : new WGProteanPatchComponent().Tile.Id;
    }

    private void OnPatchInit(Entity<WGProteanPatchComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.ExpiresAt = _timing.CurTime + ent.Comp.Lifetime;
    }

    /// <summary>However a patch ends, the hole it covered is a hole again, unless something else has been laid there or the grid is going too.</summary>
    private void OnPatchTerminating(Entity<WGProteanPatchComponent> ent, ref EntityTerminatingEvent args)
    {
        var xform = Transform(ent);
        if (xform.GridUid is not { } gridUid || TerminatingOrDeleted(gridUid) || !TryComp(gridUid, out MapGridComponent? grid))
            return;

        _reopen.Add((gridUid, _transform.GetGridTilePositionOrDefault((ent.Owner, xform), grid), ent.Comp.Tile.Id, ent.Comp.Under.Id));
    }

    private void Reopen(EntityUid gridUid, Vector2i tile, string patch, string under)
    {
        if (TerminatingOrDeleted(gridUid) || !TryComp(gridUid, out MapGridComponent? grid)
            || !_map.TryGetTile(grid, tile, out var current) || current.TypeId != _tiles[patch].TileId
            || PatchOn((gridUid, grid), tile) != null)
            return;

        _map.SetTile((gridUid, grid), tile, new Tile(_tiles[under].TileId));
    }

    private void OnPatchExamined(Entity<WGProteanPatchComponent> ent, ref ExaminedEvent args)
    {
        var minutes = (int) Math.Ceiling((ent.Comp.ExpiresAt - _timing.CurTime).TotalMinutes);
        args.PushMarkup(Loc.GetString("wg-protean-patch-examine", ("minutes", Math.Max(minutes, 1))));
    }

    private void OnPatchVerbs(Entity<WGProteanPatchComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !TryComp(args.User, out WGProteanWorkComponent? work))
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-protean-patch-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/pickup.svg.192dpi.png")),
            Act = () =>
            {
                if (_work.TryBody(user, out var body))
                    StartTakeUp(ent, (user, work), body);
            },
        });
    }

    /// <summary>Starts drawing a patch back in. Any Protean can take up any other's.</summary>
    private bool StartTakeUp(Entity<WGProteanPatchComponent> patch, Entity<WGProteanWorkComponent> protean, EntityUid body)
    {
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, body, protean.Comp.TakeUpTime,
            new WGProteanTakeUpDoAfterEvent(), patch, target: patch, used: body == protean.Owner ? null : protean.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            RequireCanInteract = body == protean.Owner,
            DistanceThreshold = protean.Comp.Reach,
            DuplicateCondition = DuplicateConditions.SameEvent,
        });
    }

    private void OnTakenUp(Entity<WGProteanPatchComponent> ent, ref WGProteanTakeUpDoAfterEvent args)
    {
        // The Protean's host does it for one that is worn.
        var protean = args.Used ?? args.User;
        if (args.Handled || args.Cancelled || EntityManager.IsQueuedForDeletion(ent) || _work.Body(protean) != args.User)
            return;

        args.Handled = true;
        _nanomass.SetMass(protean, _nanomass.GetMass(protean) + ent.Comp.Refund);
        _sounds.Play(ent, WGProteanSound.Reclaim);
        _seats.Tell(protean, Loc.GetString("wg-protean-patch-taken"));
        _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"{ToPrettyString(protean):player} took up {ToPrettyString(ent.Owner):patch}");
        QueueDel(ent);
    }
}
