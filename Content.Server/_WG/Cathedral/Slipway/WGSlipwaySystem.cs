using System.Linq;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Prisoners;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Encounters;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Performance;
using Content.Server.Popups;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Encounters;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Slipway;

/// <summary>The Slipway: rebuilds a lost ship a length at a time and moves it to the steeple when whole. They raid while the world is up.</summary>
public sealed partial class WGSlipwaySystem : EntitySystem
{
    private const WGCathedralChapelKind Kind = WGCathedralChapelKind.Slipway;

    /// <summary>Ships that can lie at the top, and that can be out, at once.</summary>
    public const int MostMoored = 3, MostOut = 4;

    /// <summary>Tiles from the chapel's middle within which its hull is, and that somebody needs to stand on.</summary>
    private const float Reach = 18f, Room = 0.6f;

    /// <summary>Strokes the work waits for nobody to look before it is done all the same, and the share of a length that looks are asked of.</summary>
    private const int Patience = 3, Sample = 5;

    /// <summary>What a length coming down counts for with the garrison.</summary>
    private const float FallNoise = 10f;

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.5), Breath = TimeSpan.FromSeconds(WGCathedralBreath.Length);

    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ShuttleSystem _shuttles = default!;
    [Dependency] private WGCathedralAshSystem _ash = default!;
    [Dependency] private WGCathedralCellSystem _cells = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralEyesSystem _eyes = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;
    [Dependency] private WGCathedralPewSystem _pews = default!;
    [Dependency] private WGCathedralShipLogSystem _log = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGCrewPlannerSystem _planner = default!;
    [Dependency] private WGCrewWorkSystem _work = default!;
    [Dependency] private WGEncounterSchedulerSystem _scheduler = default!;
    [Dependency] private WGEncounterSystem _encounters = default!;
    [Dependency] private WGGridDeleteSystem _deletes = default!;
    [Dependency] private WGGridLoadSystem _loads = default!;

    private readonly HashSet<Entity<MobStateComponent>> _on = new();
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGChapelsReadyEvent>(OnReady);
        SubscribeLocalEvent<WGCathedralChapelEvent>(OnChapel);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<WGAbductCarriedOffEvent>(OnCarriedOff);
        SubscribeLocalEvent<WGSlipwayComponent, ComponentShutdown>(OnShutdown);
    }

    /// <summary>Two lengths are up as the world is made. The third is what they are waiting for.</summary>
    private void OnReady(ref WGChapelsReadyEvent args)
    {
        var (ground, chapels) = args;
        if (chapels.Chapels.FirstOrDefault(one => one.Kind == Kind) is not { } chapel)
            return;

        var slip = EnsureComp<WGSlipwayComponent>(ground);
        foreach (var piece in _lookup.GetEntitiesInRange<WGSlipHullComponent>(chapel.Centre, Reach, LookupFlags.Static | LookupFlags.Sundries))
        {
            while (slip.Lengths.Count <= piece.Comp.Length)
            {
                slip.Lengths.Add(new WGSlipLength());
            }

            var xform = Transform(piece);
            slip.Lengths[piece.Comp.Length].Pieces.Add(new WGChapelPiece
            {
                Uid = piece,
                Proto = MetaData(piece).EntityPrototype!.ID,
                At = xform.Coordinates,
                Turn = xform.LocalRotation,
            });
        }

        if (slip.Lengths.Count == 0)
            return;

        Down(slip.Lengths[^1]);
        for (var length = 0; length < slip.Lengths.Count; length++)
        {
            if (!Carries(chapel, length))
                Down(slip.Lengths[length]);
        }

        slip.NextHand = WGCathedralBreath.OverNext(chapel.Road, _timing.CurTime, chapels.Chapels.Count);
    }

    private void OnShutdown(Entity<WGSlipwayComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Coming is { } load)
            _loads.Abort(load);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, LookEvery);
        if (!TryGet(out var ground, out var slip) || !_chapels.TryGet(Kind, out _, out var chapel))
            return;

        // Whoever is flown away by somebody is theirs.
        slip.Moored.RemoveAll(ship => TerminatingOrDeleted(ship.Grid) || !IsMoored(ground, ship.Grid));
        slip.Raiders.RemoveAll(raider => TerminatingOrDeleted(raider));
        Tie(ground, slip, now);

        var held = WGCathedralBreath.Held(WGCathedralBreath.At(now));
        if (slip.Held && !held)
            slip.Waited++;
        slip.Held = held;
        slip.Done &= held;
        if (held)
        {
            Fill(slip);
            if (!slip.Done)
                Do(chapel, slip);
        }

        if (now < slip.NextHand)
            return;

        slip.NextHand = WGCathedralBreath.OverNext(chapel.Road, now + Breath, Comp<WGCathedralChapelsComponent>(ground).Chapels.Count);
        HandOver();
    }

    /// <summary>The hand lies over the Slipway: there is a length to put up or a ship to launch, and one of those at the top goes out.</summary>
    public void HandOver()
    {
        if (!TryGet(out var ground, out var slip) || !_chapels.TryGet(Kind, out _, out var chapel))
            return;

        if (_chapels.Has(Kind))
            Raid(ground, slip);
        if (slip.Work != WGSlipWork.None || !_chapels.Has(Kind) && !_chapels.Turned(Kind))
            return;

        slip.Waited = 0;
        var next = slip.Lengths.FindIndex(length => !length.Stands);
        if (next >= 0)
        {
            // Each has to have the one before it to be put against.
            if (Carries(chapel, next))
                (slip.Work, slip.Next) = (WGSlipWork.Raises, next);
            return;
        }

        if (slip.Lengths.Count > 0 && slip.Coming == null && slip.Moored.Count < MostMoored && !AtTheTop(ground))
            slip.Work = WGSlipWork.Launches;
    }

    /// <summary>Does what there is to do, if nobody has the place it is done in before their eyes.</summary>
    private void Do(WGCathedralChapel chapel, WGSlipwayComponent slip)
    {
        switch (slip.Work)
        {
            case WGSlipWork.Raises when !Carries(chapel, slip.Next):
                slip.Work = WGSlipWork.None;
                return;
            case WGSlipWork.Raises when slip.Waited >= Patience || !Watched(chapel, slip, slip.Next):
                (slip.Work, slip.Done) = (WGSlipWork.None, true);
                slip.Lengths[slip.Next].Stands = true;
                Fill(slip);
                Log.Info($"Length {slip.Next + 1} is up in the Slipway.");
                return;
            case WGSlipWork.Launches when slip.Waited >= Patience || !Enumerable.Range(0, slip.Lengths.Count).Any(length => Watched(chapel, slip, length)):
                (slip.Work, slip.Done) = (WGSlipWork.None, true);
                foreach (var length in slip.Lengths)
                {
                    Down(length);
                }

                Launch(slip);
                return;
        }
    }

    /// <summary>Whether somebody looks at a length or at what it lies on.</summary>
    private bool Watched(WGCathedralChapel chapel, WGSlipwayComponent slip, int length)
    {
        var pieces = slip.Lengths[length].Pieces.Where((_, index) => index % Sample == 0).Concat(chapel.Parts[length].Pieces);
        return pieces.Any(piece => piece.Uid is { } uid && !TerminatingOrDeleted(uid) && _eyes.On(uid));
    }

    /// <summary>Whether the cradle a length lies on would hold one.</summary>
    private static bool Carries(WGCathedralChapel chapel, int length)
    {
        return length < chapel.Parts.Count && chapel.Parts[length].State != WGPartState.Gone;
    }

    /// <summary>Puts up whatever is missing of the lengths that stand, but never on top of anybody.</summary>
    private void Fill(WGSlipwayComponent slip)
    {
        foreach (var length in slip.Lengths)
        {
            if (!length.Stands)
                continue;

            foreach (var piece in length.Pieces)
            {
                if (piece.Uid is { } uid && !TerminatingOrDeleted(uid))
                    continue;

                _on.Clear();
                _lookup.GetEntitiesInRange(piece.At, Room, _on);
                piece.Uid = _on.Count == 0 ? SpawnAttachedTo(piece.Proto, piece.At, rotation: piece.Turn) : null;
            }
        }
    }

    private void Down(WGSlipLength length)
    {
        length.Stands = false;
        foreach (var piece in length.Pieces)
        {
            QueueDel(piece.Uid);
            piece.Uid = null;
        }
    }

    /// <summary>A cradle has given, and what lay on it is to do again. Nothing that was to go up after it can.</summary>
    private void OnChapel(ref WGCathedralChapelEvent args)
    {
        if (args.Chapel.Kind != Kind || args.Part is not { State: WGPartState.Gone } part || !TryComp<WGSlipwayComponent>(args.Ground, out var slip)
            || part.Index >= slip.Lengths.Count)
            return;

        if (slip.Work == WGSlipWork.Launches || slip.Work == WGSlipWork.Raises && slip.Next >= part.Index)
            slip.Work = WGSlipWork.None;
        var length = slip.Lengths[part.Index];
        if (!length.Stands)
            return;

        Down(length);
        var at = part.Pieces[0].At;
        _ash.Jump(at, WGAshJump.Falls, Reach);
        _garrison.Noise(_transform.ToMapCoordinates(at).Position, FallNoise);
        _popup.PopupCoordinates(Loc.GetString("wg-cathedral-slipway-falls"), at, PopupType.LargeCaution);
    }

    /// <summary>As the world goes under, those that are out break off, and aren't seen again.</summary>
    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase != WGCathedralPhase.Under || !TryGet(out _, out var slip))
            return;

        foreach (var raider in slip.Raiders)
        {
            if (!TerminatingOrDeleted(raider))
                _encounters.Resolve(raider, WGEncounterResolution.Expired);
        }

        slip.Raiders.Clear();
    }

    /// <summary>The Slipway, once it is built.</summary>
    private bool TryGet(out Entity<WGCathedralLandComponent> ground, out WGSlipwayComponent slip)
    {
        slip = default!;
        ground = default;
        if (!_world.TryGetGround(out var found) || !TryComp<WGSlipwayComponent>(found, out var comp))
            return false;

        (ground, slip) = (found.Value, comp);
        return true;
    }
}
