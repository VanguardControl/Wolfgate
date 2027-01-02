using System.Linq;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Performance;
using Content.Server._WG.Shipyard;
using Content.Server.Chat.Systems;
using Content.Server.Popups;
using Content.Server._WG.Vehicles.Safety;
using Content.Shared._Mono.Ships.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared._WG.Vehicles.Core;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Rooms;

/// <summary>A ship on a chain in the Chapel of Ships, for a crew who were lost this round.</summary>
[RegisterComponent, Access(typeof(WGCathedralShipLogSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralShipModelComponent : Component
{
    /// <summary>Which of the lost she is, the newest first.</summary>
    [ViewVariables]
    public int Number = -1;

    /// <summary>What is left to be said, and when the next of it is.</summary>
    [ViewVariables]
    public readonly Queue<string> Says = new();

    [ViewVariables]
    public TimeSpan Next;
}

/// <summary>What was said last aboard a ship of this round, and what became of her.</summary>
public sealed class WGLostShip
{
    public required string Name;
    public required ProtoId<VesselPrototype> Hull;
    public readonly List<(string Who, string Line)> First = new(), Last = new();

    /// <summary>Players who died aboard, and haven't been brought back since.</summary>
    public readonly HashSet<EntityUid> Dead = new();

    /// <summary>Since when there has been nobody alive aboard.</summary>
    public TimeSpan? Empty;

    /// <summary>When she was given up for lost. Nothing is added to it after that.</summary>
    public TimeSpan? Lost;

    /// <summary>The hull, if she stood on the Shard with nobody aboard as it sank. Whoever puts her together takes this one.</summary>
    public EntityUid? Left;
}

/// <summary>Keeps the last words said aboard each ship. A lost ship gets a model in the Chapel of Ships that plays them when touched.</summary>
public sealed partial class WGCathedralShipLogSystem : EntitySystem
{
    /// <summary>Lines that are kept of each ship, from the beginning and from the end, and letters of each.</summary>
    private const int FirstLines = 5, LastLines = 10, Longest = 120;

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1), Between = TimeSpan.FromSeconds(2.5), EmptyFor = TimeSpan.FromMinutes(5);

    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGGridDeleteSystem _deletes = default!;

    private readonly Dictionary<EntityUid, WGLostShip> _ships = new();
    private readonly HashSet<EntityUid> _crewed = new();
    private readonly HashSet<EntityUid> _aboard = new();
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<VesselComponent, EntityTerminatingEvent>(OnShipGone);
        SubscribeLocalEvent<ShipSoldEvent>(OnSold);
        SubscribeLocalEvent<WGCathedralShipModelComponent, InteractHandEvent>(OnTouched);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _ships.Clear());
    }

    /// <summary>The ships that were lost this round, the newest first.</summary>
    public List<WGLostShip> Lost()
    {
        return _ships.Values.Where(ship => ship.Lost != null).OrderByDescending(ship => ship.Lost).ToList();
    }

    /// <summary>Gives a ship up for lost because she was left on the Shard. False if she is no ship that anybody could build again.</summary>
    public bool LeaveBehind(EntityUid grid)
    {
        if (!TryComp<VesselComponent>(grid, out var vessel))
            return false;

        if (!_ships.TryGetValue(grid, out var ship))
            _ships[grid] = ship = new WGLostShip { Name = Name(grid), Hull = vessel.VesselId };
        if (ship.Left != null)
            return false;

        ship.Lost ??= _timing.CurTime;
        ship.Left = grid;
        return true;
    }

    /// <summary>Somebody has flown a ship off the Shard that was given up for lost there.</summary>
    public void TakenAway(EntityUid grid)
    {
        if (_ships.TryGetValue(grid, out var ship) && ship.Left == grid)
            Found(ship);
    }

    /// <summary>Somebody has her again. Whoever died aboard before that is no reason to give her up a second time.</summary>
    private static void Found(WGLostShip ship)
    {
        (ship.Left, ship.Lost, ship.Empty) = (null, null, null);
        ship.Dead.Clear();
    }

    /// <summary>
    /// One that was left behind is taken apart to be put together elsewhere. False if she isn't to be had: she has been
    /// flown off, or there is somebody aboard, dead or alive.
    /// </summary>
    public bool TakeApart(WGLostShip ship)
    {
        // Lost where she can't be got at any more; or gone altogether, and there is nothing to take apart.
        if (ship.Left is not { } grid || TerminatingOrDeleted(grid))
            return !_ships.Any(one => one.Value == ship && !TerminatingOrDeleted(one.Key));

        if (!_world.OnWorld(Transform(grid).MapUid))
        {
            TakenAway(grid);
            return false;
        }

        var minds = EntityQueryEnumerator<MindContainerComponent, TransformComponent>();
        while (minds.MoveNext(out _, out var mind, out var xform))
        {
            if (mind.HasMind && xform.GridUid == grid)
                return false;
        }

        // A vehicle parked aboard has its crew on a map of its own.
        _aboard.Clear();
        CountInVehicles(_aboard);
        if (_aboard.Contains(grid))
            return false;

        // She leaves the ground to be deleted, and nobody has flown her off.
        ship.Left = null;
        _deletes.QueueDel(grid);
        return true;
    }

    /// <summary>Adds the ships that somebody is aboard of in a vehicle, whose inside is a map of its own.</summary>
    public void CountInVehicles(HashSet<EntityUid> crewed)
    {
        var vehicles = EntityQueryEnumerator<VehicleEnterComponent, TransformComponent>();
        while (vehicles.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid is not { } grid || crewed.Contains(grid))
                continue;

            var search = new ShipyardOrganicsSearchEvent();
            RaiseLocalEvent(uid, ref search);
            if (search.Name != null)
                crewed.Add(grid);
        }
    }

    private WGLostShip? ShipOf(EntityUid mob, bool make)
    {
        if (Transform(mob).GridUid is not { } grid || !TryComp<VesselComponent>(grid, out var vessel))
            return null;

        if (!_ships.TryGetValue(grid, out var ship) && make)
            _ships[grid] = ship = new WGLostShip { Name = Name(grid), Hull = vessel.VesselId };
        return ship?.Lost == null ? ship : null;
    }

    private void OnSpoke(EntitySpokeEvent args)
    {
        if (args.IsWhisper || args.Channel != null || !HasComp<ActorComponent>(args.Source) || string.IsNullOrWhiteSpace(args.Message) || !args.InCommon() || ShipOf(args.Source, true) is not { } ship)
            return;

        var line = (Name(args.Source), args.Message.Length > Longest ? args.Message[..Longest] : args.Message);
        if (ship.First.Count < FirstLines)
            ship.First.Add(line);
        ship.Last.Add(line);
        if (ship.Last.Count > LastLines)
            ship.Last.RemoveAt(0);
    }

    private void OnMobState(MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
        {
            if (HasComp<ActorComponent>(args.Target))
                ShipOf(args.Target, false)?.Dead.Add(args.Target);
            return;
        }

        if (args.OldMobState != MobState.Dead)
            return;

        foreach (var ship in _ships.Values)
        {
            ship.Dead.Remove(args.Target);
        }
    }

    /// <summary>One that is sold is gone, and not lost.</summary>
    private void OnSold(ref ShipSoldEvent args)
    {
        _ships.Remove(args.Shuttle);
    }

    /// <summary>Takes a character's lines off every ship, and all that was said aboard one of that name.</summary>
    public void Forget(string name)
    {
        foreach (var ship in _ships.Values)
        {
            var all = string.Equals(ship.Name, name, StringComparison.OrdinalIgnoreCase);
            ship.First.RemoveAll(said => all || string.Equals(said.Who, name, StringComparison.OrdinalIgnoreCase));
            ship.Last.RemoveAll(said => all || string.Equals(said.Who, name, StringComparison.OrdinalIgnoreCase));
        }
    }

    private void OnShipGone(Entity<VesselComponent> ent, ref EntityTerminatingEvent args)
    {
        if (_ships.TryGetValue(ent, out var ship) && ship is { Dead.Count: > 0, Lost: null, Last.Count: > 0 })
            ship.Lost = _timing.CurTime;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var models = EntityQueryEnumerator<WGCathedralShipModelComponent>();
        while (models.MoveNext(out var uid, out var model))
        {
            if (model.Says.Count == 0 || now < model.Next)
                continue;

            model.Next = now + Between;
            _chat.TrySendInGameICMessage(uid, model.Says.Dequeue(), InGameICChatType.Whisper, false, ignoreActionBlocker: true);
        }

        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        if (!_ships.Any(ship => ship.Value.Lost == null ? ship.Value.Dead.Count > 0 : CouldFly(ship.Key, ship.Value)))
            return;

        _crewed.Clear();
        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid is { } grid && _mobs.IsAlive(uid))
                _crewed.Add(grid);
        }

        CountInVehicles(_crewed);
        foreach (var (grid, ship) in _ships)
        {
            // Somebody has found her and is aboard.
            if (CouldFly(grid, ship) && _crewed.Contains(grid))
                Found(ship);

            if (ship.Dead.Count == 0 || ship.Lost != null || ship.Last.Count == 0)
                continue;

            if (_crewed.Contains(grid))
                ship.Empty = null;
            else if (now - (ship.Empty ??= now) >= EmptyFor)
                ship.Lost = now;
        }
    }

    /// <summary>Whether a lost ship is still out there for somebody to take.</summary>
    private bool CouldFly(EntityUid grid, WGLostShip ship) => ship is { Lost: not null, Left: null } && !TerminatingOrDeleted(grid);

    private void OnTouched(Entity<WGCathedralShipModelComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (ent.Comp.Says.Count > 0)
            return;

        var lost = Lost();
        if (Number(ent) is var number && number >= lost.Count)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-ship-blank"), ent, args.User);
            return;
        }

        var ship = lost[number];
        _popup.PopupEntity(Loc.GetString("wg-cathedral-ship-name", ("ship", ship.Name)), ent, args.User);
        ent.Comp.Next = _timing.CurTime + TimeSpan.FromSeconds(1);
        foreach (var (who, line) in ship.Last)
        {
            ent.Comp.Says.Enqueue(Loc.GetString("wg-cathedral-ship-line", ("name", who), ("line", line)));
        }
    }

    /// <summary>Which of the lost a model is: they are counted as they are first touched, so that no two are the same.</summary>
    private int Number(Entity<WGCathedralShipModelComponent> ent)
    {
        if (ent.Comp.Number >= 0)
            return ent.Comp.Number;

        var most = -1;
        var models = EntityQueryEnumerator<WGCathedralShipModelComponent>();
        while (models.MoveNext(out _, out var other))
        {
            most = Math.Max(most, other.Number);
        }

        return ent.Comp.Number = most + 1;
    }
}
