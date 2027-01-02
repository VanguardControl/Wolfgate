using System.Linq;
using System.Numerics;
using Content.Server._WG.Lattice;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Lab;
using Content.Server._WG.Psionics.Response;
using Content.Server._WG.SideServer;
using Content.Server.Administration.Logs;
using Content.Server.EUI;
using Content.Server.GameTicking;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Response;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.ActionBlocker;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Progression;

/// <summary>
/// The shrines: adrift on the Undertow in every sector with a Lattice, where only someone looking into it finds them. Each
/// psion knows the way to the nearest. One with a trial waiting stands it there, and comes away a rank deeper. Ranks 1 and 3
/// bring the choice of a discipline, made at a shrine too.
/// </summary>
public sealed partial class WGPsionicShrineSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private RotateToFaceSystem _facing = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGLatticeSystem _lattice = default!;
    [Dependency] private WGMeditationChamberSystem _chambers = default!;
    [Dependency] private WGFieldStorySystem _stories = default!;
    [Dependency] private WGPsionicChatHooks _chat = default!;
    [Dependency] private WGPsionicIntangibleSystem _intangible = default!;
    [Dependency] private WGPsionicPracticeSystem _practice = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;
    [Dependency] private WGSideServerManager _side = default!;

    public static readonly EntProtoId RelicShrine = "WGPsionicShrineRelic";
    public static readonly EntProtoId PhantomShrine = "WGPsionicShrinePhantom";

    /// <summary>The rank from which the relic is a wider honeycomb.</summary>
    public const int WideRelicRank = 3;

    /// <summary>How much empty space a shrine wants round it.</summary>
    private const float Clearance = 96f;

    private const int PlaceAttempts = 12;
    private const float SeedInterval = 15f;
    private const float PullInterval = 4f;

    /// <summary>How near a shrine somebody with something to find there hears the water without looking, in tiles.</summary>
    private const float HearRange = 8f;

    private const float RankTellRadius = 12f;
    private const float RankTellSeconds = 1.2f;
    private const float RankLineSeconds = 5f;

    private static readonly TimeSpan HearInterval = TimeSpan.FromSeconds(45);

    private readonly HashSet<MapId> _seeded = new();
    private readonly Dictionary<EntityUid, TimeSpan> _heard = new();
    private readonly Dictionary<EntityUid, BaseEui> _open = new();
    private readonly List<MapCoordinates> _centres = new();
    private readonly List<MapCoordinates> _shrines = new();
    private List<Entity<MapGridComponent>> _grids = new();
    private float _seedTimer;
    private float _pullTimer;

    /// <summary>What a psion has to find at a shrine.</summary>
    public enum Calling : byte
    {
        Nothing,
        Trial,
        Primary,
        Secondary,
    }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGPsionicShrineComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGPsionicShrineComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
        SubscribeLocalEvent<WGPsionRemovedEvent>(OnPsionRemoved);
        SubscribeNetworkEvent<WGPsionicShrineTouchEvent>(OnTouch);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateWater(frameTime);
        UpdateShadows(frameTime);

        _seedTimer += frameTime;
        if (_seedTimer >= SeedInterval)
        {
            _seedTimer = 0f;
            SeedSectors();
        }

        _pullTimer += frameTime;
        if (_pullTimer >= PullInterval)
        {
            _pullTimer = 0f;
            UpdatePulls();
        }
    }

    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        _seeded.Clear();
        _heard.Clear();
        _open.Clear();
        _visits.Clear();
        _shadows.Clear();
    }

    private void OnPsionRemoved(ref WGPsionRemovedEvent args)
    {
        CloseOpen(args.Psion);
    }

    /// <summary>What a psion would find at a shrine now. A choice that is owed comes before the next trial.</summary>
    public Calling CallingOf(WGPsionComponent psion)
    {
        if (psion.Rank >= WGPsionicRanks.PrimaryRank && psion.Primary == null)
            return Calling.Primary;

        if (psion.Rank >= WGPsionicRanks.SecondaryRank && psion.Secondary == null)
            return Calling.Secondary;

        return psion.TrialReady && psion.Rank < WGPsionicRanks.Max ? Calling.Trial : Calling.Nothing;
    }

    #region Shrines in the world

    /// <summary>Sets shrines adrift in each sector with a Lattice, once a round.</summary>
    private void SeedSectors()
    {
        var count = _cfg.GetCVar(WGPsionicsCVars.ShrineCount);
        if (count <= 0 || _ticker.RunLevel != GameRunLevel.InRound)
            return;

        _centres.Clear();
        _lattice.GetCentres(_centres);
        foreach (var centre in _centres)
        {
            if (_seeded.Add(centre.MapId))
                Seed(centre, count);
        }
    }

    /// <summary>Sets a number of shrines adrift round a point, each clear of everything else. Returns how many found room.</summary>
    public int Seed(MapCoordinates centre, int count)
    {
        var min = Math.Max(0f, _cfg.GetCVar(WGPsionicsCVars.ShrineMinDistance));
        var max = Math.Max(min, _cfg.GetCVar(WGPsionicsCVars.ShrineMaxDistance));
        var first = _random.Next(2);
        var placed = 0;
        for (var i = 0; i < count; i++)
        {
            for (var attempt = 0; attempt < PlaceAttempts; attempt++)
            {
                var position = centre.Position + _random.NextAngle().ToVec() * _random.NextFloat(min, max);
                _grids.Clear();
                _maps.FindGridsIntersecting(centre.MapId, Box2.CenteredAround(position, new Vector2(Clearance)), ref _grids, true, false);
                if (_grids.Count != 0)
                    continue;

                // One of each first, so both kinds of trial are out there whenever there are two shrines.
                SpawnShrine(new MapCoordinates(position, centre.MapId), (first + i) % 2 == 0 ? WGPsionicTrial.Relic : WGPsionicTrial.Phantom);
                placed++;
                break;
            }
        }

        return placed;
    }

    /// <summary>Sets one shrine afloat, with nothing under it that anyone else could find.</summary>
    public EntityUid SpawnShrine(MapCoordinates at, WGPsionicTrial trial)
    {
        return SpawnAtPosition(trial == WGPsionicTrial.Relic ? RelicShrine : PhantomShrine, _transform.ToCoordinates(at));
    }

    /// <summary>Tells every psion where the nearest shrine on their map is, and whether something waits for them there.</summary>
    private void UpdatePulls()
    {
        _shrines.Clear();
        var shrines = EntityQueryEnumerator<WGPsionicShrineComponent, TransformComponent>();
        while (shrines.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapID != MapId.Nullspace)
                _shrines.Add(_transform.GetMapCoordinates(xform));
        }

        var psions = EntityQueryEnumerator<WGPsionComponent, TransformComponent>();
        while (psions.MoveNext(out var uid, out var psion, out var xform))
        {
            var here = _transform.GetMapCoordinates(xform);
            Vector2? at = null;
            var nearest = float.MaxValue;
            foreach (var shrine in _shrines)
            {
                if (shrine.MapId != here.MapId)
                    continue;

                var distance = (shrine.Position - here.Position).LengthSquared();
                if (distance >= nearest)
                    continue;

                nearest = distance;
                at = shrine.Position;
            }

            var pulled = at != null && !_side.IsSide && CallingOf(psion) != Calling.Nothing;
            if (pulled && nearest <= HearRange * HearRange)
                Hear(uid);

            if (psion.Pulled == pulled && psion.ShrineAt == at)
                continue;

            psion.Pulled = pulled;
            psion.ShrineAt = at;
            Dirty(uid, psion);
        }
    }

    /// <summary>Tells somebody beside a shrine they aren't looking for that there is something here to see.</summary>
    private void Hear(EntityUid uid)
    {
        if (_undertow.IsLooking(uid) || _timing.CurTime < _heard.GetValueOrDefault(uid) || !_blocker.CanConsciouslyPerformAction(uid))
            return;

        _heard[uid] = _timing.CurTime + HearInterval;
        _popup.PopupEntity(Loc.GetString("wg-psionics-shrine-heard"), uid, uid, PopupType.Medium);
    }

    #endregion

    #region At a shrine

    /// <summary>Every click on a shrine comes this way: it has no body, so nothing in the hand can be used on it.</summary>
    private void OnTouch(WGPsionicShrineTouchEvent args, EntitySessionEventArgs session)
    {
        if (session.SenderSession.AttachedEntity is not { } user || !TryGetEntity(args.Shrine, out var shrine)
            || !TryComp<WGPsionicShrineComponent>(shrine, out var comp) || !CanTouch(user, shrine.Value))
            return;

        _facing.TryFaceCoordinates(user, _transform.GetWorldPosition(shrine.Value));
        Approach((shrine.Value, comp), user);
    }

    private void OnExamined(Entity<WGPsionicShrineComponent> ent, ref ExaminedEvent args)
    {
        if (!TryComp<WGPsionComponent>(args.Examiner, out var psion) || !_undertow.IsLooking(args.Examiner))
            return;

        args.PushMarkup(Loc.GetString(CallingOf(psion) switch
        {
            Calling.Trial => "wg-psionics-shrine-examine-trial",
            Calling.Primary or Calling.Secondary => "wg-psionics-shrine-examine-choice",
            _ when HasPath(psion) => "wg-psionics-shrine-examine-path",
            _ => "wg-psionics-shrine-examine-nothing",
        }));
    }

    /// <summary>Someone lays a hand on a shrine. It answers only a psion with something to find there.</summary>
    public bool Approach(Entity<WGPsionicShrineComponent> shrine, EntityUid user)
    {
        if (!TryComp<WGPsionComponent>(user, out var psion) || !_undertow.IsLooking(user))
            return false;

        if (!TryComp<ActorComponent>(user, out var actor) || _open.ContainsKey(user))
            return false;

        switch (CallingOf(psion))
        {
            case Calling.Nothing when !HasPath(psion):
                _popup.PopupEntity(Loc.GetString("wg-psionics-shrine-nothing"), shrine, user);
                return false;
            case var _ when _side.IsSide:
                _popup.PopupEntity(Loc.GetString("wg-side-only-main"), shrine, user);
                return false;
            case Calling.Nothing:
                return OfferOwn((user, psion), shrine);
            case Calling.Primary:
            case Calling.Secondary:
                return OfferChoice((user, psion), shrine);
        }

        if (shrine.Comp.TurnedAway.TryGetValue(user, out var until) && until > _timing.CurTime)
        {
            _popup.PopupEntity(Loc.GetString("wg-psionics-shrine-turned-away"), shrine, user);
            return false;
        }

        BaseEui? trial = shrine.Comp.Trial switch
        {
            WGPsionicTrial.Phantom => Phantom(user, shrine),
            _ => Relic(user, shrine, psion),
        };
        if (trial == null)
            return false;

        _open[user] = trial;
        _eui.OpenEui(trial, actor.PlayerSession);
        return true;
    }

    private WGPsionicRelicEui Relic(EntityUid user, EntityUid shrine, WGPsionComponent psion)
    {
        var radius = psion.Rank >= WideRelicRank ? 2 : 1;
        // Enough touches that it can't be undone at a glance, few enough to leave some cells quiet.
        var touches = radius == 1 ? _random.Next(3, 6) : _random.Next(6, 11);
        var humming = WGPsionicRelicPuzzle.Scramble(radius, touches, new System.Random(_random.Next()));
        return new WGPsionicRelicEui(this, user, shrine, radius, humming);
    }

    private WGPsionicPhantomEui? Phantom(EntityUid user, EntityUid shrine)
    {
        var riddles = _proto.EnumeratePrototypes<WGPsionicRiddlePrototype>()
            .Where(r => r.Answers.Count > 1)
            .Select(r => new WGPsionicAsked(r.Question.Id, r.Answers.Select(a => a.Id).ToList(), 0))
            .ToList();
        foreach (var extra in _stories.Riddles)
        {
            riddles.Add(new WGPsionicAsked(extra.Question, extra.Answers.ToList(), extra.Correct, true));
        }

        if (riddles.Count == 0)
            return null;

        _random.Shuffle(riddles);
        var count = Math.Max(1, _cfg.GetCVar(WGPsionicsCVars.ShrineQuestions));
        var asked = riddles.Take(count).Select(r => r.Shuffled(_random)).ToList();
        return new WGPsionicPhantomEui(this, user, shrine, asked);
    }

    private bool CanTouch(EntityUid user, EntityUid shrine)
    {
        return InReach(user, shrine) && _intangible.CanTouch(user, shrine);
    }

    /// <summary>Whether a psion is still close enough to a shrine to go on with its trial.</summary>
    public bool InReach(EntityUid psion, EntityUid shrine)
    {
        return Exists(psion) && Exists(shrine)
            && _transform.InRange(Transform(psion).Coordinates, Transform(shrine).Coordinates, WGPsionicShrineComponent.Reach);
    }

    /// <summary>A trial or a choice was closed, by either side.</summary>
    public void TrialClosed(EntityUid psion, BaseEui eui)
    {
        if (_open.TryGetValue(psion, out var open) && open == eui)
            _open.Remove(psion);
    }

    private void CloseOpen(EntityUid psion)
    {
        if (_open.Remove(psion, out var eui) && !eui.IsShutDown)
            eui.Close();
    }

    /// <summary>A phantom was answered wrongly: it will not speak to that psion again for a while.</summary>
    public void Failed(EntityUid psion, EntityUid shrine)
    {
        if (!TryComp<WGPsionicShrineComponent>(shrine, out var comp))
            return;

        comp.TurnedAway[psion] = _timing.CurTime + TimeSpan.FromSeconds(_cfg.GetCVar(WGPsionicsCVars.ShrineCooldown));
        _adminLog.Add(LogType.WGPsionics, LogImpact.Low, $"{ToPrettyString(psion):player} failed a shrine's trial");
    }

    /// <summary>A trial was passed: the psion goes a rank deeper, and is asked to choose if that rank has room.</summary>
    public void Passed(EntityUid uid, EntityUid shrine)
    {
        CloseOpen(uid);
        if (!TryComp<WGPsionComponent>(uid, out var psion) || !psion.TrialReady || psion.Rank >= WGPsionicRanks.Max)
            return;

        RankUp((uid, psion));
        if (CallingOf(psion) is Calling.Primary or Calling.Secondary)
            OfferChoice((uid, psion), shrine);
    }

    /// <summary>Takes a psion one rank deeper, with everything that marks it.</summary>
    public void RankUp(Entity<WGPsionComponent> ent)
    {
        var rank = Math.Min(ent.Comp.Rank + 1, WGPsionicRanks.Max);
        var known = ent.Comp.Powers.ToArray();
        _psionics.MakePsion(ent.Owner, rank, ent.Comp.Primary, ent.Comp.Secondary);
        ent.Comp.Experience = 0f;
        Dirty(ent);

        var colour = ent.Comp.Colour;
        _psionics.Tell(_transform.GetMapCoordinates(ent.Owner), RankTellRadius, RankTellSeconds, colour, WGPsionicTellKind.Capstone);
        _psionics.Shimmer(Transform(ent.Owner).Coordinates, colour, 2f, RankTellSeconds);
        _chat.Private(ent, Loc.GetString("wg-psionics-rank-up", ("rank", rank)));
        _practice.Learn(ent, known);
        if (TryComp<ActorComponent>(ent, out var actor))
        {
            RaiseNetworkEvent(
                new WGFieldResponsePresenceEvent(WGFieldResponsePresence.Hush, Loc.GetString($"wg-psionics-rank-line-{rank}"), RankLineSeconds),
                actor.PlayerSession);
        }

        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{ToPrettyString(ent):player} passed a shrine's trial and reached rank {rank}");
    }

    #endregion
}
