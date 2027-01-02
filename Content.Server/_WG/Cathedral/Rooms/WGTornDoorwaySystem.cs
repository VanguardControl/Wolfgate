using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.World;
using Content.Server.Carrying;
using Content.Server.Popups;
using Content.Server.Spawners.Components;
using Content.Server.Station.Components;
using Content.Server._WG.Cathedral.Hounds;
using Content.Shared._WG.Cathedral;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Ghost;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared._WG.Cathedral.People;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Rooms;

/// <summary>The doorway in the torn chapel's far wall, with nothing behind it.</summary>
[RegisterComponent, Access(typeof(WGTornDoorwaySystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGTornDoorwayComponent : Component
{
    /// <summary>The station it leads to, by the start of its name, before any other.</summary>
    [DataField]
    public string Leads = "ASF Lantern Post";

    [DataField]
    public TimeSpan Stands = TimeSpan.FromSeconds(3), Between = TimeSpan.FromSeconds(10);

    /// <summary>Who stands in it, and since when.</summary>
    [ViewVariables]
    public EntityUid? Standing;

    [ViewVariables]
    public TimeSpan Since, Next;
}

/// <summary>A way out on foot: whoever stands in the doorway for a moment is somewhere else, with everything they carry.</summary>
public sealed partial class WGTornDoorwaySystem : EntitySystem
{
    /// <summary>Tiles from its middle within which somebody stands in it, and the speed above which they walk by.</summary>
    private const float InIt = 0.8f, Still = 0.3f;

    /// <summary>Tiles from somebody who leaves by it within which those who go with them leave too.</summary>
    private const float WithThem = 7f;

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(0.25);
    private static readonly EntProtoId Opens = "WGDreamDoor";
    private static readonly SoundSpecifier BellSound = new SoundCollectionSpecifier("ChurchBell");

    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private CarryingSystem _carrying = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGGoesAlongSystem _along = default!;

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        var doors = EntityQueryEnumerator<WGTornDoorwayComponent, TransformComponent>();
        while (doors.MoveNext(out var uid, out var door, out var xform))
        {
            if (Stands(xform) is not { } mob)
            {
                door.Standing = null;
                continue;
            }

            if (door.Standing != mob)
            {
                door.Standing = mob;
                door.Since = now;
                if (now >= door.Next)
                    _popup.PopupEntity(Loc.GetString(Carries(mob) ? "wg-cathedral-torn-wall" : "wg-cathedral-torn-open"), mob, mob);
                continue;
            }

            if (now < door.Next || now - door.Since < door.Stands || Carries(mob))
                continue;

            door.Next = now + door.Between;
            door.Standing = null;
            Send((uid, door), mob);
        }
    }

    private EntityUid? Stands(TransformComponent door)
    {
        foreach (var (mob, _) in _lookup.GetEntitiesInRange<ActorComponent>(door.Coordinates, InIt))
        {
            // Whoever is carried goes with whoever carries them.
            if (HasComp<GhostComponent>(mob) || IsCarried(mob) || !HasComp<MobStateComponent>(mob) || TryComp<PhysicsComponent>(mob, out var physics) && physics.LinearVelocity.Length() > Still)
                continue;

            return mob;
        }

        return null;
    }

    /// <summary>Whether somebody is in another's arms, or in a bag of theirs.</summary>
    private bool IsCarried(EntityUid mob)
    {
        for (var by = Transform(Seat(mob) ?? mob).ParentUid; by.IsValid(); by = Transform(by).ParentUid)
        {
            if (HasComp<MobStateComponent>(by))
                return true;
        }

        return false;
    }

    /// <summary>Whether somebody has the Keystone with them, in whatever it is. To them the doorway is a wall.</summary>
    private bool Carries(EntityUid mob)
    {
        // What they sit in comes along, and whatever is in it.
        var with = Seat(mob) ?? mob;
        var stones = EntityQueryEnumerator<WGKeystoneComponent>();
        while (stones.MoveNext(out var stone, out _))
        {
            if (_transform.ContainsEntity(with, stone))
                return true;
        }

        return false;
    }

    /// <summary>Sends somebody through, with whoever they have by the hand and those who go with them. False if it leads nowhere.</summary>
    public bool Send(Entity<WGTornDoorwayComponent> door, EntityUid mob)
    {
        if (Leads(door) is not { } to)
            return false;

        var led = Led(mob);
        var company = _along.Company(mob, WithThem);
        Through(mob, to);
        if (led is { } other)
            Through(other, to);
        foreach (var one in company)
        {
            if (one != led && !IsCarried(one))
                Through(one, to);
        }

        Log.Info($"{ToPrettyString(mob)} left the Shard by the torn doorway.");
        return true;
    }

    /// <summary>Who somebody leads, by the hand, in a chair or on a stretcher. Null if they can't come along.</summary>
    private EntityUid? Led(EntityUid mob)
    {
        if (CompOrNull<PullerComponent>(mob)?.Pulling is not { } pulled)
            return null;

        var led = CompOrNull<StrapComponent>(pulled)?.BuckledEntities.FirstOrNull() ?? pulled;
        return Carries(led) || !HasComp<MobStateComponent>(led) || StaysHere(led) ? null : led;
    }

    /// <summary>What somebody sits in that can move: a wheelchair, a bike, a stretcher or a mech. Not a pew.</summary>
    private EntityUid? Seat(EntityUid mob)
    {
        var seat = CompOrNull<MechPilotComponent>(mob)?.Mech ?? CompOrNull<BuckleComponent>(mob)?.BuckledTo;
        return seat is { } one && !Transform(one).Anchored ? one : null;
    }

    /// <summary>The Shard's own don't fit through, but for players and those who want to be gone.</summary>
    private bool StaysHere(EntityUid mob)
    {
        return (HasComp<WGPilgrimComponent>(mob) || HasComp<WGHoundComponent>(mob)) && !HasComp<ActorComponent>(mob) && !HasComp<WGDissenterComponent>(mob);
    }

    /// <summary>Leaves somebody at a station, or at any other if that isn't there. False if there is none.</summary>
    public bool Leave(EntityUid mob, string station)
    {
        if (Harbour(station) is not { } to)
            return false;

        Through(mob, to);
        return true;
    }

    private void Through(EntityUid mob, EntityCoordinates to)
    {
        // Nobody is left at a station without their wheelchair.
        var seat = Seat(mob);
        if (seat is { } chair)
        {
            LetGo(mob);
            LetGo(chair);
        }
        else
        {
            Loose(mob);
            _containers.TryRemoveFromContainer(mob, true);
        }

        var whole = seat ?? mob;
        SetDown(whole);
        _transform.SetCoordinates(whole, to);
        SpawnAttachedTo(Opens, to);
        // The bell behind them, once, however long it is to the next. Whoever they carry hears it too.
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } one || one != whole && !_transform.ContainsEntity(whole, one))
                continue;

            _audio.PlayGlobal(BellSound, session, AudioParams.Default.WithVolume(-6f));
            _popup.PopupEntity(Loc.GetString("wg-cathedral-torn-through"), one, session, PopupType.Large);
        }
    }

    /// <summary>Takes the Shard's own out of somebody's arms and bags.</summary>
    private void SetDown(EntityUid whole)
    {
        var all = EntityQueryEnumerator<MobStateComponent>();
        while (all.MoveNext(out var one, out _))
        {
            if (!StaysHere(one) || !_transform.ContainsEntity(whole, one))
                continue;

            if (CompOrNull<BeingCarriedComponent>(one)?.Carrier is { } carrier)
                _carrying.DropCarried(carrier, one);
            else
                _containers.TryRemoveFromContainer(one, true);
        }
    }

    /// <summary>Unbuckles somebody, and has whoever carries or pulls them and what they pull let go. Before they are put elsewhere.</summary>
    public void Loose(EntityUid mob)
    {
        if (CompOrNull<BeingCarriedComponent>(mob)?.Carrier is { } carrier)
            _carrying.DropCarried(carrier, mob);

        _buckle.TryUnbuckle(mob, null, popup: false);
        LetGo(mob);
    }

    private void LetGo(EntityUid uid)
    {
        if (TryComp<PullableComponent>(uid, out var pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(uid, pullable);
        if (TryComp<PullerComponent>(uid, out var puller) && puller.Pulling is { } pulled && TryComp<PullableComponent>(pulled, out var theirs))
            _pulling.TryStopPull(pulled, theirs);
    }

    /// <summary>Where it leads: a place to wake on its own station, or on any other if that isn't there.</summary>
    private EntityCoordinates? Leads(Entity<WGTornDoorwayComponent> door) => Harbour(door.Comp.Leads);

    private EntityCoordinates? Harbour(string station)
    {
        var first = new List<EntityCoordinates>();
        var any = new List<EntityCoordinates>();
        var spawns = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        while (spawns.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid is not { } grid || !HasComp<BecomesStationComponent>(grid) || _world.OnWorld(xform.MapUid))
                continue;

            (Name(grid).StartsWith(station, StringComparison.OrdinalIgnoreCase) ? first : any).Add(xform.Coordinates);
        }

        return first.Count > 0 ? _random.Pick(first) : any.Count > 0 ? _random.Pick(any) : null;
    }
}
