using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Memory;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Numob;
using Content.Server.Chat.Systems;
using Content.Server.Hands.Systems;
using Content.Server.Popups;
using Content.Server.Shuttles.Components;
using Content.Server._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Damage;
using Content.Shared.Ghost;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared._Mono.Ships.Components;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>On a ship that stands on the Shard: how long she has been by herself, and how far those who measure her have come.</summary>
[RegisterComponent, Access(typeof(WGMeasuredShipSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGMeasuredShipComponent : Component
{
    /// <summary>Bells that she has stood through with nobody aboard.</summary>
    [ViewVariables]
    public int Alone;

    /// <summary>They have been, and won't be again while she stands here.</summary>
    [ViewVariables]
    public bool Measured;

    /// <summary>The plates that are left to be measured, and the number of the last that was.</summary>
    [ViewVariables]
    public readonly Queue<Vector2i> Left = new();

    [ViewVariables]
    public int Number;

    [ViewVariables]
    public readonly EntityUid?[] Masons = new EntityUid?[2];

    /// <summary>Where the first of them stood last. The second goes there and knocks once more.</summary>
    public Vector2? Before;

    /// <summary>When a plate is given up, and when they are next brought.</summary>
    public TimeSpan Until, NextTry;
}

/// <summary>On the Shard's ground: the stone that is cut for each ship, and those that were there before this round.</summary>
[RegisterComponent, Access(typeof(WGMeasuredShipSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGShipStonesComponent : Component
{
    [ViewVariables]
    public readonly Dictionary<EntityUid, EntityUid> Stones = new();

    /// <summary>Those that were left when it sank this round, with the date, and where each stood.</summary>
    [ViewVariables]
    public readonly List<(string Name, string Date, Vector2 At)> Lost = new();

    /// <summary>How many of those have a kerb by the road, or are waiting for one.</summary>
    [ViewVariables]
    public int Told;

    /// <summary>Those whose names aren't on a kerb yet.</summary>
    public readonly Queue<(string Name, string Date, Vector2 At)> Kerbs = new();

    /// <summary>What it remembers of the last round has been cut.</summary>
    public bool Remembered;

    /// <summary>How many stones there are in the wall.</summary>
    [ViewVariables]
    public int Laid;
}

/// <summary>A number in chalk on a ship's plate. It comes off by hand.</summary>
[RegisterComponent]
public sealed partial class WGChalkNumberComponent : Component;

/// <summary>What happens to a ship left alone: two people number its plates, and it gets a stone in the churchyard. One left behind goes to the Slipway.</summary>
public sealed partial class WGMeasuredShipSystem : EntitySystem
{
    /// <summary>Bells she has to stand alone, and plates that get a number.</summary>
    public const int Bells = 3, Plates = 9;

    /// <summary>Tiles from a plate at which they stand, count as arrived and hear a question. Below this speed a ship counts as still.</summary>
    private const float Before = 1.4f, There = 1.5f, Hears = 5f, Stands = 0.2f;

    /// <summary>Tiles from her middle that they come from.</summary>
    private const float ComesFrom = 17f;

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(0.5), PerPlate = TimeSpan.FromSeconds(4), GivesUp = TimeSpan.FromSeconds(14), AnswersAgain = TimeSpan.FromSeconds(8);

    /// <summary>The free places before the north wall of the close, from the middle of the church.</summary>
    private static readonly Vector2i[] Wall = Enumerable.Range(-13, 6).Concat(Enumerable.Range(8, 6)).Select(x => new Vector2i(x, 42)).ToArray();

    private static readonly EntProtoId Stone = "WGCathedralShipStone", Kerb = "WGCathedralShipKerb", Hammer = "WGCathedralToolHammer", Chalk = "CrayonWhite";
    private static readonly SoundSpecifier Knock = new SoundPathSpecifier("/Audio/Effects/metal_thud1.ogg", AudioParams.Default.WithVolume(-6f).WithVariation(0.12f));

    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private RotateToFaceSystem _face = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralMemorySystem _memory = default!;
    [Dependency] private WGCathedralShipLogSystem _log = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGDissenterSystem _dissenters = default!;
    [Dependency] private WGPlayerShipSystem _ships = default!;
    [Dependency] private WGSquadSystem _squads = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private readonly HashSet<EntityUid> _crewed = new();
    private readonly Dictionary<EntityUid, TimeSpan> _answered = new();
    private TimeSpan _next;
    private double _t;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMeasuredShipComponent, ComponentShutdown>(OnShipGone);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<WGChalkNumberComponent, InteractHandEvent>(OnWiped);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
    }

    /// <summary>The ships that were left on it this round, the last of them last.</summary>
    public IEnumerable<(string Name, string Date)> LeftBehind()
    {
        return _world.TryGetGround(out var ground) && TryComp<WGShipStonesComponent>(ground, out var stones)
            ? stones.Lost.Select(ship => (ship.Name, ship.Date))
            : Enumerable.Empty<(string, string)>();
    }

    private void OnWiped(Entity<WGChalkNumberComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-cathedral-chalk-wiped"), args.User, args.User);
        QueueDel(ent);
    }

    /// <summary>A ship that is taken apart under their hands leaves nobody standing there.</summary>
    private void OnShipGone(Entity<WGMeasuredShipComponent> ent, ref ComponentShutdown args)
    {
        End((ent, ent.Comp), false);
    }

    /// <summary>They are asked what they are doing.</summary>
    private void OnSpoke(EntitySpokeEvent args)
    {
        if (args.Channel != null || !HasComp<ActorComponent>(args.Source) || !_world.OnWorld(Transform(args.Source).MapUid) || _feasts.On?.Mute == true)
            return;

        var at = _transform.GetWorldPosition(args.Source);
        var ships = EntityQueryEnumerator<WGMeasuredShipComponent>();
        while (ships.MoveNext(out _, out var ship))
        {
            foreach (var one in ship.Masons)
            {
                if (one is not { } mason || TerminatingOrDeleted(mason) || !_mobs.IsAlive(mason) || Transform(mason).MapUid != Transform(args.Source).MapUid
                    || (_transform.GetWorldPosition(mason) - at).Length() > Hears || _answered.GetValueOrDefault(mason) > _timing.CurTime)
                    continue;

                _answered[mason] = _timing.CurTime + AnswersAgain;
                _table.Say(mason, Loc.GetString("wg-cathedral-measuring"));
                return;
            }
        }
    }

    /// <summary>What is left on it as it sinks with nobody aboard is the Slipway's.</summary>
    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (!_world.TryGetGround(out var ground))
            return;

        var stones = EnsureComp<WGShipStonesComponent>(ground.Value);
        if (args.World.Comp.Phase == WGCathedralPhase.Up && args.From != WGCathedralPhase.Sinking)
        {
            for (; stones.Told < stones.Lost.Count; stones.Told++)
            {
                stones.Kerbs.Enqueue(stones.Lost[stones.Told]);
            }
        }

        if (args.World.Comp.Phase != WGCathedralPhase.Under || args.From == WGCathedralPhase.Tolling)
            return;

        CountCrews();
        foreach (var ship in Standing(ground.Value).ToArray())
        {
            End(ship, false);
            if (_crewed.Contains(ship) || !_log.LeaveBehind(ship))
                continue;

            var date = DateTime.UtcNow.ToString("d MMMM", CultureInfo.InvariantCulture);
            stones.Lost.Add((Name(ship), date, _transform.GetWorldPosition(ship) - ground.Value.Comp.Origin));
            if (stones.Stones.TryGetValue(ship, out var stone) && !TerminatingOrDeleted(stone))
                Cut(stone, Name(ship), date);
            Log.Info($"{ToPrettyString(ship)} was left on the Shard as it sank.");
        }
    }

    /// <summary>The ships that people fly and that stand on the ground now.</summary>
    private IEnumerable<EntityUid> Standing(EntityUid ground)
    {
        var grids = EntityQueryEnumerator<ShuttleComponent, MapGridComponent, TransformComponent>();
        while (grids.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (xform.MapUid == ground && uid != ground && _ships.IsPlayerShip(uid) && HasComp<VesselComponent>(uid) && !HasComp<WGMirrorShipComponent>(uid)
                && (!TryComp<Robust.Shared.Physics.Components.PhysicsComponent>(uid, out var body) || body.LinearVelocity.Length() < Stands))
                yield return uid;
        }
    }

    private void CountCrews()
    {
        _crewed.Clear();
        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid is { } grid && !HasComp<GhostComponent>(uid) && _mobs.IsAlive(uid))
                _crewed.Add(grid);
        }

        _log.CountInVehicles(_crewed);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var t = WGCathedralBreath.At(now);
        var rang = _t < WGCathedralBreath.Stroke && t >= WGCathedralBreath.Stroke;
        _t = t;
        if (!rang && now < _next || !_world.TryGetGround(out var ground) || ground.Value.Comp.Plan is not { } plan)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        CountCrews();
        if (rang)
            Bell(ground.Value, plan);

        var ships = EntityQueryEnumerator<WGMeasuredShipComponent, MapGridComponent>();
        while (ships.MoveNext(out var uid, out var ship, out var grid))
        {
            if (Transform(uid).MapUid != ground.Value.Owner)
            {
                End((uid, ship), false);
                _log.TakenAway(uid);
                RemCompDeferred<WGMeasuredShipComponent>(uid);
            }
            else if (ship.Left.Count > 0)
                Measure(ground.Value, (uid, ship, grid), now);
        }
    }

    private void Bell(Entity<WGCathedralLandComponent> ground, WGCathedralPlan plan)
    {
        var stones = EnsureComp<WGShipStonesComponent>(ground);
        foreach (var uid in Standing(ground).ToArray())
        {
            var ship = EnsureComp<WGMeasuredShipComponent>(uid);
            if (!stones.Stones.ContainsKey(uid) && Lay(ground, stones, Name(uid), null) is { } stone)
                stones.Stones[uid] = stone;
            ship.Alone = _crewed.Contains(uid) ? 0 : ship.Alone + 1;
            if (ship.Alone >= Bells && !ship.Measured && ship.Left.Count == 0)
                Begin((uid, ship));
        }

        if (!stones.Remembered && _memory.Last is { } last)
        {
            stones.Remembered = true;
            var fields = plan.Sites.Where(site => site.Kind == WGCathedralSiteKind.Landing).Select(site => (Vector2) site.Heart).DefaultIfEmpty(new Vector2(0f, -60f)).First();
            foreach (var (name, date) in last.Ships)
            {
                Lay(ground, stones, name, date);
                stones.Kerbs.Enqueue((name, date, fields));
            }
        }

        // One to a bell, and never while somebody looks.
        if (stones.Kerbs.TryPeek(out var next) && RoadsideNear(ground, plan, next.At) is { } side)
        {
            stones.Kerbs.Dequeue();
            Cut(SpawnAttachedTo(Kerb, side), next.Name, next.Date);
        }
    }

    /// <summary>Has a stone set in the wall for a ship, if there is a place left and nobody is looking.</summary>
    private EntityUid? Lay(Entity<WGCathedralLandComponent> ground, WGShipStonesComponent stones, string name, string? date)
    {
        if (stones.Laid >= Wall.Length)
            return null;

        var at = ground.Comp.Origin + Wall[stones.Laid] + new Vector2(0.5f, 0.5f);
        if (date == null && !_table.IsUnseen(ground, at))
            return null;

        stones.Laid++;
        var stone = SpawnAttachedTo(Stone, new EntityCoordinates(ground, at));
        Cut(stone, name, date);
        return stone;
    }

    private void Cut(EntityUid stone, string name, string? date)
    {
        var ship = FormattedMessage.EscapeText(name);
        _meta.SetEntityDescription(stone, date == null
            ? Loc.GetString("wg-cathedral-ship-stone", ("ship", ship))
            : Loc.GetString("wg-cathedral-ship-stone-date", ("ship", ship), ("date", date)));
    }

    /// <summary>A free place beside the road nearest to somewhere, out of everybody's sight.</summary>
    private EntityCoordinates? RoadsideNear(Entity<WGCathedralLandComponent> ground, WGCathedralPlan plan, Vector2 near)
    {
        foreach (var tile in plan.Cells.Where(pair => pair.Value == WGCathedralCell.Verge).Select(pair => pair.Key).OrderBy(tile => (tile - near).LengthSquared()).Take(200))
        {
            var at = ground.Comp.Origin + tile + new Vector2(0.5f, 0.5f);
            if (!_table.IsUnseen(ground, at))
                return null;

            if (_squads.IsClear(ground, at) && !_lookup.GetEntitiesInRange<WGShipKerbComponent>(new MapCoordinates(at, Transform(ground).MapID), 2.5f).Any())
                return new EntityCoordinates(ground, at);
        }

        return null;
    }

    /// <summary>Picks the plates that would cut well: some of the outermost, one after another round her.</summary>
    private void Begin(Entity<WGMeasuredShipComponent> ship)
    {
        if (!TryComp<MapGridComponent>(ship, out var grid))
            return;

        var tiles = _maps.GetAllTiles(ship, grid).Select(tile => tile.GridIndices).ToHashSet();
        var middle = grid.LocalAABB.Center;
        var outer = tiles.Where(tile => Outward(tiles, tile) != null)
            .OrderBy(tile => (tile + new Vector2(0.5f, 0.5f) - middle).ToAngle().Theta).ToList();
        for (var i = 0; i < Math.Min(Plates, outer.Count); i++)
        {
            ship.Comp.Left.Enqueue(outer[i * outer.Count / Math.Min(Plates, outer.Count)]);
        }

        ship.Comp.Number = 0;
        ship.Comp.Before = null;
        ship.Comp.Until = _timing.CurTime + GivesUp;
        Log.Info($"{ToPrettyString(ship)} is measured.");
    }

    private static Vector2i? Outward(HashSet<Vector2i> tiles, Vector2i tile)
    {
        foreach (var side in new[] { Vector2i.Down, Vector2i.Left, Vector2i.Right, Vector2i.Up })
        {
            if (!tiles.Contains(tile + side))
                return side;
        }

        return null;
    }

    private void Measure(Entity<WGCathedralLandComponent> ground, Entity<WGMeasuredShipComponent, MapGridComponent> ship, TimeSpan now)
    {
        var comp = ship.Comp1;
        if (_crewed.Contains(ship))
        {
            // They nod, and go past.
            comp.Alone = 0;
            End((ship, comp), false);
            return;
        }

        // Whoever is left goes home, and nobody comes to her again.
        if (comp.Masons.Any(IsHurt))
        {
            End((ship, comp), true);
            return;
        }

        var tile = comp.Left.Peek();
        var tiles = _maps.GetAllTiles(ship, ship.Comp2).Select(one => one.GridIndices).ToHashSet();
        if (!tiles.Contains(tile) || Outward(tiles, tile) is not { } side)
        {
            comp.Left.Dequeue();
            return;
        }

        var plate = Vector2.Transform(tile + new Vector2(0.5f, 0.5f), _transform.GetWorldMatrix(ship));
        var stand = Vector2.Transform(tile + new Vector2(0.5f, 0.5f) + (Vector2) side * Before, _transform.GetWorldMatrix(ship));
        Bring(ground, comp, plate, now);
        var there = now >= comp.Until;
        if (Mason(comp, 0) is { } first)
        {
            Send(ground, first, stand);
            there |= (_transform.GetWorldPosition(first) - stand).Length() < There;
            if (Mason(comp, 1) is { } second)
                Send(ground, second, comp.Before ?? stand + (Vector2) side * Before);
        }
        else if (!_table.IsNear(ground, plate, WGTimetableSystem.Far))
            there |= now >= comp.Until - GivesUp + PerPlate;

        if (!there)
            return;

        comp.Left.Dequeue();
        comp.Number++;
        comp.Before = stand;
        comp.Until = now + GivesUp;
        SpawnAttachedTo($"WGCathedralChalk{comp.Number}", new EntityCoordinates(ship, tile + new Vector2(0.5f, 0.5f)));
        _audio.PlayPvs(Knock, new EntityCoordinates(ship, tile + new Vector2(0.5f, 0.5f)));
        if (Mason(comp, 0) is { } who)
            _face.TryFaceCoordinates(who, plate);
        if (comp.Left.Count == 0)
            End((ship, comp), true);
    }

    private bool IsHurt(EntityUid? mason)
    {
        return mason is { } one && (TerminatingOrDeleted(one) || !_mobs.IsAlive(one) || CompOrNull<DamageableComponent>(one)?.TotalDamage > 0);
    }

    private EntityUid? Mason(WGMeasuredShipComponent ship, int number)
    {
        return ship.Masons[number] is { } mason && !TerminatingOrDeleted(mason) && _mobs.IsAlive(mason) ? mason : null;
    }

    private void Send(EntityUid ground, EntityUid mason, Vector2 to)
    {
        if ((_transform.GetWorldPosition(mason) - to).Length() < There)
            _commands.Clear(mason, MobOrdersSystem.OrderIssuer);
        else if (!TryComp<MobCommandComponent>(mason, out var command) || command.Kind != MobCommandKind.Retreat || (_transform.ToWorldPosition(command.Point) - to).Length() > 0.5f)
            _commands.Command(mason, MobCommand.Retreat(new EntityCoordinates(ground, to), 0.8f, issuer: MobOrdersSystem.OrderIssuer, priority: MobCommand.Encounter));
    }

    /// <summary>Has the two of them come, if there is somebody to see them and nobody who sees them come.</summary>
    private void Bring(Entity<WGCathedralLandComponent> ground, WGMeasuredShipComponent ship, Vector2 plate, TimeSpan now)
    {
        if (ship.Masons.Any(one => one != null) || now < ship.NextTry || !_table.IsNear(ground, plate, WGTimetableSystem.Far) || !TryComp<WGTimetableComponent>(ground, out var table))
            return;

        ship.NextTry = now + TimeSpan.FromSeconds(3);
        for (var i = 0; i < 12; i++)
        {
            var at = plate + _random.NextAngle().ToVec() * ComesFrom;
            if (!_table.IsUnseen(ground, at) || !_squads.IsClear(ground, at) || !_squads.IsClear(ground, at + Vector2.UnitX))
                continue;

            for (var k = 0; k < ship.Masons.Length; k++)
            {
                var mason = _table.MakePilgrim((ground, table), _random.Next(100000), new EntityCoordinates(ground, at + new Vector2(k, 0f)));
                RemComp<WGWatcherComponent>(mason);
                _hands.TryPickupAnyHand(mason, SpawnAttachedTo(k == 0 ? Chalk : Hammer, Transform(mason).Coordinates), checkActionBlocker: false);
                ship.Masons[k] = mason;
            }

            ship.Until = now + GivesUp + GivesUp;
            return;
        }
    }

    private void End(Entity<WGMeasuredShipComponent?> ship, bool measured)
    {
        if (!Resolve(ship, ref ship.Comp, false))
            return;

        for (var i = 0; i < ship.Comp.Masons.Length; i++)
        {
            if (Mason(ship.Comp, i) is { } mason)
            {
                _commands.Clear(mason, MobOrdersSystem.OrderIssuer);
                _dissenters.WalkOff(mason);
                _answered.Remove(mason);
            }

            ship.Comp.Masons[i] = null;
        }

        ship.Comp.Left.Clear();
        ship.Comp.Measured |= measured;
    }
}

/// <summary>A stone beside a road with the name of a ship that was left there.</summary>
[RegisterComponent]
public sealed partial class WGShipKerbComponent : Component;
