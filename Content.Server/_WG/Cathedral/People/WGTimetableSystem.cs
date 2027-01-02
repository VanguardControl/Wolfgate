using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server.Body.Components;
using Content.Server._Mono.Cleanup;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Numob;
using Content.Server.Carrying;
using Content.Server.Chat.Systems;
using Content.Server.Doors.Systems;
using Content.Server.Humanoid;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Server.Physics.Controllers;
using Content.Server.Station.Systems;
using Content.Server._WG.Cathedral.News;
using Content.Shared.Body.Components;
using Content.Shared.Body.Prototypes;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Prisoners;
using Content.Shared.Damage;
using Content.Shared.Doors.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Ghost;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.SSDIndicator;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.People;

/// <summary>Walks the timetable's people. A line gets a body only near a player, and the body's own mind sleeps while it is walked.</summary>
public sealed partial class WGTimetableSystem : EntitySystem
{
    /// <summary>Tiles from the nearest player at which a line gets a body, if none of them would see it come.</summary>
    public const float Near = 24f;

    /// <summary>Tiles from everybody at which a body is put away.</summary>
    public const float Far = 32f;

    /// <summary>How long a body waits for somebody to come back to it before it is taken apart. Whoever has the line looks the same each time.</summary>
    private static readonly TimeSpan KeptWaiting = TimeSpan.FromMinutes(3);

    /// <summary>What the Shard's people have for a body. It has no lungs and no stomach.</summary>
    private static readonly ProtoId<BodyPrototype> LightBody = "WGPilgrim";

    /// <summary>Most bodies brought between one look and the next, since each is a whole person.</summary>
    private const int MostAtOnce = 4;

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.5);

    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private DoorSystem _doors = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private HumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private RotateToFaceSystem _face = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StationSpawningSystem _gear = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralEyesSystem _eyes = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGSquadSystem _squads = default!;

    /// <summary>Where the players on the ground are now, from its middle, and whether each is a ghost.</summary>
    private readonly List<(EntityUid Uid, Vector2 At, bool Ghost)> _near = new();

    private EntityQuery<DoorComponent> _doorQuery;
    private EntityQuery<MapGridComponent> _gridQuery;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        _doorQuery = GetEntityQuery<DoorComponent>();
        _gridQuery = GetEntityQuery<MapGridComponent>();
        UpdatesAfter.Add(typeof(NPCSteeringSystem));
        UpdatesBefore.Add(typeof(MoverController));
        SubscribeLocalEvent<WGCathedralBuiltEvent>(OnBuilt);
        SubscribeLocalEvent<WGCathedralStillEvent>(OnStill);
        SubscribeLocalEvent<WGTimetableComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGTimetableWalkerComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGTimetableWalkerComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGTimetableWalkerComponent, PullStartedMessage>(OnPulled);
        SubscribeLocalEvent<WGTimetableWalkerComponent, NPCStayAwakeEvent>(OnStayAwake);
        SubscribeLocalEvent<WGTimetableWalkerComponent, PlayerAttachedEvent>((uid, walker, _) => Lose((uid, walker)));
        InitializeKept();
    }

    private void OnBuilt(ref WGCathedralBuiltEvent args)
    {
        if (!TryComp<WGTimetableComponent>(args.Ground, out var table) || args.Ground.Comp.Plan is not { } plan)
            return;

        var seed = args.Ground.Comp.Seed ?? 0;
        table.Drawing = Task.Run(() => WGTimetableBuilder.Build(plan, seed));
    }

    private void OnShutdown(Entity<WGTimetableComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Away is { } away)
            QueueDel(away);
        TakeBack();
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        _empty.Clear();
        var grounds = EntityQueryEnumerator<WGTimetableComponent, WGCathedralLayerComponent>();
        while (grounds.MoveNext(out var uid, out var table, out var layer))
        {
            if (table.Table == null)
            {
                if (table.Drawing is { IsCompleted: true })
                    TakeUp((uid, table));
                continue;
            }

            Keep(table, now);
            if (now >= table.NextLook)
            {
                table.NextLook = now + LookEvery;
                Fill((uid, table), now);
                MindShips((uid, table), layer);
                Look((uid, table), layer, now);
                Murmur((uid, table), layer, now);
            }

            if (table.Coming.TryDequeue(out var line))
                TryBring((uid, table), layer, line, now);
            Meet((uid, table), layer, now);
            Miss((uid, table), layer, now);
        }

        WalkThem(now, frameTime);
        Answer(now);
    }

    private void TakeUp(Entity<WGTimetableComponent> ground)
    {
        var drawing = ground.Comp.Drawing!;
        ground.Comp.Drawing = null;
        if (drawing.IsFaulted)
        {
            Log.Error($"The timetable of {ToPrettyString(ground)} could not be drawn: {drawing.Exception}");
            RemComp<WGTimetableComponent>(ground);
            return;
        }

#pragma warning disable RA0004 // It is done.
        var table = drawing.Result;
#pragma warning restore RA0004
        ground.Comp.Table = ground.Comp.Drawn = table;
        ground.Comp.Bodies = new EntityUid?[table.Lines.Length];
        ground.Comp.Gone = new bool[table.Lines.Length];
        // Beadles aren't there until they are mustered, nor hounds until they are let out, nor anybody who has yet to stay.
        Array.Fill(ground.Comp.Gone, true, table.Beadles, table.Lines.Length - table.Beadles);
        ground.Comp.Met = Walked(ground, _timing.CurTime);
        Log.Info($"{table.Stays} people walk {ToPrettyString(ground)}, and {table.Meets.Length} pairs of them meet in each turn.");
    }

    /// <summary>Gives a body to each line that has come near somebody, and puts away those that nobody is near any more.</summary>
    private void Look(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, TimeSpan now)
    {
        _near.Clear();
        foreach (var (_, mob, outside) in _world.Present())
        {
            var xform = Transform(outside);
            if (xform.MapUid == ground.Owner && (outside == mob || !_near.Exists(one => one.Uid == outside)))
                _near.Add((outside, _transform.GetWorldPosition(xform) - layer.Centre, HasComp<GhostComponent>(mob)));
        }

        var table = ground.Comp;
        var cleared = false;
        table.Coming.Clear();
        foreach (var gone in table.KeptFor.Keys.Where(uid => TerminatingOrDeleted(uid)).ToArray())
        {
            table.KeptFor.Remove(gone);
        }

        SetOut(table, now);
        HandOut(ground, now);
        MindGaps(ground, layer, now);
        for (var i = 0; i < table.Bodies.Length; i++)
        {
            if (KeepIn(ground, layer, i, now))
                continue;

            if (table.Bodies[i] is { } body)
            {
                if (TerminatingOrDeleted(body))
                    table.Gone[i] = true;
                else if (Transform(body).MapUid == table.Away)
                {
                    if (IsWanted(table, i, now))
                        table.Coming.Enqueue(i);
                    else if (!cleared && IsSpare(body, now))
                    {
                        cleared = true;
                        table.Bodies[i] = null;
                        Del(body);
                    }
                }
                else if (TryComp<WGTimetableWalkerComponent>(body, out var walker) && !walker.Lost && IsLoose(ground, body)
                         && Nearest(_transform.GetWorldPosition(body) - layer.Centre) > Far)
                    PutAway(ground, body);

                if (table.Gone[i])
                    table.Bodies[i] = null;
                continue;
            }

            if (!table.Gone[i] && _near.Count > 0 && IsWanted(table, i, now))
                table.Coming.Enqueue(i);
        }

        OpenDoors(ground);
    }

    private static bool IsSent(WGTimetableComponent table, int line)
    {
        return table.Sent.Count > 0 && table.Sent.Contains(table.Table!.SquadOf(line));
    }

    /// <summary>Tiles from a place to the nearest player.</summary>
    public float Nearest(Vector2 at, bool ghosts = true)
    {
        var best = float.MaxValue;
        foreach (var (_, player, ghost) in _near)
        {
            if (ghosts || !ghost)
                best = Math.Min(best, (player - at).LengthSquared());
        }

        return MathF.Sqrt(best);
    }

    /// <summary>Whether any player on the ground is within so many tiles of a place on it.</summary>
    public bool IsNear(EntityUid ground, Vector2 at, float range)
    {
        return TryComp<WGCathedralLayerComponent>(ground, out var layer) && Nearest(at - layer.Centre, false) <= range;
    }

    /// <summary>Whether any player on the ground is within so many tiles of somebody there.</summary>
    public bool IsNear(EntityUid uid, float range)
    {
        return Transform(uid).MapUid is { } map && IsNear(map, _transform.GetWorldPosition(uid), range);
    }

    /// <summary>Whether something could come or go at a place, from the middle of the church, without any player on the ground seeing it.</summary>
    public bool IsUnseen(Vector2 at)
    {
        foreach (var (mob, player, ghost) in _near)
        {
            if (!ghost && !_eyes.IsUnseen(mob, at - player))
                return false;
        }

        return true;
    }

    /// <summary>The same for a place in the world.</summary>
    public bool IsUnseen(EntityUid ground, Vector2 at)
    {
        return !TryComp<WGCathedralLayerComponent>(ground, out var layer) || IsUnseen(at - layer.Centre);
    }

    /// <summary>Whether a line has come near enough to somebody to need its body, and there is still room for it.</summary>
    private bool IsWanted(WGTimetableComponent table, int line, TimeSpan now)
    {
        return table.Coming.Count < MostAtOnce && !IsSent(table, line) && IsComing(table, Where(table, line, now).At);
    }

    /// <summary>Whether whoever walks a line is alive and nowhere: they have no body yet, or it has been put away. False for one that was carried off.</summary>
    public bool IsAway(Entity<WGTimetableComponent> ground, int line)
    {
        return !ground.Comp.Gone[line] && (ground.Comp.Bodies[line] is not { } body || !TerminatingOrDeleted(body) && Transform(body).MapUid == ground.Comp.Away);
    }

    /// <summary>Whether somebody stands on the ground itself, in nobody's arms and aboard no ship.</summary>
    private bool IsLoose(EntityUid ground, EntityUid body)
    {
        return Transform(body).GridUid == ground && !HasComp<BeingCarriedComponent>(body);
    }

    private bool IsComing(WGTimetableComponent table, Vector2 at)
    {
        return Nearest(at) <= Near && IsUnseen(at) && !InShip(table, at);
    }

    private void TryBring(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, int line, TimeSpan now)
    {
        // It may have been brought by something else, sent off or killed since the look.
        if (!IsAway(ground, line) || IsSent(ground.Comp, line))
            return;

        var place = Where(ground, line, now);
        if (!IsComing(ground, place.At))
            return;

        if (Bring(ground, line, new EntityCoordinates(ground, layer.Centre + place.At)) is { } brought)
            _transform.SetLocalRotation(brought, place.Facing.ToWorldAngle());
    }

    /// <summary>Puts whoever walks a line on the ground somewhere, and makes their body if this is the first time.</summary>
    public EntityUid? Bring(Entity<WGTimetableComponent> ground, int line, EntityCoordinates at)
    {
        if (ground.Comp.Bodies[line] is not { } body || TerminatingOrDeleted(body))
        {
            if (ground.Comp.Gone[line] || MakeBody(ground, line, at) is not { } made)
            {
                ground.Comp.Gone[line] = true;
                return null;
            }

            return ground.Comp.Bodies[line] = made;
        }

        if (TryComp<WGTimetableWalkerComponent>(body, out var walker))
            walker.Behind = 0;
        RemComp<CleanupImmuneComponent>(body);
        _transform.SetCoordinates(body, at);
        return body;
    }

    /// <summary>Someone who walks a line: the same person in every round, by its seed.</summary>
    private EntityUid? MakeBody(Entity<WGTimetableComponent> ground, int line, EntityCoordinates at)
    {
        var table = ground.Comp.Table!;
        var squad = table.SquadOf(line);
        EntityUid body;
        if (line >= table.Stays)
        {
            body = MakeStayed(ground, line, at);
        }
        else if (squad < 0)
        {
            body = MakePilgrim(ground, table.Lines[line].Seed, at, walks: true);
        }
        else if (WGCathedralTimetable.IsPack(squad))
        {
            var ev = new WGHoundBodyEvent(ground, squad - WGCathedralTimetable.Squads, line - table.LineOf(squad), at);
            RaiseLocalEvent(ref ev);
            if (ev.Body is not { } hound)
                return null;

            body = hound;
        }
        else
        {
            var ev = new WGBeadleBodyEvent(ground, squad, line - table.LineOf(squad), at);
            RaiseLocalEvent(ref ev);
            if (ev.Body is not { } beadle)
                return null;

            body = beadle;
        }

        var walker = EnsureComp<WGTimetableWalkerComponent>(body);
        walker.Ground = ground;
        walker.Line = line;
        walker.Squad = squad;
        Settle((body, walker));
        return body;
    }

    /// <summary>
    /// One of the Shard's people, the same for the same seed. <paramref name="number"/> picks which of the folk instead of the seed. Whoever
    /// <paramref name="walks"/> has what they take on the road with them.
    /// </summary>
    public EntityUid MakePilgrim(Entity<WGTimetableComponent> ground, int seed, EntityCoordinates at, EntProtoId? proto = null, int? number = null, bool walks = false)
    {
        var body = SpawnAttachedTo(proto ?? ground.Comp.Body, at);
        Lighten(body);
        Dress(body, seed, ground.Comp, number, walks);
        return body;
    }

    /// <summary>Takes off what only a player has a use for, and what a body without lungs or a stomach can't have.</summary>
    public void Lighten(EntityUid body)
    {
        // Nobody plays them, so they never look like somebody who has lost their connection.
        RemComp<SSDIndicatorComponent>(body);
        if (CompOrNull<BodyComponent>(body)?.Prototype != LightBody)
            return;

        RemComp<RespiratorComponent>(body);
        RemComp<HungerComponent>(body);
        RemComp<ThirstComponent>(body);
    }

    /// <summary>Has so many squads of beadles walk their rounds. None is ever sent home.</summary>
    public void Muster(Entity<WGTimetableComponent> ground, int squads)
    {
        if (ground.Comp.Table is not { } table)
            return;

        for (; ground.Comp.Mustered < Math.Min(squads, WGCathedralTimetable.Squads); ground.Comp.Mustered++)
        {
            Array.Fill(ground.Comp.Gone, false, table.LineOf(ground.Comp.Mustered), WGCathedralTimetable.SquadSize);
        }
    }

    /// <summary>Has a pack of hounds walk its round. False while there is no timetable yet.</summary>
    public bool LetOut(Entity<WGTimetableComponent> ground, int pack)
    {
        if (ground.Comp.Table is not { } table)
            return false;

        ground.Comp.Packs.Add(pack);
        Array.Fill(ground.Comp.Gone, false, table.LineOf(WGCathedralTimetable.Squads + pack), WGCathedralTimetable.PackSize);
        return true;
    }

    private static Random Looks(int seed) => new(seed * 7919 + 13);

    /// <summary>The sex of whoever has a seed, whether or not there is a body yet.</summary>
    public static Sex SexOf(int seed) => Looks(seed).Next(2) == 0 ? Sex.Male : Sex.Female;

    private void Dress(EntityUid body, int seed, WGTimetableComponent table, int? number, bool walks)
    {
        if (!_proto.TryIndex(table.Folk, out var set) || set.Folk.Count == 0)
            return;

        // The first of these numbers is what SexOf goes by, and their voice may have been heard before anybody sees them.
        var random = Looks(seed);
        var sex = random.Next(2) == 0 ? Sex.Male : Sex.Female;
        var who = WGFolk.Of(number ?? random.Next(set.Folk.Count), set.Folk.Count);
        for (var i = 0; number == null && i < set.Folk.Count && Profile(set, who).Sex != sex; i++)
        {
            who = WGFolk.Of(who + 1, set.Folk.Count);
        }

        _humanoid.LoadProfile(body, WGFolk.Shaved(Profile(set, who)).WithAge(random.Next(22, 71)));
        var wears = _proto.Index(set.Folk[who]);
        _gear.EquipStartingGear(body, walks && _proto.TryIndex(wears.Road, out var road) ? new Together(_proto.Index(wears.Robe), road) : _proto.Index(wears.Robe));

        var folk = EnsureComp<WGFolkComponent>(body);
        (folk.Set, folk.As, folk.Number) = (table.Folk, WGFolkAs.Body, who);
        Dirty(body, folk);
    }

    /// <summary>Two sets of gear as one. Where both have something for the same place, the second's goes there.</summary>
    private sealed class Together : IEquipmentLoadout
    {
        public Dictionary<string, EntProtoId> Equipment { get; set; }
        public List<EntProtoId> Inhand { get; set; }
        public Dictionary<string, List<EntProtoId>> Storage { get; set; }

        public Together(IEquipmentLoadout first, IEquipmentLoadout second)
        {
            Equipment = new Dictionary<string, EntProtoId>(first.Equipment);
            Storage = new Dictionary<string, List<EntProtoId>>(first.Storage);
            Inhand = first.Inhand.Concat(second.Inhand).ToList();
            foreach (var (slot, item) in second.Equipment)
            {
                Equipment[slot] = item;
            }

            foreach (var (slot, items) in second.Storage)
            {
                Storage[slot] = items;
            }
        }
    }

    /// <summary>Whether somebody holds just what they set out with.</summary>
    private bool HoldsOwn(EntityUid body)
    {
        var own = CompOrNull<WGFolkComponent>(body) is { } folk && _proto.TryIndex(folk.Set, out var set) && folk.Number >= 0 && folk.Number < set.Folk.Count
                  && _proto.TryIndex(_proto.Index(set.Folk[folk.Number]).Road, out var road) ? road.Inhand : new List<EntProtoId>();
        return _hands.EnumerateHeld(body).Select(held => Prototype(held)?.ID).SequenceEqual(own.Select(item => item.Id));
    }

    private HumanoidCharacterProfile Profile(WGFolkSetPrototype set, int who)
    {
        return _proto.Index(_proto.Index(set.Folk[who]).Profile).Profile;
    }

    /// <summary>Takes a body off the ground, to wait where nothing runs until somebody is near its line again.</summary>
    public void PutAway(Entity<WGTimetableComponent> ground, EntityUid body)
    {
        if (ground.Comp.Away is not { } away || TerminatingOrDeleted(away))
        {
            away = _maps.CreateMap(out _, runMapInit: false);
            _maps.SetPaused(away, true);
            ground.Comp.Away = away;
        }

        // The server's cleanup deletes mobs that are on no grid with nobody near, and the dead aren't replaced.
        EnsureComp<CleanupImmuneComponent>(body);
        Halt(body);
        if (TryComp<WGTimetableWalkerComponent>(body, out var walker))
            walker.PutAway = _timing.CurTime;
        _transform.SetCoordinates(body, new EntityCoordinates(away, Vector2.Zero));
    }

    /// <summary>Whether a body that was put away is just as a new one would be, and has waited long enough.</summary>
    private bool IsSpare(EntityUid body, TimeSpan now)
    {
        return TryComp<WGTimetableWalkerComponent>(body, out var walker) && walker.Squad < 0 && !walker.Lost && now - walker.PutAway > KeptWaiting
               && CompOrNull<BodyComponent>(body)?.Prototype == LightBody
               && CompOrNull<DamageableComponent>(body)?.TotalDamage == FixedPoint2.Zero
               && CompOrNull<WGWatcherComponent>(body) is not { Known.Count: > 0 }
               && CompOrNull<MindContainerComponent>(body)?.HasMind != true
               && HoldsOwn(body)
               && _inventory.TryGetSlotEntity(body, "outerClothing", out _) && _inventory.TryGetSlotEntity(body, "head", out _);
    }

    /// <summary>Brings somebody whom nobody sees to the edge of what is seen from where they are going. From there they walk.</summary>
    public void Hasten(EntityUid uid, EntityCoordinates to)
    {
        const float from = Near + 3f;
        var goal = _transform.ToMapCoordinates(to).Position;
        var way = _transform.GetWorldPosition(uid) - goal;
        if (way.Length() <= from + 3f || Transform(uid).MapUid is not { } map || Seen(_transform.GetMapCoordinates(uid), Near))
            return;

        var place = _squads.Footing(map, goal + Vector2.Normalize(way) * from);
        var at = _transform.ToMapCoordinates(place);
        if (!Seen(at, Near) && !_squads.IsUnderShip(map, at.Position))
            _transform.SetCoordinates(uid, place);
    }

    /// <summary>Doors open for the Shard's own as they come up to them, the Toll's too.</summary>
    private void OpenDoors(Entity<WGTimetableComponent> ground)
    {
        foreach (var body in ground.Comp.Bodies)
        {
            if (body is { } walker && TryComp<WGTimetableWalkerComponent>(walker, out var comp) && comp.Moving)
                OpenDoors(walker);
        }
    }

    /// <summary>
    /// Opens whatever door of the Shard's one of them is about to go through, but none of the Cells'. Aboard a ship it
    /// has to open for whoever leads them.
    /// </summary>
    public void OpenDoors(EntityUid walker, EntityUid? leader = null)
    {
        // On the ground every door is anchored to it, and looking at three tiles is far cheaper than asking physics.
        if (leader == null && Transform(walker) is { } xform && _gridQuery.TryComp(xform.GridUid, out var grid))
        {
            var way = xform.LocalRotation.ToWorldVec();
            var last = new Vector2i(int.MinValue, 0);
            for (var i = 0; i < 3; i++)
            {
                var tile = _maps.LocalToTile(xform.GridUid.Value, grid, xform.Coordinates.Offset(way * (0.6f + i * 0.7f)));
                if (tile == last)
                    continue;

                last = tile;
                foreach (var stood in _maps.GetAnchoredEntities(xform.GridUid.Value, grid, tile))
                {
                    if (_doorQuery.TryComp(stood, out var one) && one.State == DoorState.Closed && CompOrNull<WGCellDoorComponent>(stood) is not { Cell: >= 0 }
                        && _world.IsAshore(Transform(stood)))
                        _doors.TryOpen(stood, one, quiet: true);
                }
            }

            return;
        }

        var at = _transform.GetMapCoordinates(walker);
        var ahead = at.Offset(_transform.GetWorldRotation(walker).ToWorldVec() * 1.3f);
        foreach (var door in _lookup.GetEntitiesInRange<DoorComponent>(ahead, 0.8f))
        {
            if (door.Comp.State != DoorState.Closed || CompOrNull<WGCellDoorComponent>(door) is { Cell: >= 0 })
                continue;

            if (_world.IsAshore(Transform(door)))
                _doors.TryOpen(door, door.Comp, quiet: true);
            else if (leader != null)
                _doors.TryOpen(door, door.Comp, leader, quiet: true);
        }
    }

    private void OnMobState(Entity<WGTimetableWalkerComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
        {
            if (args.NewMobState == MobState.Critical)
                Lose(ent);
            return;
        }

        if (TryComp<WGTimetableComponent>(ent.Comp.Ground, out var table) && ent.Comp.Line < table.Gone.Length)
        {
            table.Gone[ent.Comp.Line] = true;
            table.Bodies[ent.Comp.Line] = null;
        }

        RemCompDeferred<WGTimetableWalkerComponent>(ent);
    }

    private void OnDamaged(Entity<WGTimetableWalkerComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased)
            Lose(ent);
    }

    private void OnPulled(Entity<WGTimetableWalkerComponent> ent, ref PullStartedMessage args)
    {
        if (args.PulledUid == ent.Owner)
            Lose(ent);
    }

    private void OnStayAwake(Entity<WGTimetableWalkerComponent> ent, ref NPCStayAwakeEvent args)
    {
        args.StaysAwake |= ent.Comp.Lost;
    }

    /// <summary>The timetable that is up, and the ground it is on.</summary>
    public bool TryGetTable([NotNullWhen(true)] out Entity<WGTimetableComponent>? ground)
    {
        var grounds = EntityQueryEnumerator<WGTimetableComponent>();
        while (grounds.MoveNext(out var uid, out var comp))
        {
            if (comp.Table == null)
                continue;

            ground = (uid, comp);
            return true;
        }

        ground = null;
        return false;
    }
}
