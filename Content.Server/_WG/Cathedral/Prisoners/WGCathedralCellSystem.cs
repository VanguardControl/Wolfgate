using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Beds;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server.Chat.Managers;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Prisoners;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Chat;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Ghost;
using Content.Shared.Maps;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Prisoners;

/// <summary>The Cells. Anyone the beadles down is held here, asked twice and let go the third time. One person can always get out alone.</summary>
public sealed partial class WGCathedralCellSystem : EntitySystem
{
    /// <summary>How often somebody is asked as the hand comes round before they are let go instead.</summary>
    public const int MostAsked = 2;

    /// <summary>How long somebody with no player in them holds out.</summary>
    private static readonly TimeSpan HoldsOut = TimeSpan.FromMinutes(10);

    /// <summary>Tiles from a door at which the turnkey tries it.</summary>
    private const float Tries = 1.8f;

    /// <summary>The most tiles there are to a cell, and how far any is from its door.</summary>
    private const int MostTiles = 12, Deep = 5;

    /// <summary>Tiles from the middle of the Cells within which their chests stand.</summary>
    private const float Reach = 16f;

    private const WGCathedralChapelKind Kind = WGCathedralChapelKind.Cells;
    private const string Chest = "WGCathedralChest";

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.5), Breath = TimeSpan.FromSeconds(WGCathedralBreath.Length);

    /// <summary>How long after somebody was put in it a door that didn't shut is pushed to again.</summary>
    private static readonly TimeSpan Pushes = TimeSpan.FromSeconds(15);

    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralEyesSystem _eyes = default!;
    [Dependency] private WGCathedralFacesSystem _faces = default!;
    [Dependency] private WGCathedralKeeperSystem _keepers = default!;
    [Dependency] private WGCathedralPewSystem _pews = default!;
    [Dependency] private WGCathedralWheelchairSystem _chairs = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGChoirSystem _choir = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private readonly HashSet<Entity<MobStateComponent>> _inside = new();
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGChapelsReadyEvent>(OnReady);
        SubscribeLocalEvent<WGCathedralChapelEvent>(OnChapel);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<WGChoirJoinedEvent>(OnJoined);
        InitializeDoors();
    }

    private void OnReady(ref WGChapelsReadyEvent args)
    {
        var (ground, chapels) = args;
        if (chapels.Chapels.FirstOrDefault(one => one.Kind == Kind) is not { } chapel || !TryComp<MapGridComponent>(ground, out var grid))
            return;

        var cells = EnsureComp<WGCathedralCellsComponent>(ground);
        var captives = WGCathedralChapelSystem.Places(ground.Comp, Kind, WGCathedralPostKind.Captive).ToList();
        foreach (var place in WGCathedralChapelSystem.Places(ground.Comp, Kind, WGCathedralPostKind.CellDoor))
        {
            if (place.Entity is not { } uid || captives.Count == 0)
                continue;

            var inside = captives.MinBy(captive => (captive.Tile - place.Tile).LengthSquared).Tile;
            var way = new Vector2i(Math.Sign(inside.X - place.Tile.X), Math.Sign(inside.Y - place.Tile.Y));
            var xform = Transform(uid);
            cells.Cells.Add(new WGCell
            {
                Index = cells.Cells.Count,
                Door = uid,
                DoorAt = xform.Coordinates,
                DoorTurn = xform.LocalRotation,
                DoorProto = MetaData(uid).EntityPrototype?.ID ?? "WGCathedralBarDoor",
                Inside = _maps.GridTileToLocal(ground, grid, inside),
                Front = _maps.GridTileToLocal(ground, grid, place.Tile - way),
                Tiles = Floor((ground, grid), place.Tile + way, place.Tile),
                Part = chapel.Parts.Count == 0
                    ? -1
                    : chapel.Parts.MinBy(part => part.Pieces.Min(piece => (piece.At.Position - xform.LocalPosition).LengthSquared()))!.Index,
            });
            EnsureComp<WGCellDoorComponent>(uid).Cell = cells.Cells.Count - 1;
        }

        var drains = EntityQueryEnumerator<WGCellDrainComponent>();
        while (drains.MoveNext(out var uid, out _))
        {
            if (Of(uid) is { } last)
                last.Last = true;
        }

        // Two stand between the gates. Any other is somebody's own, in their cell.
        foreach (var near in _lookup.GetEntitiesInRange(chapel.Centre, Reach, LookupFlags.Static | LookupFlags.Dynamic | LookupFlags.Sundries))
        {
            if (MetaData(near).EntityPrototype?.ID == Chest && Of(near) == null)
                cells.Chests.Add(near);
        }

        cells.NextHand = WGCathedralBreath.OverNext(chapel.Road, _timing.CurTime, chapels.Chapels.Count);
        if (chapel.State == WGChapelState.Broken)
            OpenAll(cells);
    }

    /// <summary>The floor of a cell: what can be walked to from inside its door.</summary>
    private HashSet<Vector2i> Floor(Entity<MapGridComponent> grid, Vector2i from, Vector2i door)
    {
        var found = new HashSet<Vector2i>();
        var next = new Queue<Vector2i>();
        next.Enqueue(from);
        while (found.Count < MostTiles && next.TryDequeue(out var tile))
        {
            if (tile == door || (tile - door).Length > Deep || found.Contains(tile) || !_maps.TryGetTileRef(grid, grid, tile, out var turf) || turf.Tile.IsEmpty
                || _turf.IsTileBlocked(grid, tile, CollisionGroup.Impassable, grid))
                continue;

            found.Add(tile);
            foreach (var step in new[] { Vector2i.Up, Vector2i.Right, Vector2i.Down, Vector2i.Left })
            {
                next.Enqueue(tile + step);
            }
        }

        return found;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, LookEvery);
        if (!TryGet(out var ground, out var cells) || !_chapels.TryGet(Kind, out _, out var chapel))
            return;

        var prisoners = EntityQueryEnumerator<WGCathedralPrisonerComponent>();
        while (prisoners.MoveNext(out var uid, out var prisoner))
        {
            if (Of(uid)?.Index != prisoner.Cell)
                RemCompDeferred<WGCathedralPrisonerComponent>(uid);
        }

        foreach (var cell in cells.Cells)
        {
            Mind(cells, chapel, cell, now);
        }

        if (now < cells.NextHand)
            return;

        cells.NextHand = WGCathedralBreath.OverNext(chapel.Road, now + Breath, Comp<WGCathedralChapelsComponent>(ground).Chapels.Count);
        HandOver();
    }

    /// <summary>The hand lies over the Cells: everybody in them is asked, if there is anybody at the work to ask.</summary>
    public void HandOver()
    {
        if (TryGet(out _, out var cells) && _chapels.Has(Kind))
            Ask(cells, _timing.CurTime);
    }

    /// <summary>One look at a cell: its door is pushed to, the turnkey tries it, and what it shows is put right.</summary>
    private void Mind(WGCathedralCellsComponent cells, WGCathedralChapel chapel, WGCell cell, TimeSpan now)
    {
        if (cell.Door is not { } door || TerminatingOrDeleted(door) || !TryComp<DoorComponent>(door, out var comp))
        {
            cell.Door = null;
            cell.Locked = cell.Bolted = false;
            return;
        }

        var kept = Within(cell).FirstOrDefault(mob => HasComp<WGCathedralPrisonerComponent>(mob));
        if (cell.Locked && comp.State == DoorState.Open && kept.IsValid() && now - Comp<WGCathedralPrisonerComponent>(kept).Since < Pushes)
            _doors.TryClose(door, comp);

        // They try every door they come by. One that is shut and gives is seen to.
        if (cell is { Locked: false, Bolted: false } && comp.State == DoorState.Closed && Holds(chapel, cell) && chapel.State == WGChapelState.Stands
            && chapel.Posts.Exists(post => post.Keeper is { } keeper && HasComp<WGCathedralKeeperComponent>(keeper) && _transform.InRange(Transform(keeper).Coordinates, cell.DoorAt, Tries))
            && Within(cell).FirstOrDefault(mob => _mobs.IsAlive(mob) && !_world.Belongs(mob) && HasComp<ActorComponent>(mob)) is { Valid: true } inside)
        {
            _table.Say(chapel.Posts[0].Keeper!.Value, Loc.GetString("wg-cathedral-cell-turnkey"));
            Imprison(inside, cell, false);
        }

        Show(cell);
    }

    /// <summary>Tells clients whether a door can be opened by a hand on it.</summary>
    private void Show(WGCell cell)
    {
        if (cell.Door is not { } door || !TryComp<WGCellDoorComponent>(door, out var comp))
            return;

        var shut = cell.Bolted || IsLocked(cell);
        if (comp.Shut == shut)
            return;

        comp.Shut = shut;
        Dirty(door, comp);
    }

    /// <summary>Asks everybody in the cells, and lets go whoever has been asked often enough.</summary>
    private void Ask(WGCathedralCellsComponent cells, TimeSpan now)
    {
        foreach (var cell in cells.Cells)
        {
            foreach (var mob in Within(cell))
            {
                if (_mobs.IsDead(mob))
                {
                    // Whoever died in here has a seat in the church.
                    if (!_world.Belongs(mob) && HasComp<MindContainerComponent>(mob) && _pews.TryGet(out var nave) && !_eyes.On(mob))
                        _pews.TakeIn(nave.Value, null, mob);
                    continue;
                }

                if (TryComp<WGCathedralPrisonerComponent>(mob, out var prisoner))
                    Ask((mob, prisoner), cell, now);
                else if (cell.Bolted && !_world.Belongs(mob))
                    _popup.PopupEntity(Loc.GetString("wg-cathedral-cell-ready"), mob, mob, PopupType.Medium);
            }
        }
    }

    private void Ask(Entity<WGCathedralPrisonerComponent> prisoner, WGCell cell, TimeSpan now)
    {
        if (now - prisoner.Comp.Since < Breath)
            return;

        if (!_players.TryGetSessionByEntity(prisoner, out var session))
        {
            // A player who has only gone for a moment is waited for.
            if (CompOrNull<MindContainerComponent>(prisoner)?.HasMind == true || now - prisoner.Comp.Since < HoldsOut || _eyes.On(prisoner) || !_pews.TryGet(out var nave))
                return;

            if (_pews.Seat(nave.Value, WGPewKind.Taken, Name(prisoner), played: _pews.WasPlayer(prisoner)) != null)
                QueueDel(prisoner);
            return;
        }

        prisoner.Comp.Asked++;
        if (TryGet(out _, out var cells))
            cells.Asked[prisoner] = prisoner.Comp.Asked;
        if (prisoner.Comp.Asked > MostAsked)
        {
            LetGo(prisoner, cell);
            return;
        }

        Offer(session, prisoner);
        Tell(session, Loc.GetString(prisoner.Comp.Asked == MostAsked ? "wg-cathedral-cell-asked-last" : "wg-cathedral-cell-asked"));
    }

    private void Offer(ICommonSession session, EntityUid mob)
    {
        if (!_world.IsChoir(mob) && !HasComp<WGChoirOfferComponent>(mob))
            _choir.Offer(session, mob);
    }

    private void Tell(ICommonSession session, string message)
    {
        _chat.ChatMessageToOne(ChatChannel.Server, message, Loc.GetString("wg-cathedral-cell-wrap", ("message", message)), EntityUid.Invalid, false, session.Channel);
    }

    /// <summary>The Choir have no use for somebody who won't sing.</summary>
    private void LetGo(EntityUid mob, WGCell cell)
    {
        cell.Locked = false;
        RemComp<WGCathedralPrisonerComponent>(mob);
        if (TryGet(out _, out var cells))
            cells.Asked.Remove(mob);
        Show(cell);
        // To the nearest village, or outside the door if the world has none.
        _chairs.Put(mob, _chapels.TryGet(out var ground, out _) && _keepers.Village(ground, mob) is { } village ? village : cell.Front);
        Robe(mob);
        if (_players.TryGetSessionByEntity(mob, out var session))
            Tell(session, Loc.GetString("wg-cathedral-cell-let-go"));
        Log.Info($"{ToPrettyString(mob)} was let go from the Cells.");
    }

    private void OnJoined(ref WGChoirJoinedEvent args)
    {
        if (!HasComp<WGCathedralPrisonerComponent>(args.Mob) || Of(args.Mob) is not { } cell || _chapels.Turned(Kind))
            return;

        RemComp<WGCathedralPrisonerComponent>(args.Mob);
        cell.Locked = false;
        Show(cell);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-cell-joined"), args.Mob, args.Mob, PopupType.Medium);
    }

    /// <summary>A bolt is through, or the chapel has changed hands.</summary>
    private void OnChapel(ref WGCathedralChapelEvent args)
    {
        if (args.Chapel.Kind != Kind || !TryComp<WGCathedralCellsComponent>(args.Ground, out var cells))
            return;

        // It runs through three doors. With it gone they stand open.
        if (args.Part is { State: WGPartState.Gone } part)
        {
            var freed = new List<EntityUid>();
            foreach (var cell in cells.Cells.Where(cell => cell.Part == part.Index))
            {
                freed.AddRange(Within(cell).Where(mob => HasComp<WGCathedralPrisonerComponent>(mob)));
                Open(cell);
            }

            if (freed.Count > 0)
            {
                var ev = new WGPrisonersFreedEvent(args.Chapel, freed);
                RaiseLocalEvent(ref ev);
            }
        }

        if (args.From == args.Chapel.State)
            return;

        if (args.Chapel.State == WGChapelState.Broken)
        {
            OpenAll(cells);
            return;
        }

        // Whoever the last to have it kept here, the next don't.
        foreach (var cell in cells.Cells)
        {
            Free(cell);
            cell.Locked = false;
            Show(cell);
        }
    }

    private void OpenAll(WGCathedralCellsComponent cells)
    {
        foreach (var cell in cells.Cells)
        {
            Open(cell);
        }
    }

    /// <summary>Has a cell stand open, with nothing left to hold its door.</summary>
    private void Open(WGCell cell)
    {
        cell.Locked = cell.Bolted = false;
        Free(cell);
        Show(cell);
        if (cell.Door is { } door && TryComp<DoorComponent>(door, out var comp) && comp.State is DoorState.Closed or DoorState.Closing or DoorState.Denying)
            _doors.StartOpening(door, comp);
    }

    private void Free(WGCell cell)
    {
        foreach (var mob in Within(cell))
        {
            RemComp<WGCathedralPrisonerComponent>(mob);
        }
    }

    /// <summary>Under, what was broken off is hung again, and every bar set fast.</summary>
    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase != WGCathedralPhase.Under || args.From == WGCathedralPhase.Tolling || !TryGet(out _, out var cells))
            return;

        foreach (var cell in cells.Cells)
        {
            if (cell.Door is not { } door || TerminatingOrDeleted(door))
            {
                door = SpawnAttachedTo(cell.DoorProto, cell.DoorAt, rotation: cell.DoorTurn);
                EnsureComp<WGCellDoorComponent>(door).Cell = cell.Index;
                cell.Door = door;
            }

            cell.Loosened = false;
        }
    }

    /// <summary>The cells, once they are built.</summary>
    private bool TryGet(out EntityUid ground, out WGCathedralCellsComponent cells)
    {
        cells = default!;
        ground = default;
        if (!_world.TryGetGround(out var found) || !TryComp<WGCathedralCellsComponent>(found, out var comp))
            return false;

        (ground, cells) = (found.Value, comp);
        return true;
    }

    /// <summary>The cell somebody or something is in.</summary>
    public WGCell? Of(EntityUid uid)
    {
        if (!TryGet(out var ground, out var cells) || Transform(uid) is not { } xform || xform.MapUid != ground || !TryComp<MapGridComponent>(ground, out var grid))
            return null;

        var tile = _maps.CoordinatesToTile(ground, grid, _transform.GetMoverCoordinates(uid, xform));
        return cells.Cells.FirstOrDefault(cell => cell.Tiles.Contains(tile));
    }

    /// <summary>Everybody in a cell.</summary>
    public List<EntityUid> Within(WGCell cell)
    {
        _inside.Clear();
        _lookup.GetEntitiesInRange(cell.Inside, Deep, _inside, LookupFlags.Uncontained);
        return _inside.Where(mob => Of(mob) == cell && !HasComp<GhostComponent>(mob)).Select(mob => mob.Owner).ToList();
    }

    /// <summary>Whether anything can be locked in a cell: whoever has the Cells is at the work, and its bolt is whole.</summary>
    private bool Holds(WGCathedralChapel chapel, WGCell cell)
    {
        return cell.Part >= 0 && cell.Part < chapel.Parts.Count && chapel.Parts[cell.Part].State != WGPartState.Gone
            && (chapel.State == WGChapelState.Turned || _chapels.Has(Kind));
    }

    /// <summary>Whether a cell is locked, and there is something to hold it.</summary>
    public bool IsLocked(WGCell cell)
    {
        return cell.Locked && _chapels.TryGet(Kind, out _, out var chapel) && Holds(chapel, cell);
    }

    /// <summary>Whether a cell's door is there and shut.</summary>
    public bool IsShut(WGCell cell)
    {
        return cell.Door is { } door && CompOrNull<DoorComponent>(door)?.State is DoorState.Closed or DoorState.Denying or DoorState.Welded;
    }

    /// <summary>Whether somebody is behind a cell's door that is locked or bolted, where nobody looks for them.</summary>
    public bool IsBehind(EntityUid mob)
    {
        return Of(mob) is { } cell && IsShut(cell) && (cell.Bolted || IsLocked(cell));
    }

    /// <summary>Whether somebody lies on the floor and can't help it. Whoever sits in a wheelchair for want of legs doesn't.</summary>
    public bool IsDown(EntityUid mob)
    {
        return _mobs.IsCritical(mob) || HasComp<WolfmedDownedComponent>(mob) && !HasComp<RiderComponent>(mob) && !_mobs.IsDead(mob);
    }

    /// <summary>A cell that nobody is in or being brought to, for somebody who is.</summary>
    public WGCell? Vacant(EntityUid mob)
    {
        if (!TryGet(out _, out var cells) || !_chapels.Has(Kind) || !_chapels.TryGet(Kind, out _, out var chapel))
            return null;

        var free = cells.Cells.Where(cell => cell is { Door: not null, Bolted: false } && (cell.For is not { } other || other == mob || TerminatingOrDeleted(other))
            && Holds(chapel, cell) && Within(cell).Count == 0).ToList();
        if (free.Count == 0)
            return null;

        // Whoever they know by sight goes to the end of the row. For the rest, one with a bar that nobody has worked loose, if there is one.
        var end = _faces.IsKnown(mob) ? free.Find(cell => cell.Last) : null;
        var sound = free.Where(cell => !cell.Loosened).ToList();
        var pick = end ?? _random.Pick(sound.Count > 0 ? sound : free);
        pick.For = mob;
        return pick;
    }

    /// <summary>Has a cell keep somebody who was put there by whoever wants them brought home.</summary>
    public void LockUp(EntityUid mob)
    {
        if (Of(mob) is not { } cell)
            return;

        cell.Locked = true;
        Show(cell);
    }

    /// <summary>Locks somebody in a cell. If they were brought here, they are healed and lose their gear, but for the wheelchair they need.</summary>
    public void Imprison(EntityUid mob, WGCell cell, bool brought, EntityUid? chair = null)
    {
        cell.For = null;
        if (brought)
        {
            // Emptying their hands has them out of it.
            chair ??= _chairs.Of(mob);
            Strip(mob);
            // Once they are mended they may need none.
            Tend(mob);
            _chairs.Put(mob, cell.Inside, chair);
        }

        if (cell.Door is { } door && TryComp<DoorComponent>(door, out var comp) && comp.State == DoorState.Open)
            _doors.TryClose(door, comp);

        cell.Locked = true;
        cell.Bolted = false;
        var prisoner = EnsureComp<WGCathedralPrisonerComponent>(mob);
        var asked = TryGet(out _, out var cells) ? cells.Asked.GetValueOrDefault(mob) : 0;
        (prisoner.Cell, prisoner.Since, prisoner.Asked) = (cell.Index, _timing.CurTime, asked);
        Show(cell);
        Log.Info($"{ToPrettyString(mob)} is kept in cell {cell.Index + 1}.");
        if (!_players.TryGetSessionByEntity(mob, out var session))
            return;

        _popup.PopupEntity(Loc.GetString("wg-cathedral-cell-locked"), mob, mob, PopupType.LargeCaution);
        var way = Loc.GetString(_chapels.Turned(Kind) ? "wg-cathedral-cell-way-choir" : cell.Loosened ? "wg-cathedral-cell-way-fast" : "wg-cathedral-cell-way");
        Tell(session, Loc.GetString(brought ? "wg-cathedral-cell-brought" : "wg-cathedral-cell-shut-in", ("way", way)));
        if (_chapels.Has(Kind))
            Offer(session, mob);

        var held = new WGPlayerImprisonedEvent(mob, brought);
        RaiseLocalEvent(ref held);
        if (held.Sought)
            Tell(session, Loc.GetString("wg-cathedral-cell-sought"));
    }
}
