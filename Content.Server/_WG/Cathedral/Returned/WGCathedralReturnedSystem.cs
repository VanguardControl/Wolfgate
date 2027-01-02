using System.Linq;
using System.Numerics;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.JoinQueue;
using Content.Server._WG.Lattice;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Actions;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.EUI;
using Content.Server.Mind;
using Content.Server.Station.Systems;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Returned;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared.Buckle;
using Content.Shared.Chat;
using Content.Shared.Chat.TypingIndicator;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Returned;

/// <summary>On a body somebody came back in: who, and what they left behind.</summary>
[RegisterComponent, Access(typeof(WGCathedralReturnedSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralReturnedComponent : Component
{
    [ViewVariables]
    public NetUserId User;

    [ViewVariables]
    public WGReturnAs As;

    /// <summary>What they were called while they lived.</summary>
    [ViewVariables]
    public string Was = string.Empty;

    /// <summary>Since when nobody has been in it.</summary>
    [ViewVariables]
    public TimeSpan? Left;

    /// <summary>What they can do here that nobody else can.</summary>
    [ViewVariables]
    public EntityUid? FallIn, TakePost;
}

/// <summary>Lets ghosts come back as a pilgrim or one of the Choir, with a new body and name and no sign that a player is in it.</summary>
public sealed partial class WGCathedralReturnedSystem : EntitySystem
{
    /// <summary>One place as a pilgrim for so many players with a body, and the fewest and the most there are.</summary>
    private const int PlayersPerPlace = 10, FewestPlaces = 3, MostPlaces = 16;

    private static readonly EntProtoId Body = "WGMobReturned", KeepTime = "WGActionKeepTime";

    /// <summary>What one of the Choir has under the robe.</summary>
    private static readonly ProtoId<StartingGearPrototype> ChoirKit = "WGReturnedGearChoir";
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(2);

    /// <summary>How long one of the Choir is left to the song. Something may be keeping them down for good.</summary>
    private static readonly TimeSpan SongHas = TimeSpan.FromMinutes(5);

    /// <summary>How long an empty body waits for whoever was in it.</summary>
    private static readonly TimeSpan Waits = TimeSpan.FromMinutes(10);

    /// <summary>How long somebody has to have been dead.</summary>
    [ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan After = TimeSpan.FromMinutes(10);

    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private EuiManager _euis = default!;
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MindSystem _minds = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private StationSpawningSystem _gear = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralEyesSystem _eyes = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGChoirSystem _choir = default!;
    [Dependency] private WGKeepsTimeSystem _time = default!;
    [Dependency] private WGSeatSystem _seats = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    /// <summary>When each player last died this round, and what they were told of it.</summary>
    private readonly Dictionary<NetUserId, (TimeSpan At, bool Told)> _died = new();

    /// <summary>The body each of the Choir last died in. The song may still get them up in it.</summary>
    private readonly Dictionary<NetUserId, EntityUid> _fallen = new();

    /// <summary>What each of them has been told. By session: whoever comes back online has to be told again.</summary>
    private readonly Dictionary<ICommonSession, (TimeSpan?, int, int)> _sent = new();

    /// <summary>The body each of them lived in, however often they have come back since.</summary>
    private readonly Dictionary<NetUserId, Life> _lives = new();
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<CryosleepEnterEvent>(OnCryosleep);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnAttached);
        SubscribeLocalEvent<WGKeepsTimeComponent, WGKeepTimeActionEvent>(OnKeepTime);
        SubscribeNetworkEvent<WGCathedralReturnRequestEvent>(OnRequest);
        InitializeWork();
    }

    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        _died.Clear();
        _fallen.Clear();
        _sent.Clear();
        _lives.Clear();
    }

    /// <summary>Their side forgets it as they get a body, their own or another. Whoever lives again has died no longer.</summary>
    private void OnAttached(PlayerAttachedEvent args)
    {
        _sent.Remove(args.Player);
        if (HasComp<GhostComponent>(args.Entity) || !_mobs.IsAlive(args.Entity))
            return;

        _died.Remove(args.Player.UserId);
        if (!HasComp<WGCathedralReturnedComponent>(args.Entity))
            _lives.Remove(args.Player.UserId);
    }

    private void OnMobState(MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
        {
            if (!TryComp<ActorComponent>(args.Target, out var actor))
                return;

            var user = actor.PlayerSession.UserId;
            _died[user] = (_timing.CurTime, false);
            if (HasComp<WGChoirMemberComponent>(args.Target))
                _fallen[user] = args.Target;
            else
                _fallen.Remove(user);
            return;
        }

        if (args.OldMobState != MobState.Dead)
            return;

        if (TryComp<ActorComponent>(args.Target, out var back))
            _died.Remove(back.PlayerSession.UserId);
        else
            AskBack(args.Target);
    }

    /// <summary>When a player died, if they have to look for another body. The song gets its own up again, as long as it can.</summary>
    private bool TryGetDeath(NetUserId user, out (TimeSpan At, bool Told) died)
    {
        return _died.TryGetValue(user, out died)
               && !(_timing.CurTime - died.At < SongHas && _fallen.TryGetValue(user, out var body) && _choir.MayRise(body));
    }

    /// <summary>Somebody who left for good left for good.</summary>
    private void OnCryosleep(CryosleepEnterEvent args)
    {
        if (args.User is { } user)
            _died.Remove(user);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var held = EntityQueryEnumerator<WGKeepsTimeComponent>();
        while (held.MoveNext(out var uid, out var keeps))
        {
            _time.Hold((uid, keeps), keeps.On && _mobs.IsAlive(uid) && HasComp<WGCathedralLayerComponent>(Transform(uid).MapUid) && _stroke.HeldAt(uid));
        }

        var now = _timing.CurTime;
        WalkBehind(now);
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, LookEvery);
        Tell(now);
        Empty(now);
        Offers();
    }

    /// <summary>Lets every ghost know whether there is room for them.</summary>
    private void Tell(TimeSpan now)
    {
        if (_died.Count == 0 && _sent.Count == 0)
            return;

        var open = _world.TryGetGround(out var ground) && ground.Value.Comp.Built;
        var (pilgrims, choir) = open ? Places() : (0, 0);
        foreach (var session in _players.Sessions)
        {
            if (!HasComp<GhostComponent>(session.AttachedEntity))
            {
                _sent.Remove(session);
                continue;
            }

            var died = TryGetDeath(session.UserId, out var when);
            (TimeSpan? From, int, int) state = open && died ? (when.At + After, pilgrims, choir) : (null, 0, 0);
            if (_sent.TryGetValue(session, out var last) ? last != state : state.From != null)
            {
                _sent[session] = state;
                RaiseNetworkEvent(new WGCathedralReturnStateEvent(state.From, pilgrims, choir), session);
            }

            if (state.From is not { } from || now < from || when.Told)
                continue;

            _died[session.UserId] = (when.At, true);
            Say(session, Loc.GetString("wg-cathedral-return-may"));
        }
    }

    private void Say(ICommonSession session, string message)
    {
        _chat.ChatMessageToOne(ChatChannel.Server, message, Loc.GetString("wg-cathedral-return-wrap", ("message", message)), EntityUid.Invalid, false, session.Channel);
    }

    /// <summary>Places that are left as a pilgrim, and with the Choir.</summary>
    public (int Pilgrims, int Choir) Places()
    {
        var taken = 0;
        var all = EntityQueryEnumerator<WGCathedralReturnedComponent>();
        while (all.MoveNext(out var uid, out var returned))
        {
            if (returned is { As: WGReturnAs.Pilgrim, Left: null } && _mobs.IsAlive(uid))
                taken++;
        }

        return (Math.Max(0, Math.Clamp(_seats.InPlay / PlayersPerPlace, FewestPlaces, MostPlaces) - taken), _choir.Open ? _choir.Room() : 0);
    }

    private void OnRequest(WGCathedralReturnRequestEvent msg, EntitySessionEventArgs args)
    {
        TryReturn(args.SenderSession, msg.As);
    }

    /// <summary>Brings a dead player back, if they may and there is room.</summary>
    public EntityUid? TryReturn(ICommonSession session, WGReturnAs returnAs)
    {
        if (!HasComp<GhostComponent>(session.AttachedEntity) || !TryGetDeath(session.UserId, out var died) || _timing.CurTime < died.At + After
            || !_world.TryGetGround(out var ground) || !ground.Value.Comp.Built || !TryComp<WGTimetableComponent>(ground, out var table))
            return null;

        var (pilgrims, choir) = Places();
        if ((returnAs == WGReturnAs.Choir ? choir : pilgrims) <= 0)
        {
            Say(session, Loc.GetString("wg-cathedral-return-full"));
            return null;
        }

        _minds.TryGetMind(session, out var oldMind, out var old);
        var was = old?.CharacterName ?? session.Name;
        if (old?.OwnedEntity is { } owned && !HasComp<GhostComponent>(owned))
        {
            // Dying as a pilgrim is no second life to go back to.
            if (TryComp<WGCathedralReturnedComponent>(owned, out var before))
                was = before.Was;
            else
                _lives[session.UserId] = new Life { Body = owned, Mind = oldMind, Name = was };
        }

        var (at, seat) = Wakes(ground.Value);
        var body = _table.MakePilgrim((ground.Value, table), _random.Next(), at, Body);
        // Whoever looks at them, or at any of the others, finds nothing out.
        RemComp<TypingIndicatorComponent>(body);
        var returned = AddComp<WGCathedralReturnedComponent>(body);
        returned.User = session.UserId;
        returned.As = returnAs;
        returned.Was = was;

        var mind = _minds.CreateMind(session.UserId, Name(body));
        _minds.SetUserId(mind, session.UserId);
        _minds.TransferTo(mind, body);
        if (seat != null)
            _buckle.TryBuckle(body, null, seat.Value, popup: false);

        var keeps = EnsureComp<WGKeepsTimeComponent>(body);
        _actions.AddAction(body, ref keeps.Action, KeepTime);
        _actions.SetToggled(keeps.Action, true);
        Dirty(body, keeps);
        _actions.AddAction(body, ref returned.FallIn, FallIn);
        _died.Remove(session.UserId);
        _sent.Remove(session);
        _log.Add(LogType.Mind, LogImpact.High, $"{session:player}, who was {was}, came back on the Shard as {returnAs}: {ToPrettyString(body)}");
        Say(session, Loc.GetString("wg-cathedral-return-briefing"));
        if (returnAs == WGReturnAs.Choir)
        {
            _choir.Join(body);
            _gear.EquipStartingGear(body, _proto.Index(ChoirKit));
        }

        return body;
    }

    /// <summary>Where they wake: on a seat in the church, or in a village if there is somebody in the church.</summary>
    private (EntityCoordinates At, EntityUid? Seat) Wakes(Entity<WGCathedralLandComponent> ground)
    {
        var centre = Comp<WGCathedralLayerComponent>(ground).Centre;
        var visitors = _world.Present().Where(visitor => Transform(visitor.Outside).MapUid == ground.Owner && !HasComp<GhostComponent>(visitor.Mob)
            && !_world.Belongs(visitor.Mob)).Select(visitor => (visitor.Outside, At: _transform.GetWorldPosition(visitor.Outside))).ToList();
        float Clear(Vector2 at) => visitors.Count == 0 ? float.MaxValue : visitors.Min(one => (one.At - at).Length());
        bool Unseen(Vector2 at) => visitors.All(one => _eyes.IsUnseen(one.Outside, at - one.At));

        var seats = CompOrNull<WGCathedralNaveComponent>(ground)?.Kept.Where(uid => CompOrNull<WGKeptSeatComponent>(uid) is { For: null, Sits: null }
            && Unseen(_transform.GetWorldPosition(uid))).ToList();
        if (seats is { Count: > 0 })
        {
            var seat = _random.Pick(seats);
            return (Transform(seat).Coordinates, seat);
        }

        var villages = ground.Comp.Plan!.Sites.Where(site => site.Kind == WGCathedralSiteKind.Village).Select(site => centre + site.Heart).ToList();
        if (villages.Count == 0)
            villages.Add(centre);

        return (new EntityCoordinates(ground, villages.MaxBy(Clear) + new Vector2(0.5f, 0.5f)), null);
    }

    private void OnKeepTime(Entity<WGKeepsTimeComponent> ent, ref WGKeepTimeActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        ent.Comp.On = !ent.Comp.On;
        _actions.SetToggled(ent.Comp.Action, ent.Comp.On);
        Dirty(ent);
    }

    /// <summary>A body nobody has been in for a while goes, once there is no one to see it.</summary>
    private void Empty(TimeSpan now)
    {
        var all = EntityQueryEnumerator<WGCathedralReturnedComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var returned, out var xform))
        {
            if (_minds.TryGetMind(uid, out _, out var mind) && mind.UserId is { } user && _players.TryGetSessionById(user, out _))
            {
                returned.Left = null;
                continue;
            }

            returned.Left ??= now;
            if (now - returned.Left < Waits || _mobs.IsDead(uid) || HasComp<WGChoirMemberComponent>(uid)
                || !HasComp<WGCathedralLayerComponent>(xform.MapUid) || _table.Nearest(_transform.GetWorldPosition(xform)
                    - Comp<WGCathedralLayerComponent>(xform.MapUid!.Value).Centre) < WGTimetableSystem.Far)
                continue;

            QueueDel(uid);
        }
    }

    /// <summary>The body somebody died in lives again: they are asked whether they want it back.</summary>
    private void AskBack(EntityUid body)
    {
        foreach (var (user, life) in _lives)
        {
            if (life.Body != body || life.Asked || !_players.TryGetSessionById(user, out var session) || !IsElsewhere(session))
                continue;

            life.Asked = true;
            var state = new WolfmedChoiceEuiState(Loc.GetString("wg-cathedral-return-revived-title"), Loc.GetString("wg-cathedral-return-revived", ("name", life.Name)),
                Loc.GetString("wg-cathedral-return-revived-yes"), Loc.GetString("wg-cathedral-return-revived-no"));
            _euis.OpenEui(new WolfmedChoiceEui(state, yes => GoBack(yes, user, life)), session);
            return;
        }
    }

    /// <summary>Whether somebody is one of the returned, or was and has died of it.</summary>
    private bool IsElsewhere(ICommonSession session)
    {
        return HasComp<WGCathedralReturnedComponent>(session.AttachedEntity) || HasComp<GhostComponent>(session.AttachedEntity);
    }

    private void GoBack(bool yes, NetUserId user, Life life)
    {
        life.Asked = false;
        if (!yes || !_lives.TryGetValue(user, out var still) || still != life || TerminatingOrDeleted(life.Mind) || TerminatingOrDeleted(life.Body)
            || _mobs.IsDead(life.Body) || !_players.TryGetSessionById(user, out var session) || !IsElsewhere(session))
            return;

        _minds.SetUserId(life.Mind, user);
        _minds.TransferTo(life.Mind, life.Body);
    }

    /// <summary>What somebody left behind when they first came back.</summary>
    private sealed class Life
    {
        public required EntityUid Body, Mind;
        public required string Name;

        /// <summary>They are being asked whether they want it back.</summary>
        public bool Asked;
    }
}
