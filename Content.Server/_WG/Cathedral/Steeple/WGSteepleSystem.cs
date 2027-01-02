using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server.Shuttles.Events;
using Content.Shared._CE.ZLevels.Core.EntitySystems;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Steeple;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared.Buckle.Components;
using Content.Shared.Camera;
using Content.Shared.Cuffs.Components;
using Content.Shared.Doors;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Prying.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Steeple;

/// <summary>The steeple: a stair that can't be run up, a harbour only the Choir can enter, a roof and an empty seat.</summary>
public sealed partial class WGSteepleSystem : EntitySystem
{
    /// <summary>The storey the ships tie up at, and the one with the door to the roof.</summary>
    public const int Top = 4, Hold = 1;

    /// <summary>Tiles from a stair at which somebody took it, and didn't fall past it.</summary>
    private const float ByStair = 2.4f;

    /// <summary>Times a runner is turned back before they are told why.</summary>
    private const int Tells = 3;

    /// <summary>How far everybody at the end of the roof sees, and how much more has to be sent to them for it.</summary>
    private const float Far = 1.5f;

    /// <summary>What a ship that ties up counts for with the garrison.</summary>
    private const float Moors = 10f;

    /// <summary>The end of the roof's ridge, over the great doors, from the middle of the church.</summary>
    private static readonly Box2 Ridge = new(-4f, -42f, 5f, -32f);

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.5), AsksAfter = TimeSpan.FromSeconds(15), AsksAgain = TimeSpan.FromSeconds(60);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedContentEyeSystem _eyes = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralShipLogSystem _ships = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGChandlerSystem _chandler = default!;
    [Dependency] private WGChoirSystem _choir = default!;

    private readonly List<(EntityUid Who, int From, Vector2 Stair)> _ran = new();
    private readonly Dictionary<EntityUid, int> _turned = new();
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<InputMoverComponent, CEZLevelMapMoveEvent>(OnClimbed);
        SubscribeLocalEvent<WGHarbourDoorComponent, BeforeDoorOpenedEvent>(OnDoor);
        SubscribeLocalEvent<WGHarbourDoorComponent, BeforePryEvent>(OnPry);
        SubscribeLocalEvent<DockEvent>(OnDock);
        SubscribeLocalEvent<WGRidgeViewComponent, GetEyePvsScaleEvent>((Entity<WGRidgeViewComponent> _, ref GetEyePvsScaleEvent args) => args.Scale += Far - 1f);
        SubscribeLocalEvent<WGNinthSeatComponent, StrappedEvent>(OnSat);
        SubscribeLocalEvent<WGNinthSeatComponent, UnstrappedEvent>(OnGotUp);
        SubscribeLocalEvent<WGCathedralPhaseEvent>((ref WGCathedralPhaseEvent _) => _turned.Clear());
    }

    /// <summary>Whoever takes one of its stairs at a run is noted, and turned back once they are up it.</summary>
    private void OnClimbed(Entity<InputMoverComponent> ent, ref CEZLevelMapMoveEvent args)
    {
        if (!ent.Comp.Sprinting || !WGCathedralNewsSystem.Steps(ent) || Math.Abs(args.Offset) != 1 || !HasComp<ActorComponent>(ent) || !_chapels.Kept(WGCathedralChapelKind.Cells)
            || !_world.TryGetGround(out var ground) || !TryComp<WGSteepleComponent>(ground, out var steeple))
            return;

        var to = StoreyOf(ground.Value, ent);
        var from = to - args.Offset;
        var stair = Math.Min(from, to);
        if (to < 0 || stair < 0 || stair >= steeple.Stairs.Count || (_transform.GetWorldPosition(ent) - steeple.Stairs[stair]).Length() > ByStair)
            return;

        _ran.Add((ent, from, steeple.Stairs[stair]));
    }

    /// <summary>The storey of the steeple whose level somebody is on, or -1.</summary>
    private int StoreyOf(Entity<WGCathedralLandComponent> ground, EntityUid uid)
    {
        var map = Transform(uid).MapUid;
        if (map == ground.Owner)
            return 0;

        foreach (var (storey, deck) in ground.Comp.Decks)
        {
            if (!TerminatingOrDeleted(deck) && Transform(deck).MapUid == map)
                return storey;
        }

        return -1;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        TurnBack();
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, LookEvery);
        if (!_world.TryGetGround(out var ground) || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return;

        LookOut(ground.Value, layer.Centre);
        AskSeated(now);
    }

    /// <summary>They are on the deck they left, across from the stair they took, with the same half turn to do again.</summary>
    private void TurnBack()
    {
        if (_ran.Count == 0)
            return;

        if (_world.TryGetGround(out var ground) && TryComp<WGSteepleComponent>(ground, out var steeple))
        {
            foreach (var (who, from, stair) in _ran)
            {
                var floor = from == 0 ? ground.Value.Owner : ground.Value.Comp.Decks.GetValueOrDefault(from);
                if (TerminatingOrDeleted(who) || TerminatingOrDeleted(floor))
                    continue;

                // It is only a stair if the song doesn't carry to one end of it.
                if (_quiet.IsQuiet(who) || Transform(floor).MapUid is { } level && _quiet.IsQuiet(level, stair))
                    continue;

                _transform.SetCoordinates(who, _chandler.Across(steeple, floor, stair));
                var times = _turned[who] = _turned.GetValueOrDefault(who) + 1;
                if (times == Tells)
                    _popup.PopupEntity(Loc.GetString("wg-cathedral-steeple-walk"), who, who, PopupType.Small);
            }
        }

        _ran.Clear();
    }

    /// <summary>From the stair it opens to anybody. From the moorings it takes a hand that is the Choir's, whoever holds them.</summary>
    private void OnDoor(Entity<WGHarbourDoorComponent> ent, ref BeforeDoorOpenedEvent args)
    {
        if (args.Cancelled || args.User is not { } user)
            return;

        var way = _transform.GetWorldPosition(user) - _transform.GetWorldPosition(ent);
        var inside = _transform.GetWorldRotation(Transform(ent).GridUid ?? ent).RotateVec(ent.Comp.Inside);
        if (Vector2.Dot(way, inside) > 0f || LetsIn(user))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("wg-cathedral-steeple-shut"), ent, user);
    }

    private bool LetsIn(EntityUid user)
    {
        if (_world.IsChoir(user) || _chapels.Turned(WGCathedralChapelKind.Slipway))
            return true;

        return CompOrNull<PullerComponent>(user)?.Pulling is { } held && _world.IsChoir(held)
            && (_mobs.IsIncapacitated(held) || CompOrNull<CuffableComponent>(held)?.CuffedHandCount > 0);
    }

    private void OnPry(Entity<WGHarbourDoorComponent> ent, ref BeforePryEvent args)
    {
        args.Cancelled = true;
        args.Message = "wg-cathedral-steeple-pry";
    }

    /// <summary>A ship that ties up is felt all the way down.</summary>
    private void OnDock(DockEvent args)
    {
        if (!_world.TryGetGround(out var ground) || !ground.Value.Comp.Decks.TryGetValue(Top, out var top) || args.GridAUid != top && args.GridBUid != top)
            return;

        _garrison.Noise(_transform.GetWorldPosition(top), Moors);
        _chandler.Somebody();
    }

    /// <summary>Has everybody at the end of the roof see half as far again, and no longer once they leave it.</summary>
    private void LookOut(Entity<WGCathedralLandComponent> ground, Vector2 centre)
    {
        var looking = EntityQueryEnumerator<WGRidgeViewComponent>();
        while (looking.MoveNext(out var uid, out _))
        {
            if (OnRidge(ground, centre, uid))
                continue;

            RemComp<WGRidgeViewComponent>(uid);
            _eyes.SetMaxZoom(uid, SharedContentEyeSystem.DefaultZoom);
            _eyes.ResetZoom(uid);
            _eyes.UpdatePvsScale(uid);
        }

        foreach (var (_, mob) in _world.Visitors())
        {
            // Whoever can see further already is left to it.
            if (HasComp<WGRidgeViewComponent>(mob) || !OnRidge(ground, centre, mob) || !TryComp<ContentEyeComponent>(mob, out var eye)
                || eye.MaxZoom != SharedContentEyeSystem.DefaultZoom)
                continue;

            EnsureComp<WGRidgeViewComponent>(mob);
            _eyes.SetMaxZoom(mob, new Vector2(Far), eye);
            _eyes.SetZoom(mob, new Vector2(Far), eye: eye);
            _eyes.UpdatePvsScale(mob, eye);
        }
    }

    private bool OnRidge(Entity<WGCathedralLandComponent> ground, Vector2 centre, EntityUid uid)
    {
        return ground.Comp.Decks.TryGetValue(Hold, out var deck) && !TerminatingOrDeleted(deck) && !TerminatingOrDeleted(uid)
            && Transform(uid).MapUid == Transform(deck).MapUid
            && Ridge.Contains(_transform.GetWorldPosition(uid) - centre);
    }

    /// <summary>They see a harbour from it, with the ships that were lost at the quay and room for theirs.</summary>
    private void OnSat(Entity<WGNinthSeatComponent> ent, ref StrappedEvent args)
    {
        var mob = args.Buckle.Owner;
        ent.Comp.Sits = mob;
        ent.Comp.Asks = _timing.CurTime + AsksAfter;
        _popup.PopupEntity(Loc.GetString("wg-cathedral-steeple-seat"), mob, mob, PopupType.Medium);

        var sight = EnsureComp<WGHarbourSightComponent>(mob);
        var yours = _world.CameBy(mob) ?? Name(mob);
        sight.Yours = yours;
        sight.Ships = _ships.Lost().Select(ship => ship.Name).Where(name => name != yours).Take(WGHarbourSightComponent.Berths).ToList();
        sight.Since = _timing.CurTime;
        Dirty(mob, sight);
    }

    private void OnGotUp(Entity<WGNinthSeatComponent> ent, ref UnstrappedEvent args)
    {
        ent.Comp.Sits = null;
        RemCompDeferred<WGHarbourSightComponent>(args.Buckle);
    }

    /// <summary>It is a kept seat like those in the pews: after a while the song asks whoever sits in it.</summary>
    private void AskSeated(TimeSpan now)
    {
        var seats = EntityQueryEnumerator<WGNinthSeatComponent>();
        while (seats.MoveNext(out _, out var seat))
        {
            if (seat.Sits is not { } mob || TerminatingOrDeleted(mob) || now < seat.Asks || !_mobs.IsAlive(mob) || _world.IsChoir(mob) || _quiet.IsQuiet(mob)
                || HasComp<WGChoirOfferComponent>(mob) || TryComp<CuffableComponent>(mob, out var cuffs) && !cuffs.CanStillInteract
                || !TryComp<ActorComponent>(mob, out var actor))
                continue;

            seat.Asks = now + AsksAgain;
            _choir.Offer(actor.PlayerSession, mob);
        }
    }
}
