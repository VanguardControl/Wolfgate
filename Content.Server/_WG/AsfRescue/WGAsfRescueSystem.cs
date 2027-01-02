using System.Linq;
using System.Numerics;
using Content.Server._WG.Contracts;
using Content.Server._WG.Encounters;
using Content.Server._WG.RoundSetup;
using Content.Server._WG.ShipPa;
using Content.Server._WG.Shuttles.Systems;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Stack;
using Content.Server.Station.Systems;
using Content.Shared._Mono.Company;
using Content.Shared._WG.AsfRescue;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.ShipPa;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stacks;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.AsfRescue;

/// <summary>
/// Follows every distress call and pays ASF members, in reward grants and standing, for bringing the people who were
/// aboard home and for putting a stranded ship right on the spot. The grants wait at the Watch desk.
/// </summary>
public sealed partial class WGAsfRescueSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ShipPaSystem _pa = default!;
    [Dependency] private ShipStatusSystem _status = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private StationSystem _stations = default!;
    [Dependency] private WGContractSystem _contracts = default!;
    [Dependency] private WGRoundSetupSystem _crews = default!;

    /// <summary>Grants for each person brought home alive.</summary>
    public const int PersonGrants = 15;
    /// <summary>Grants for each body brought home.</summary>
    public const int BodyGrants = 5;
    /// <summary>Grants for a ship put right where it lay.</summary>
    public const int ShipGrants = 30;
    /// <summary>The most one ship's calls pay in a round.</summary>
    public const int CallGrants = 60;
    /// <summary>Standing with the Lantern Post for each person or ship.</summary>
    public const int Standing = 100;

    /// <summary>A call from closer to a main station than this pays nothing: help is a walk away.</summary>
    public const float AwayRange = 500f;
    /// <summary>How near a rescuer has to stand to the person they brought in.</summary>
    public const float EscortRange = 6f;
    /// <summary>How near its hull a helper counts as alongside a ship.</summary>
    public const float AlongsideRange = 15f;

    /// <summary>How long a ship must stay in order before the help counts.</summary>
    public static readonly TimeSpan Steady = TimeSpan.FromSeconds(20);
    /// <summary>How long after a helper left the ship, or a survivor arrived, the two still count as together.</summary>
    public static readonly TimeSpan Together = TimeSpan.FromSeconds(60);
    /// <summary>How long after a call ended its people can still be brought home.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);
    private static readonly ProtoId<StackPrototype> Grant = "WGAsfRewardGrant";
    private const string Contractor = "WGContractorAsfResearch";
    private const string Company = "WGAsf";

    private readonly Dictionary<EntityUid, Call> _calls = new();
    /// <summary>Grants waiting at the desk, by the mind that earned them.</summary>
    private readonly Dictionary<EntityUid, int> _owed = new();
    private readonly Dictionary<NetEntity, string> _answers = new();
    private readonly HashSet<NetUserId> _broughtHome = new();
    private readonly HashSet<NetUserId> _helped = new();
    private TimeSpan _next;

    /// <summary>A ship's distress call and what came of it. A second call from the same ship goes on with the first.</summary>
    private sealed class Call
    {
        public string Name = "";
        public TimeSpan Since;
        /// <summary>When the call was cancelled or lapsed; null while it stands.</summary>
        public TimeSpan? Ended;
        /// <summary>Whether the ship was ever out of a main station's reach while it called.</summary>
        public bool Away;
        /// <summary>Everything that was wrong at any time during the call.</summary>
        public WGShipTrouble Seen;
        /// <summary>What is wrong now.</summary>
        public WGShipTrouble Now;
        /// <summary>What there is still to put right.</summary>
        public WGShipTrouble ToFix;
        public TimeSpan? SteadySince;
        public int Paid;
        public readonly Dictionary<EntityUid, Person> People = new();
        /// <summary>ASF members seen at the ship, and when last.</summary>
        public readonly Dictionary<EntityUid, TimeSpan> Helpers = new();
    }

    /// <summary>Somebody who was aboard when the call went out.</summary>
    private sealed class Person
    {
        public NetUserId User;
        public string Name = "";
        public bool Hurt;
        public bool Recovered;
        public TimeSpan? Arrived;
        public bool Done;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShipDistressChangedEvent>(OnDistress);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Clear());
    }

    private void Clear()
    {
        _calls.Clear();
        _owed.Clear();
        _answers.Clear();
        _broughtHome.Clear();
        _helped.Clear();
        _next = TimeSpan.Zero;
    }

    private void OnDistress(ref ShipDistressChangedEvent args)
    {
        if (!args.Active)
        {
            _answers.Remove(GetNetEntity(args.Ship));
            if (_calls.TryGetValue(args.Ship, out var ended))
                ended.Ended ??= _timing.CurTime;
            return;
        }

        if (!_calls.TryGetValue(args.Ship, out var call))
            _calls[args.Ship] = call = new Call();
        call.Name = _pa.GetShipName(args.Ship);
        call.Since = _timing.CurTime;
        call.Ended = null;
        Muster(args.Ship, call);
        Read(args.Ship, call);
    }

    /// <summary>Notes every player's character aboard. Those an earlier call noted keep their place.</summary>
    private void Muster(EntityUid ship, Call call)
    {
        var mobs = EntityQueryEnumerator<MindContainerComponent, MobStateComponent, TransformComponent>();
        while (mobs.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (xform.GridUid != ship || call.People.ContainsKey(uid)
                || !_minds.TryGetMind(uid, out _, out var mind) || mind.UserId is not { } user)
                continue;

            call.People[uid] = new Person { User = user, Name = Name(uid) };
        }
    }

    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        if (_calls.Count == 0)
            return;

        var now = _timing.CurTime;
        HashSet<EntityUid>? homes = null;
        foreach (var (ship, call) in _calls.ToArray())
        {
            if (TerminatingOrDeleted(ship))
                call.Ended ??= now;
            else
            {
                Read(ship, call);
                CheckShip(ship, call, now);
            }

            homes ??= Homes();
            CheckPeople(call, homes, now);
            if (call.Ended is { } ended && now - ended > Grace)
                _calls.Remove(ship);
        }
    }

    /// <summary>The stations people can be brought home to: those with contractors, such as Lantern Post and Central.</summary>
    private HashSet<EntityUid> Homes() => _contracts.ContractorHomes().Values.ToHashSet();

    /// <summary>Pays for a ship that is in order again while an ASF member is, or just was, aboard or alongside.</summary>
    private void CheckShip(EntityUid ship, Call call, TimeSpan now)
    {
        foreach (var helper in MembersNear(ship))
            call.Helpers[helper] = now;

        if (call.ToFix == WGShipTrouble.None)
            return;

        if ((call.Now & WGShipTrouble.Fixable) != 0)
        {
            call.SteadySince = null;
            return;
        }

        call.SteadySince ??= now;
        if (now - call.SteadySince < Steady)
            return;

        var fixedNow = call.ToFix;
        call.ToFix = WGShipTrouble.None;
        call.SteadySince = null;

        // Somebody who died of it wasn't helped.
        if (fixedNow == WGShipTrouble.Injured && !call.People.Values.Any(p => p.Recovered))
            return;

        var helpers = call.Helpers.Where(h => now - h.Value <= Together).Select(h => h.Key)
            .Where(h => Eligible(h, call)).ToList();
        var saved = call.People.Where(p => !IsMember(p.Key) && !_helped.Contains(p.Value.User)
            && helpers.Any(h => !SameCrew(h, p.Value.User))).Select(p => p.Value.User).ToList();
        if (!call.Away || helpers.Count == 0 || saved.Count == 0)
            return;

        _helped.UnionWith(saved);
        Pay(call, helpers, ShipGrants, Loc.GetString("wg-asf-rescue-ship", ("ship", call.Name)));
    }

    /// <summary>Pays for everybody of a call who has reached a main station with an ASF member beside them.</summary>
    private void CheckPeople(Call call, HashSet<EntityUid> homes, TimeSpan now)
    {
        foreach (var (body, person) in call.People)
        {
            if (person.Done)
                continue;
            if (TerminatingOrDeleted(body))
            {
                person.Done = true;
                continue;
            }

            if (_stations.GetOwningStation(body) is not { } station || !homes.Contains(station))
            {
                person.Arrived = null;
                continue;
            }

            person.Arrived ??= now;
            var helpers = MembersIn(body, EscortRange).Where(h => Eligible(h, call) && !SameCrew(h, person.User)).ToList();
            if (helpers.Count == 0)
            {
                // Walking past somebody from the ASF an hour later is no rescue.
                person.Done = now - person.Arrived > Together;
                continue;
            }

            person.Done = true;
            if (!call.Away || call.Seen == WGShipTrouble.None || IsMember(body) || !_broughtHome.Add(person.User))
                continue;

            var dead = _mobs.IsDead(body);
            Pay(call, helpers, dead ? BodyGrants : PersonGrants,
                Loc.GetString(dead ? "wg-asf-rescue-body" : "wg-asf-rescue-person", ("name", person.Name)));
        }
    }

    /// <summary>Splits a reward between the helpers and the ASF members of their crews, up to what is left of the call's pay.</summary>
    private void Pay(Call call, List<EntityUid> helpers, int grants, string what)
    {
        grants = Math.Min(grants, CallGrants - call.Paid);
        if (grants <= 0)
            return;

        call.Paid += grants;
        var minds = new Dictionary<EntityUid, (EntityUid Body, NetUserId User)>();
        void Add(EntityUid body)
        {
            if (_minds.TryGetMind(body, out var mind, out var comp) && comp.UserId is { } user)
                minds[mind] = (body, user);
        }

        foreach (var helper in helpers)
        {
            Add(helper);
            if (UserOf(helper) is not { } user)
                continue;
            foreach (var (_, mate) in _crews.CrewCharacters(user))
            {
                if (IsMember(mate) && !_mobs.IsDead(mate) && !call.People.ContainsKey(mate))
                    Add(mate);
            }
        }

        var left = grants;
        var share = grants / Math.Max(1, minds.Count);
        var extra = grants - share * minds.Count;
        foreach (var (mind, (body, user)) in minds)
        {
            var part = Math.Min(left, share + (extra-- > 0 ? 1 : 0));
            left -= part;
            _owed[mind] = _owed.GetValueOrDefault(mind) + part;
            _contracts.GrantStanding(body, Contractor, Standing, what);
            if (_players.TryGetSessionById(user, out var session))
                _chat.DispatchServerMessage(session, Loc.GetString("wg-asf-rescue-paid", ("what", what), ("grants", part)));
        }

        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{minds.Count} ASF members earned {grants} reward grants for the distress call of {call.Name}: {what}");
    }

    /// <summary>Reward grants waiting at the desk for the character in this body.</summary>
    public int Owed(EntityUid body) =>
        _minds.TryGetMind(body, out var mind, out _) ? _owed.GetValueOrDefault(mind) : 0;

    /// <summary>Hands over the grants that wait for the character in this body.</summary>
    public int Collect(EntityUid body)
    {
        if (!_minds.TryGetMind(body, out var mind, out _) || !_owed.Remove(mind, out var grants) || grants <= 0)
            return 0;

        var stack = _stacks.Spawn(grants, Grant, Transform(body).Coordinates);
        _hands.PickupOrDrop(body, stack);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(body)} collected {grants} reward grants for rescues");
        return grants;
    }

    /// <summary>Writes down which ship answers a call; an empty name takes it back. False if no such call stands.</summary>
    public bool Answer(NetEntity ship, string by, EntityUid officer)
    {
        if (Calls(officer).All(call => call.Ship != ship))
            return false;

        if (by == "")
            _answers.Remove(ship);
        else
            _answers[ship] = by;
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(officer)} noted \"{by}\" as answering the distress call of {ToPrettyString(GetEntity(ship))}");
        return true;
    }

    /// <summary>Every distress call that stands, players' first and then by age. Distances are from the desk.</summary>
    public List<WGDistressCall> Calls(EntityUid desk)
    {
        var from = _transform.GetMapCoordinates(desk);
        var markers = new List<WGEncounterMarker>();
        var ev = new WGEncounterCollectMarkersEvent(markers);
        RaiseLocalEvent(ref ev);

        var list = new List<WGDistressCall>();
        foreach (var marker in markers)
        {
            if (marker.Category != WGEncounterCategory.Distress || !TryGetEntity(marker.Grid, out var grid))
                continue;

            var known = CompOrNull<ShipAlertComponent>(grid)?.Distress == true ? _calls.GetValueOrDefault(grid.Value) : null;
            list.Add(new WGDistressCall
            {
                Ship = marker.Grid,
                Name = marker.Ship,
                Position = Vector2.Round(marker.Position / 100f) * 100f,
                Distance = marker.Map == from.MapId
                    ? MathF.Round((marker.Position - from.Position).Length() / 100f) / 10f
                    : null,
                Since = known?.Since,
                Trouble = known?.Now ?? WGShipTrouble.None,
                Answering = _answers.GetValueOrDefault(marker.Grid, ""),
                Automated = known == null,
            });
        }

        return list.OrderBy(c => c.Automated).ThenBy(c => c.Since).ThenBy(c => c.Name).ToList();
    }

    /// <summary>Whether somebody is a living ASF member who came to help: not one of those who called.</summary>
    private bool Eligible(EntityUid body, Call call) =>
        !TerminatingOrDeleted(body) && !call.People.ContainsKey(body) && IsMember(body) && !_mobs.IsIncapacitated(body);

    private bool IsMember(EntityUid body) => TryComp<CompanyComponent>(body, out var company) && company.CompanyName == Company;

    private NetUserId? UserOf(EntityUid body) => _minds.TryGetMind(body, out _, out var mind) ? mind.UserId : null;

    private bool SameCrew(EntityUid helper, NetUserId other) =>
        UserOf(helper) is { } user && _crews.CrewMembers(user).Contains(other);

    /// <summary>ASF members played by somebody within some metres of an entity.</summary>
    private IEnumerable<EntityUid> MembersIn(EntityUid target, float range)
    {
        var at = Transform(target).Coordinates;
        var members = EntityQueryEnumerator<CompanyComponent, ActorComponent, TransformComponent>();
        while (members.MoveNext(out var uid, out var company, out _, out var xform))
        {
            if (uid != target && company.CompanyName == Company && _transform.InRange(xform.Coordinates, at, range))
                yield return uid;
        }
    }

    /// <summary>ASF members aboard a ship or just outside its hull.</summary>
    private IEnumerable<EntityUid> MembersNear(EntityUid ship)
    {
        if (!TryComp<MapGridComponent>(ship, out var grid))
            yield break;

        var map = Transform(ship).MapID;
        var box = _transform.GetWorldMatrix(ship).TransformBox(grid.LocalAABB).Enlarged(AlongsideRange);
        var members = EntityQueryEnumerator<CompanyComponent, ActorComponent, TransformComponent>();
        while (members.MoveNext(out var uid, out var company, out _, out var xform))
        {
            if (company.CompanyName == Company && xform.MapID == map
                && (xform.GridUid == ship || box.Contains(_transform.GetWorldPosition(xform))))
                yield return uid;
        }
    }
}
