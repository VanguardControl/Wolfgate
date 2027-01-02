using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Music;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.JoinQueue;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.NpcSquads;
using Content.Server._WG.Numob;
using Content.Server._WG.Planets.Hop;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.PlanetNatives;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Roles;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.News;

/// <summary>The beadles. Squads walk the timetable until they meet or hear of somebody, then think for themselves. Only a crowd has the dead replaced.</summary>
public sealed partial class WGCathedralGarrisonSystem : EntitySystem
{
    /// <summary>Squads in an empty round, and the players each further one takes. There are lines for 18.</summary>
    private const int Fewest = 5, PlayersEach = 13;

    /// <summary>Tiles a second in a fight and after one: a beadle never runs. In step they may walk faster to make good a delay.</summary>
    private const float Pace = 2.4f, InStep = 3.4f;

    /// <summary>How long nothing has to have troubled a squad before it goes back to its round.</summary>
    private static readonly TimeSpan CalmFor = TimeSpan.FromSeconds(8), LookEvery = TimeSpan.FromSeconds(0.5);

    /// <summary>How long after its time a question is still open: longer than a stroke, in which nobody presses it.</summary>
    private static readonly TimeSpan StillOpen = TimeSpan.FromSeconds(6);

    /// <summary>Whose command it is that keeps them at their posts, and how long it lasts when it isn't given again.</summary>
    public const string Posted = "garrison";

    private static readonly TimeSpan PostedFor = TimeSpan.FromSeconds(3);

    private static readonly ProtoId<WGCrewRolePrototype> Role = "WGCrewMarine";
    private static readonly ProtoId<WGCrewProfilePrototype> Profile = "WGCrewProfileBeadle";
    private static readonly ProtoId<NpcFactionPrototype> Faction = "WGChoir";
    private static readonly EntProtoId Body = "WGMobBeadleBody";

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WGSeatSystem _seats = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private RotateToFaceSystem _face = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralEyesSystem _eyes = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGCathedralPewSystem _pews = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGCathedralAshSystem _ash = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private WGPenitentSystem _penitents = default!;
    [Dependency] private WGSquadSystem _squads = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBeadleBodyEvent>(OnBody);
        SubscribeLocalEvent<WGPlanetHopCompletedEvent>(OnLanded);
        SubscribeLocalEvent<WGTimetableWalkerComponent, MobNearMissEvent>(OnShotAt);
    }

    /// <summary>A beadle, made the first time anybody comes near one's line.</summary>
    private void OnBody(ref WGBeadleBodyEvent args)
    {
        if (_crew.SpawnCrewman(Role, args.At, string.Empty, Outfit(args.Squad, args.Rank), Body, null, Profile) is not { } uid)
            return;

        args.Body = uid;
        _table.Lighten(uid);
        _meta.SetEntityName(uid, Loc.GetString("wg-cathedral-beadle"));
        EnsureComp<NpcFactionMemberComponent>(uid);
        _factions.ClearFactions(uid, false);
        _factions.AddFaction(uid, Faction);
        RemComp<WGPlanetNativeComponent>(uid);
        // They have their own few things to say.
        RemComp<MobBarkComponent>(uid);
        var speed = EnsureComp<MovementSpeedModifierComponent>(uid);
        _speed.ChangeBaseSpeed(uid, InStep, Pace, speed.BaseAcceleration, speed);
        if (!TryComp<WGCrewComponent>(uid, out var crew))
            return;

        crew.InfiniteAmmo = true;
        crew.CallsForHelp = false;
        _crew.Apply((uid, crew));
    }

    /// <summary>What one of a squad has on and carries, by his place in it. It is the same man in every round, so he has the same things.</summary>
    public ProtoId<StartingGearPrototype> Outfit(int squad, int rank)
    {
        var rules = _world.Rules;
        return rank switch
        {
            0 => Deal(rules.Lanterns, squad, rank),
            1 => Deal(rules.LongArms, squad, rank),
            3 => Deal(rules.HeavyArms, squad, rank),
            // The first of the two with guns is third in the squad, and the other is last.
            _ => Deal(rules.Guns, squad, 2, rank == 2 ? 0 : 1),
        };
    }

    /// <summary>One of some things for a squad, dealt like cards: in as many squads as there are things each comes once. <paramref name="next"/> is for whoever in it gets another.</summary>
    private static T Deal<T>(List<T> things, int squad, int seed, int next = 0)
    {
        squad = Math.Max(squad, 0);
        var order = Enumerable.Range(0, things.Count).ToArray();
        new Random(squad / things.Count * 5 + seed).Shuffle(order);
        return things[order[(squad + next) % things.Count]];
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_table.TryGetTable(out var found) || !TryComp<WGCathedralLayerComponent>(found, out var layer))
            return;

        var ground = found.Value;
        var garrison = EnsureComp<WGCathedralGarrisonComponent>(ground);
        var now = _timing.CurTime;
        if (now < garrison.NextLook)
            return;

        garrison.NextLook = now + LookEvery;
        _table.Muster(ground, (int) MathF.Ceiling((Fewest + _seats.InPlay / PlayersEach) * _pews.Garrison * (_feasts.On?.Patrols ?? 1f)));
        while (garrison.Squads.Count < ground.Comp.Mustered)
        {
            garrison.Squads.Add(new WGBeadleSquad { Index = garrison.Squads.Count });
        }

        foreach (var squad in garrison.Squads)
        {
            Step(ground, layer, squad, now);
        }

        Listen(ground, layer, garrison, now);
    }

    /// <summary>What one squad does next.</summary>
    private void Step(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, WGBeadleSquad squad, TimeSpan now)
    {
        var men = Men(ground, squad);
        if (squad.Order is { } gone && !HasComp<WGSquadComponent>(gone))
            squad.Order = null;

        Meet(ground, squad, men, now);
        // Whoever was asked may have gone where nobody can ask them again.
        if (squad.Question is { } question && (!HasComp<WGCathedralVisitorComponent>(question.Visitor) || now > question.Until + StillOpen))
            squad.Question = null;

        if (squad.Errand is { } errand)
            GoOn(ground, layer, squad, errand, men, now);

        men = Men(ground, squad);
        if (men.Count == 0)
        {
            squad.Question = null;
            Leave(squad);
            return;
        }

        KeepPosts(squad, men);
        if (GoWith(ground, squad, men, now) || Takes(ground, layer, squad, men, now) || WalksBeside(ground, squad, men, now))
            return;

        if (squad.Order == null)
        {
            if (!men.TrueForAll(KeepsUp))
                Rouse(ground, squad, men, now);
            return;
        }

        if (squad.Errand != null)
            return;

        if (squad.FallIn == null && men.Exists(KeepsUp))
            Rouse(ground, squad, men, now);

        if (men.Any(man => _senses.InContact(man) || _news.Minds(man) || HasComp<WGListeningComponent>(man)) || squad.Question != null)
        {
            squad.Troubled = now;
            squad.FallIn = null;
            return;
        }

        if (now - squad.Troubled >= CalmFor)
            GoBack(ground, layer, squad, men, now);
    }

    /// <summary>Whether one of a squad walks its round by the timetable, with its own mind asleep.</summary>
    private bool KeepsUp(EntityUid man)
    {
        return !Comp<WGTimetableWalkerComponent>(man).Lost;
    }

    /// <summary>The people of a squad who are on the ground and on their feet.</summary>
    private List<EntityUid> Men(Entity<WGTimetableComponent> ground, WGBeadleSquad squad)
    {
        var men = new List<EntityUid>(WGCathedralTimetable.SquadSize);
        var first = ground.Comp.Table!.LineOf(squad.Index);
        for (var line = first; line < first + WGCathedralTimetable.SquadSize; line++)
        {
            if (ground.Comp.Bodies[line] is { } body && !TerminatingOrDeleted(body) && Transform(body).MapUid == ground.Owner && _mobs.IsAlive(body)
                && HasComp<WGTimetableWalkerComponent>(body))
                men.Add(body);
        }

        return men;
    }

    /// <summary>Has a whole squad leave its round and think for itself, standing where it is until it knows better.</summary>
    private void Rouse(Entity<WGTimetableComponent> ground, WGBeadleSquad squad, List<EntityUid> men, TimeSpan now)
    {
        squad.Troubled = now;
        squad.FallIn = null;
        if (squad.Order is not { } uid || !TryComp<WGSquadComponent>(uid, out var order))
        {
            var formed = _squads.Form(ground, "beadle");
            (uid, order) = (formed.Owner, formed.Comp);
            // They have nowhere to fall back to, and they don't go round anybody.
            order.Nerve = 10f;
            order.Aggression = 0f;
            squad.Order = uid;
        }

        foreach (var man in men)
        {
            _table.Lose((man, Comp<WGTimetableWalkerComponent>(man)));
            _squads.Join((uid, order), man);
        }

        if (squad.Errand == null)
            _squads.Command((uid, order), WGSquadOrder.Hold, posts: Stands(ground, men));
    }

    /// <summary>Where each of some people stands, or beside the ship they have got onto.</summary>
    private List<EntityCoordinates> Stands(EntityUid ground, IEnumerable<EntityUid> men)
    {
        return men.Select(man => Transform(man).GridUid == ground ? Transform(man).Coordinates : _squads.Footing(ground, At(man))).ToList();
    }

    /// <summary>Has a squad that holds a place stand there. Left to themselves they stroll off, whoever they are watching.</summary>
    private void KeepPosts(WGBeadleSquad squad, List<EntityUid> men)
    {
        if (!TryComp<WGSquadComponent>(squad.Order, out var order))
            return;

        var stand = order.Order == WGSquadOrder.Hold && !men.Any(man => _senses.InContact(man));
        foreach (var man in men)
        {
            if (stand && CompOrNull<WGCrewComponent>(man)?.Post is { } post && order.Posts.Contains(post))
                _commands.Command(man, MobCommand.Hold(post, 1f, PostedFor, Posted));
            else
                _commands.Clear(man, Posted);
        }
    }

    /// <summary>A calm squad rejoins its lines together, or at once if nobody is there to see.</summary>
    private void GoBack(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, WGBeadleSquad squad, List<EntityUid> men, TimeSpan now)
    {
        if (men.All(man => _table.Nearest(At(man) - layer.Centre) > WGTimetableSystem.Far))
        {
            Stow(ground, squad, men);
            return;
        }

        if (squad.FallIn is { } at)
        {
            if (now < at)
                return;

            squad.FallIn = null;
            if (!men.All(man => (_table.Where(ground, Comp<WGTimetableWalkerComponent>(man).Line, now).At + layer.Centre - At(man)).Length() < 2.5f))
                return;

            var all = men.ToArray();
            Dismiss(squad);
            foreach (var man in all)
            {
                _table.Settle((man, Comp<WGTimetableWalkerComponent>(man)));
            }

            return;
        }

        if (!TryComp<WGSquadComponent>(squad.Order, out var order))
            return;

        // In the order the squad hands its posts out.
        var standing = _squads.Standing(order);
        for (var wait = 5; wait < WGTimetableLine.Turn; wait += 2)
        {
            var then = now + TimeSpan.FromSeconds(wait);
            var spots = standing.Select(man => _table.Where(ground, Comp<WGTimetableWalkerComponent>(man).Line, then).At + layer.Centre).ToList();
            if (standing.Zip(spots).Any(pair => (At(pair.First) - pair.Second).Length() > (wait - 4) * Pace * 0.7f))
                continue;

            squad.FallIn = then;
            _squads.Command((squad.Order!.Value, order), WGSquadOrder.Hold, posts: spots.Select(spot => new EntityCoordinates(ground, spot)).ToList());
            return;
        }
    }

    /// <summary>Puts a squad's bodies away until somebody is near its lines again.</summary>
    private void Stow(Entity<WGTimetableComponent> ground, WGBeadleSquad squad, List<EntityUid> men)
    {
        var all = men.ToArray();
        Dismiss(squad);
        foreach (var man in all)
        {
            _table.Settle((man, Comp<WGTimetableWalkerComponent>(man)));
            _table.PutAway(ground, man);
        }
    }

    private void Dismiss(WGBeadleSquad squad)
    {
        squad.Question = null;
        squad.FallIn = null;
        if (squad.Order is not { } order)
            return;

        squad.Order = null;
        if (TryComp<WGSquadComponent>(order, out var comp))
        {
            foreach (var man in comp.Members.ToArray())
            {
                _commands.Clear(man, Posted);
                RemComp<WGSquadMemberComponent>(man);
            }
        }

        QueueDel(order);
    }

    private Vector2 At(EntityUid uid) => _transform.GetWorldPosition(uid);

    /// <summary>The garrison, while there is one.</summary>
    private bool TryGet(out Entity<WGTimetableComponent> ground, out WGCathedralGarrisonComponent garrison)
    {
        ground = default;
        garrison = default!;
        if (!_table.TryGetTable(out var found) || !TryComp<WGCathedralGarrisonComponent>(found, out var comp))
            return false;

        (ground, garrison) = (found.Value, comp);
        return true;
    }

    /// <summary>The squad somebody is of.</summary>
    private WGBeadleSquad? SquadOf(EntityUid beadle)
    {
        return TryComp<WGTimetableWalkerComponent>(beadle, out var walker) && walker.Squad >= 0
            && TryComp<WGCathedralGarrisonComponent>(walker.Ground, out var garrison) && walker.Squad < garrison.Squads.Count
            ? garrison.Squads[walker.Squad]
            : null;
    }
}
