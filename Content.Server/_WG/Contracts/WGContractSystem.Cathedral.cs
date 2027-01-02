using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Crypts;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Prisoners;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Procession;
using Content.Server._WG.Cathedral.Relics;
using Content.Server._WG.Cathedral.Sight;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Numob;
using Content.Server._WG.Photography;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Contracts;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.Morgue.Components;
using Content.Shared.Preferences;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Contracts;

/// <summary>What a contract is about on the Monolithian Shard. Settled as it is posted, but for whoever is waiting there.</summary>
public sealed class WGShardJob
{
    /// <summary>The chapel it names.</summary>
    public WGCathedralChapelKind? Chapel;

    /// <summary>The relic it names.</summary>
    public EntProtoId? Relic;

    /// <summary>Who it is to bring home and, once somebody has gone for them, where they are.</summary>
    public HumanoidCharacterProfile? Look;
    public EntityUid? Captive;

    /// <summary>The name of the player it is to bring home, alive or not, and of the ship whose recorder is wanted.</summary>
    public string? Player, Ship;

    /// <summary>The rising that it is about.</summary>
    public int Rising;

    /// <summary>The photographs that have been handed in.</summary>
    public bool Plain;
    public bool Sung;

    /// <summary>Somebody of the crew has been hunted there.</summary>
    public bool Hunted;
}

/// <summary>Contracts on the Shard. They go up as it tolls and down as it sinks. Late ones cost nothing.</summary>
public sealed partial class WGContractSystem
{
    /// <summary>Players to a job, the fewest and most that go up, and how many of them may be the same one.</summary>
    private const int ShardPlayers = 20, FewestShard = 3, MostShard = 8, ShardAlike = 2;

    /// <summary>Tiles within which one of the crew must be of a rescued person, a hand-in or a chapel as it falls.</summary>
    private const float WithThem = 10f, HandsIn = 3f, AtChapel = 24f;

    /// <summary>Tiles from any player at which somebody who was brought home is seen to go.</summary>
    private const float SeenToGo = 14f;

    /// <summary>What there is to do once it has sunk, and how much more for a crew that was carried off with it.</summary>
    private static readonly TimeSpan AfterShard = TimeSpan.FromMinutes(5), CarriedOff = TimeSpan.FromMinutes(20);

    /// <summary>How long somebody who was brought home is seen about the station.</summary>
    private static readonly TimeSpan StaysAbout = TimeSpan.FromMinutes(3);

    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private WGCathedralCellSystem _cells = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralSightSystem _shardSight = default!;
    [Dependency] private WGCathedralWorldSystem _shard = default!;

    /// <summary>Those who were brought home, and until when each is seen about.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _home = new();

    /// <summary>What goes up for a player in the Cells, whom one is going up for now, and those it has gone up for.</summary>
    private static readonly ProtoId<WGContractPrototype> PlayerJob = "WGContractShardPlayer";
    private readonly HashSet<string> _sought = new();
    private EntityUid? _seeks;

    /// <summary>Jobs that are still to go up for this rising, and when. The ground may only be made as it begins to toll.</summary>
    private int _shardWork;
    private TimeSpan? _shardAt;
    private static readonly TimeSpan OnceMade = TimeSpan.FromSeconds(5);

    private void InitializeShard()
    {
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnShardPhase);
        SubscribeLocalEvent<WGCathedralMovedEvent>(OnShardMoved);
        SubscribeLocalEvent<WGCathedralChapelEvent>(OnShardChapel);
        SubscribeLocalEvent<WGProcessionBroughtEvent>(OnShardProcession);
        SubscribeLocalEvent<WGPhotoTakenEvent>(OnShardPhoto);
        SubscribeLocalEvent<MobOrderAuthorityEvent>(OnCaptiveAsked);
        SubscribeLocalEvent<WGChapelLikenessComponent, ExaminedEvent>(OnLikenessExamined);
        SubscribeLocalEvent<WGPlayerImprisonedEvent>(OnPlayerImprisoned);
    }

    /// <summary>A player is in the Cells: somebody will pay to have them back, once for each of them.</summary>
    private void OnPlayerImprisoned(ref WGPlayerImprisonedEvent args)
    {
        // Somebody who only had a door shut on them could have asked a friend to do it.
        if (!args.Brought || _shard.Belongs(args.Mob) || _sought.Contains(Name(args.Mob)))
            return;

        _seeks = args.Mob;
        var offer = PostOffer(PlayerJob);
        _seeks = null;
        if (offer == null)
            return;

        offer.AdminPosted = true;
        offer.Deadline = _timing.CurTime + offer.Duration;
        _sought.Add(Name(args.Mob));
        args.Sought = true;
    }

    private void OnShardPhase(ref WGCathedralPhaseEvent args)
    {
        var world = args.World.Comp;
        switch (world.Phase)
        {
            case WGCathedralPhase.Tolling:
                _shardWork = Math.Clamp(_seats.InPlay / ShardPlayers, FewestShard, MostShard);
                return;
            // The bells may also have come to nothing.
            case WGCathedralPhase.Under:
            case WGCathedralPhase.Sinking:
                (_shardWork, _shardAt) = (0, null);
                foreach (var offer in _contracts.Values.Where(c => c.Status == WGContractStatus.Offered && Objective(c) is WGContractShard).ToList())
                {
                    Withdraw(offer.Id);
                }

                break;
        }

        // What everybody has left is known from the moment it is there.
        SetShardDeadlines(args.World);
    }

    /// <summary>The rising that is on now, or else the next one.</summary>
    private int ShardRising()
    {
        if (!_shard.TryGetWorld(out var world))
            return 0;

        return world.Value.Comp.Phase is WGCathedralPhase.Up or WGCathedralPhase.Sinking ? world.Value.Comp.Rises : world.Value.Comp.Rises + 1;
    }

    /// <summary>Puts up what there is to do on this rising, once there is something there to do it to.</summary>
    private void PostShardWork(TimeSpan now)
    {
        if (_shardWork == 0 || !_chapels.TryGet(out _, out var chapels) || chapels.Chapels.Count == 0)
            return;

        _shardAt ??= now + OnceMade;
        if (now < _shardAt)
            return;

        PostShard(_shardWork);
        (_shardWork, _shardAt) = (0, null);
    }

    /// <summary>It stays longer or sinks sooner than it was going to, and so do the jobs on it.</summary>
    private void OnShardMoved(ref WGCathedralMovedEvent args)
    {
        if (args.World.Comp.Phase is WGCathedralPhase.Up or WGCathedralPhase.Sinking)
            SetShardDeadlines(args.World);
    }

    private void SetShardDeadlines(Entity<WGCathedralWorldComponent> world)
    {
        foreach (var contract in _contracts.Values)
        {
            if (contract.Status == WGContractStatus.Active && Objective(contract) is WGContractShard)
                contract.Deadline = ShardDeadline(contract, world);
        }

        _dirty = true;
    }

    /// <summary>When a job on the Shard runs out, as far as anybody can tell now.</summary>
    private TimeSpan ShardDeadline(WGContract contract, Entity<WGCathedralWorldComponent> world)
    {
        var now = _timing.CurTime;
        return world.Comp.Phase switch
        {
            WGCathedralPhase.Up => world.Comp.Sinks + AfterShard,
            WGCathedralPhase.Sinking => world.Comp.Next + AfterShard,
            WGCathedralPhase.Under => now + AfterShard + (CrewMembers(contract).Any(body => _shard.OnWorld(Transform(_shard.Outside(body)).MapUid)) ? CarriedOff : TimeSpan.Zero),
            _ => now + contract.Duration,
        };
    }

    /// <summary>Puts so many jobs on the Shard up, no more than two of a kind. Returns those that went up.</summary>
    public List<WGContract> PostShard(int count)
    {
        var posted = new List<WGContract>();
        var pool = _proto.EnumeratePrototypes<WGContractPrototype>().Where(template => template.Objective is WGContractShard && template.MinPlayers <= _seats.InPlay)
            .OrderBy(template => template.ID).ToList();
        for (var round = 0; round < ShardAlike && posted.Count < count; round++)
        {
            _random.Shuffle(pool);
            foreach (var template in pool)
            {
                if (posted.Count >= count)
                    break;
                if (PostOffer(template.ID) is not { } offer)
                    continue;

                // It holds none of its contractor's places, and is up for as long as there is time to do it in.
                offer.AdminPosted = true;
                offer.Deadline = _timing.CurTime + offer.Duration;
                posted.Add(offer);
            }
        }

        Log.Info($"Work on the Shard is posted: {string.Join(", ", posted.Select(offer => offer.Prototype))}.");
        return posted;
    }

    /// <summary>Rolls a job on the Shard; null if the objective is none of these.</summary>
    private bool? TryRollShard(WGContract contract)
    {
        if (Objective(contract) is not WGContractShard objective)
            return null;

        if (!_shard.TryGetGround(out var ground) || _shard.TryGetWorld(out var world) && world.Value.Comp.Phase is WGCathedralPhase.Under or WGCathedralPhase.Sinking)
            return false;

        var job = contract.Shard = new WGShardJob { Rising = ShardRising() };
        contract.Destination = contract.Home;
        var others = _contracts.Values.Where(c => c != contract && c.Shard != null && c.Status is WGContractStatus.Offered or WGContractStatus.Active).ToList();
        switch (objective)
        {
            case WGContractLikeness:
            case WGContractSilence:
            {
                if (!_chapels.TryGet(out _, out var chapels))
                    return false;

                // Each of a kind asks for another chapel.
                var options = chapels.Chapels.Where(chapel => chapel.State == WGChapelState.Stands
                    && others.All(c => c.Shard!.Chapel != chapel.Kind || c.Prototype != contract.Prototype)).ToList();
                if (options.Count == 0)
                    return false;

                job.Chapel = _random.Pick(options).Kind;
                contract.Count = objective is WGContractLikeness { Both: true } ? 2 : 1;
                return true;
            }
            case WGContractRelic relic:
            {
                var options = new List<EntProtoId>();
                var relics = EntityQueryEnumerator<WGRelicComponent, MetaDataComponent>();
                while (relics.MoveNext(out _, out var comp, out var meta))
                {
                    if (!comp.Taken && meta.EntityPrototype is { } proto && relic.Relics.Contains(proto.ID) && others.All(c => c.Shard!.Relic != proto.ID))
                        options.Add(proto.ID);
                }

                if (options.Count == 0)
                    return false;

                job.Relic = _random.Pick(options);
                return true;
            }
            case WGContractRecorder:
            {
                var options = new List<string>();
                var boxes = EntityQueryEnumerator<WGRecorderComponent>();
                while (boxes.MoveNext(out _, out var box))
                {
                    if (box is { Kind: WGRecorderKind.Ship, Stands: not null } && others.All(c => c.Shard!.Ship != box.Whose))
                        options.Add(box.Whose);
                }

                if (options.Count == 0)
                    return false;

                job.Ship = _random.Pick(options);
                return true;
            }
            case WGContractBringHome { Kind: WGContractCaptiveKind.Player }:
                // Never for nobody in particular.
                if (_seeks is not { } player)
                    return false;

                (job.Captive, job.Player) = (player, Name(player));
                return true;
            case WGContractBringHome { Kind: WGContractCaptiveKind.Dead }:
            {
                var bodies = new List<EntityUid>();
                var visitors = EntityQueryEnumerator<WGPlaceKeptComponent, TransformComponent>();
                while (visitors.MoveNext(out var uid, out _, out var xform))
                {
                    if (_mobState.IsDead(uid) && _shard.OnWorld(xform.MapUid) && others.All(c => c.Shard!.Captive != uid))
                        bodies.Add(uid);
                }

                if (bodies.Count == 0)
                    return false;

                var left = _random.Pick(bodies);
                (job.Captive, job.Player) = (left, Name(left));
                return true;
            }
            case WGContractBringHome bring:
                if (Waits(ground.Value, bring.Kind).Count == 0)
                    return false;

                job.Look = HumanoidCharacterProfile.RandomWithSpecies();
                return true;
            case WGContractProcession procession:
                contract.Count = procession.Count;
                return _proto.HasIndex(procession.Lent);
        }

        return false;
    }

    /// <summary>Where somebody could be waiting: a tile inside a cell, or a passage of the crypts away from everything.</summary>
    private List<EntityCoordinates> Waits(Entity<WGCathedralLandComponent> ground, WGContractCaptiveKind kind)
    {
        var land = ground.Comp;
        var waits = new List<EntityCoordinates>();
        if (land.Plan is not { } plan)
            return waits;

        if (kind == WGContractCaptiveKind.Prisoner)
        {
            if (!_chapels.TryGet(out _, out var chapels) || chapels.Chapels.Find(chapel => chapel.Kind == WGCathedralChapelKind.Cells) is not { State: WGChapelState.Stands })
                return waits;

            foreach (var place in WGCathedralChapelSystem.Places(land, WGCathedralChapelKind.Cells, WGCathedralPostKind.Captive))
            {
                if (IsClearTile(place.Grid, Comp<MapGridComponent>(place.Grid), place.Tile))
                    waits.Add(new EntityCoordinates(place.Grid, place.Tile + new Vector2(0.5f, 0.5f)));
            }

            return waits;
        }

        if (land.Below is not { } crypts || !TryComp<MapGridComponent>(crypts, out var below))
            return waits;

        foreach (var (tile, cell) in plan.Crypts)
        {
            if (cell == WGCathedralCell.Passage && (tile - plan.RoundRoom).Length > 24f && plan.WaysDown.All(stair => (stair.Tile - tile).Length > 12f)
                && IsClearTile(crypts, below, land.Origin + tile))
                waits.Add(new EntityCoordinates(crypts, land.Origin + tile + new Vector2(0.5f, 0.5f)));
        }

        return waits;
    }

    /// <summary>Puts whoever a job is about where they wait, or hands out what is lent for it; null if the objective is none of these.</summary>
    private bool? TryStartShard(WGContract contract, WGContractObjective objective, EntityUid board)
    {
        if (objective is not WGContractShard || contract.Shard is not { } job)
            return null;

        if (!_shard.TryGetGround(out var ground))
            return false;

        if (_shard.TryGetWorld(out var world))
        {
            if (world.Value.Comp.Phase is WGCathedralPhase.Under or WGCathedralPhase.Sinking)
                return false;

            contract.Deadline = ShardDeadline(contract, world.Value);
        }

        switch (objective)
        {
            case WGContractBringHome { Kind: WGContractCaptiveKind.Player or WGContractCaptiveKind.Dead }:
                // Nobody is paid for bringing themselves home.
                return job.Captive is { } player && !TerminatingOrDeleted(player) && !CrewMembers(contract).Contains(player);
            case WGContractSilence:
                return _chapels.TryGet(out _, out var chapels) && chapels.Chapels.Exists(chapel => chapel.Kind == job.Chapel && chapel.State == WGChapelState.Stands);
            case WGContractRelic:
                return IsAbout(job.Relic);
            case WGContractBringHome { Mob: { } mob } bring:
            {
                var waits = Waits(ground.Value, bring.Kind);
                if (waits.Count == 0 || job.Look is not { } look)
                    return false;

                var captive = SpawnAtPosition(mob, _random.Pick(waits));
                _humanoid.LoadProfile(captive, look);
                _meta.SetEntityName(captive, look.Name);
                EnsureComp<WGContractCaptiveComponent>(captive).Contract = contract.Id;
                // They keep where they are until the crew says otherwise.
                _commands.Command(captive, MobCommand.Hold(Transform(captive).Coordinates, issuer: MobOrdersSystem.OrderIssuer));
                job.Captive = captive;
                if (bring.Kind == WGContractCaptiveKind.Prisoner)
                    _cells.LockUp(captive);
                return true;
            }
            case WGContractProcession procession:
                if (BoardDrop(board) is not { } coords)
                    return false;

                Track(contract, SpawnAtPosition(procession.Lent, coords));
                return true;
        }

        return true;
    }

    /// <summary>Checks a job on the Shard. One that can't be done any more is called off, and costs nothing.</summary>
    private void CheckShard(WGContract contract, WGContractObjective objective)
    {
        if (contract.Shard is not { } job)
            return;

        switch (objective)
        {
            case WGContractBringHome { Kind: WGContractCaptiveKind.Dead }:
                if (job.Captive is not { } body || TerminatingOrDeleted(body))
                    Void(contract, "wg-contract-reason-body-gone");
                // Whoever gets up again on the way is as welcome as they would be in a drawer.
                else if (_station.GetOwningStation(body) is { } morgue && ContractorHomes().ContainsValue(morgue) && Attended(contract, body, WithThem)
                         && (!_mobState.IsDead(body) || HasComp<MorgueComponent>(Transform(body).ParentUid)))
                    Complete(contract);
                break;
            case WGContractBringHome:
                if (job.Captive is not { } captive || TerminatingOrDeleted(captive))
                    Void(contract, "wg-contract-reason-captive-gone");
                else if (job.Player != null && _shard.Belongs(captive))
                    Void(contract, "wg-contract-reason-captive-joined");
                else if (_mobState.IsDead(captive) && job.Player == null)
                    Fail(contract, "wg-contract-reason-captive-dead");
                else if (_station.GetOwningStation(captive) is { } station && ContractorHomes().ContainsValue(station) && _mobState.IsAlive(captive) && Attended(contract, captive, WithThem))
                    Complete(contract);
                break;
            case WGContractLikeness likeness:
                foreach (var photo in HandedIn<WGChapelLikenessComponent>(contract))
                {
                    if (photo.Comp.Chapel != job.Chapel || photo.Comp.Rising != job.Rising || likeness.Both && (photo.Comp.Sung ? job.Sung : job.Plain))
                        continue;

                    (job.Plain, job.Sung) = (job.Plain || !photo.Comp.Sung, job.Sung || photo.Comp.Sung);
                    contract.Delivered++;
                    _dirty = true;
                    QueueDel(photo);
                    if (contract.Delivered >= contract.Count)
                        break;
                }

                if (contract.Delivered >= contract.Count)
                    Complete(contract);
                break;
            case WGContractRelic:
                foreach (var relic in HandedIn<WGRelicComponent>(contract))
                {
                    if (MetaData(relic).EntityPrototype?.ID != job.Relic?.Id)
                        continue;

                    QueueDel(relic);
                    Complete(contract);
                    break;
                }

                break;
            case WGContractRecorder:
                foreach (var box in HandedIn<WGRecorderComponent>(contract))
                {
                    if (box.Comp.Kind != WGRecorderKind.Ship || box.Comp.Whose != job.Ship)
                        continue;

                    QueueDel(box);
                    Complete(contract);
                    break;
                }

                break;
            case WGContractProcession:
                if (contract.Delivered >= contract.Count)
                    Complete(contract);
                break;
        }

        if (contract.Status == WGContractStatus.Active && _timing.CurTime >= contract.Deadline)
            Void(contract, "wg-contract-reason-shard-gone");
    }

    /// <summary>Whether a relic is still anywhere, be it on a ship or a station in stasis.</summary>
    private bool IsAbout(EntProtoId? relic)
    {
        var relics = AllEntityQuery<WGRelicComponent, MetaDataComponent>();
        while (relics.MoveNext(out _, out _, out var meta))
        {
            if (meta.EntityPrototype?.ID == relic?.Id)
                return true;
        }

        return false;
    }

    /// <summary>Whether one of the crew is near something.</summary>
    private bool Attended(WGContract contract, EntityUid uid, float range)
    {
        var at = _transform.GetMapCoordinates(uid);
        return CrewBodies(contract).Any(body => body != uid && Near(body, at, range));
    }

    /// <summary>What the crew has with them of one sort at the contractor's station.</summary>
    private List<Entity<T>> HandedIn<T>(WGContract contract) where T : IComponent
    {
        var handed = new List<Entity<T>>();
        if (!CrewBodies(contract).Any(body => OnStation(body, contract.Destination)))
            return handed;

        var query = EntityQueryEnumerator<T>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid) && OnStation(uid, contract.Destination) && Attended(contract, uid, HandsIn))
                handed.Add((uid, comp));
        }

        return handed;
    }

    /// <summary>A chapel is broken or turned. Those who were asked to and are there have done it, and nobody else can any more.</summary>
    private void OnShardChapel(ref WGCathedralChapelEvent args)
    {
        if (args.Part != null || args.Chapel.State is not (WGChapelState.Broken or WGChapelState.Turned))
            return;

        var at = _transform.ToMapCoordinates(args.Chapel.Centre);
        foreach (var contract in _contracts.Values.ToList())
        {
            if (Objective(contract) is not WGContractSilence || contract.Shard?.Chapel != args.Chapel.Kind)
                continue;

            if (contract.Status == WGContractStatus.Offered)
                Withdraw(contract.Id);
            else if (contract.Status != WGContractStatus.Active)
                continue;
            else if (CrewBodies(contract).Select(_shard.Outside).Any(one => (_transform.GetWorldPosition(one) - at.Position).Length() <= AtChapel && _shard.OnWorld(Transform(one).MapUid)))
                Complete(contract);
            else
                Void(contract, "wg-contract-reason-chapel-done");
        }
    }

    private void OnShardProcession(ref WGProcessionBroughtEvent args)
    {
        var led = args.By;
        foreach (var contract in _contracts.Values)
        {
            if (contract.Status != WGContractStatus.Active || Objective(contract) is not WGContractProcession || !CrewBodies(contract).Contains(led))
                continue;

            contract.Delivered = Math.Min(contract.Count, contract.Delivered + args.Count);
            _dirty = true;
            return;
        }
    }

    /// <summary>Marks a photograph that has a chapel's altar in it, going by what was in front of the camera.</summary>
    private void OnShardPhoto(ref WGPhotoTakenEvent args)
    {
        if (!_chapels.TryGet(out var ground, out _) || !_map.TryGetMap(args.At.MapId, out var map) || !_shard.OnWorld(map))
            return;

        var altars = EntityQueryEnumerator<WGChapelAltarComponent, TransformComponent>();
        while (altars.MoveNext(out _, out var altar, out var xform))
        {
            var off = _transform.GetWorldPosition(xform) - args.At.Position;
            if (xform.MapUid != map || Math.Max(Math.Abs(off.X), Math.Abs(off.Y)) > args.Tiles / 2f)
                continue;

            var likeness = EnsureComp<WGChapelLikenessComponent>(args.Photo);
            likeness.Chapel = altar.Kind;
            likeness.Rising = ShardRising();
            likeness.Sung = _shardSight.Of(args.User) > 0.5f;
            return;
        }
    }

    private void OnLikenessExamined(Entity<WGChapelLikenessComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-contract-likeness", ("chapel", ChapelName(ent.Comp.Chapel)), ("sung", ent.Comp.Sung)));
    }

    /// <summary>Whoever is to be brought home does as the crew that came for them says, and nobody else.</summary>
    private void OnCaptiveAsked(ref MobOrderAuthorityEvent args)
    {
        if (!TryComp<WGContractCaptiveComponent>(args.Mob, out var captive) || HolderOf(args.Commander) is not { } holder)
            return;

        if (ActiveForCrew(holder.User).Any(contract => contract.Id == captive.Contract))
            args.Allowed = true;
    }

    /// <summary>Lets whoever a job was about go once it is over.</summary>
    private void ReleaseShard(WGContract contract)
    {
        if (contract.Shard?.Captive is not { } captive)
            return;

        contract.Shard.Captive = null;
        // A player goes where they like.
        if (contract.Shard.Player != null || TerminatingOrDeleted(captive))
            return;

        RemComp<WGContractCaptiveComponent>(captive);
        _commands.Clear(captive, MobOrdersSystem.OrderIssuer);
        _home[captive] = _timing.CurTime + StaysAbout;
    }

    /// <summary>Has those who were brought home go about their business once nobody sees it.</summary>
    private void UpdateShard(TimeSpan now)
    {
        PostShardWork(now);
        // Nobody is sent for a player who has got out by themselves, or for a body that is there no more.
        foreach (var offer in _contracts.Values.Where(c => c is { Status: WGContractStatus.Offered, Shard.Player: not null } && !StillThere(c)).ToList())
        {
            Withdraw(offer.Id);
        }

        foreach (var (uid, until) in _home.ToList())
        {
            if (TerminatingOrDeleted(uid))
            {
                _home.Remove(uid);
                continue;
            }

            if (now < until || PlayerNear(uid, SeenToGo))
                continue;

            _home.Remove(uid);
            QueueDel(uid);
        }
    }

    /// <summary>Whether the player somebody is to be sent for is still in the Cells, or still dead on the Shard.</summary>
    private bool StillThere(WGContract contract)
    {
        if (contract.Shard?.Captive is not { } captive || TerminatingOrDeleted(captive))
            return false;

        return Objective(contract) is WGContractBringHome { Kind: WGContractCaptiveKind.Dead }
            ? _mobState.IsDead(captive) && _shard.OnWorld(Transform(captive).MapUid)
            : HasComp<WGCathedralPrisonerComponent>(captive);
    }

    /// <summary>Whether somebody has ever been hunted on the Shard, on this visit or one before.</summary>
    private bool Hunted(EntityUid mob)
    {
        return TryComp<WGCathedralVisitorComponent>(_shard.Outside(mob), out var visitor) && visitor.Worst >= WGSuspicion.Hunted;
    }

    private string ChapelName(WGCathedralChapelKind kind) => Loc.GetString($"wg-cathedral-place-{kind.ToString().ToLowerInvariant()}");

    /// <summary>What a job names: somebody, a chapel or a relic.</summary>
    private string ShardTarget(WGShardJob job)
    {
        if (job.Player is { } player)
            return player;

        if (job.Ship is { } ship)
            return ship;

        if (job.Look is { } look)
            return look.Name;

        if (job.Relic is { } relic)
            return _proto.Index(relic).Name;

        return job.Chapel is { } chapel ? ChapelName(chapel) : string.Empty;
    }

    /// <summary>How the board and app show a job on the Shard; false if the objective is none of these.</summary>
    private bool ViewShard(WGContract contract, WGContractObjective objective, WGContractView view, bool active)
    {
        if (objective is not WGContractShard || contract.Shard is not { } job)
            return false;

        var target = ShardTarget(job);
        var there = _shard.TryGetWorld(out var world) && world.Value.Comp.Phase is WGCathedralPhase.Up or WGCathedralPhase.Sinking;
        view.Site = WGContractSite.Planet;
        view.Location = Loc.GetString("wg-contract-location-shard", ("up", there), ("home", StationName(contract.Home)));
        if (there && world!.Value.Comp.Spot is { } spot)
            view.Coordinates = spot;

        switch (objective)
        {
            case WGContractBringHome bring:
                Add(bring.Kind switch
                {
                    WGContractCaptiveKind.Dissenter => "wg-contract-objective-dissenter",
                    WGContractCaptiveKind.Dead => "wg-contract-objective-dead",
                    _ => "wg-contract-objective-prisoner",
                }, false);
                break;
            case WGContractLikeness { Both: true }:
                Add("wg-contract-objective-likeness-plain", job.Plain);
                Add("wg-contract-objective-likeness-sung", job.Sung);
                break;
            case WGContractLikeness:
                Add("wg-contract-objective-likeness", contract.Delivered > 0);
                break;
            case WGContractSilence:
                Add("wg-contract-objective-silence", false);
                break;
            case WGContractRelic:
                Add("wg-contract-objective-relic", false);
                break;
            case WGContractRecorder:
                Add("wg-contract-objective-recorder", false);
                break;
            case WGContractProcession:
                Add("wg-contract-objective-procession", contract.Delivered >= contract.Count);
                break;
        }

        return true;

        void Add(string line, bool done)
        {
            view.Objectives.Add(new WGContractObjectiveView(Loc.GetString(line, ("target", target), ("home", StationName(contract.Home)),
                ("done", contract.Delivered), ("count", contract.Count)), active && done));
        }
    }
}
