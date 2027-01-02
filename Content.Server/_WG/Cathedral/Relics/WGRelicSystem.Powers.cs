using System.Linq;
using Content.Server._WG.Cathedral.Hounds;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Numob;
using Content.Server.Storage.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Lock;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Pointing;
using Content.Shared.Popups;
using Content.Shared.Station.Components;
using Content.Shared.Tag;
using Content.Shared.Timing;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Relics;

/// <summary>The tongue, the whistle, the ring and the hand: what is done with one by striking, blowing, carrying or pointing it.</summary>
public sealed partial class WGRelicSystem
{
    /// <summary>Tiles from the Tongue within which doors open, whoever belongs to the Shard stops, and the garrison's count of it.</summary>
    private const float Opens = 10f, Stops = 20f, Tolls = 15f;

    /// <summary>Tiles from the Whistle to the beasts that heed it, and what hurt it takes to get a sound out of it.</summary>
    private const float Heeds = 15f, Hurt = 10f;

    /// <summary>Tiles from the Ring within which no lock holds.</summary>
    private const float Unlocks = 4f;

    /// <summary>Tiles round the Hand's target in which others stop too, and how much a place it points at counts for the garrison.</summary>
    private const float Beckoned = 5f, Sends = 25f;

    /// <summary>The Shard's bell as it answers its tongue from wherever it is.</summary>
    private static readonly SoundSpecifier Bell = new SoundPathSpecifier("/Audio/_WG/Cathedral/Shard/toll.ogg",
        AudioParams.Default.WithVolume(-10f).WithMaxDistance(40f).WithReferenceDistance(15f));

    private static readonly TimeSpan Answers = TimeSpan.FromSeconds(1.8);

    private static readonly TimeSpan Holds = TimeSpan.FromSeconds(4), HandHolds = TimeSpan.FromSeconds(20), Heeded = TimeSpan.FromSeconds(30),
        RingEvery = TimeSpan.FromSeconds(0.5);

    private static readonly ProtoId<TagPrototype> HighSec = "HighSecDoor";

    /// <summary>The access of an armoury, which no relic opens, and of a cell, which the Ring does.</summary>
    private static readonly ProtoId<AccessLevelPrototype>[] Armouries = { "Armory", "TsfmcArmory" }, Brigs = { "Brig" };

    /// <summary>What counts as a beast.</summary>
    private static readonly ProtoId<NpcFactionPrototype>[] Beasts = { "SimpleHostile", "SimpleNeutral", "PetsNT", "Mouse", "Passive", "Xeno", "Dragon" };

    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobAggroSystem _aggro = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private SharedCuffableSystem _cuffs = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private UseDelaySystem _delay = default!;

    private readonly HashSet<EntityUid> _near = new();
    private TimeSpan _nextRing;

    /// <summary>The Tongue that was struck away from the Shard, and when it is answered.</summary>
    private (EntityUid Tongue, TimeSpan At)? _struck;

    private void InitializePowers()
    {
        SubscribeLocalEvent<WGRelicComponent, UseInHandEvent>(OnUsed);
        SubscribeLocalEvent<WGRelicComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<ActorComponent, AfterPointedAtEvent>(OnPointed);
        SubscribeLocalEvent<WGUnlockedByRingComponent, ComponentShutdown>(OnLocked);
    }

    private void OnUsed(Entity<WGRelicComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = ent.Comp.Kind switch
        {
            WGRelicKind.Tongue => Strike(ent),
            WGRelicKind.Whistle => Blow(ent, args.User),
            _ => false,
        };
    }

    private void OnAfterInteract(Entity<WGRelicComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;

        args.Handled = ent.Comp.Kind switch
        {
            WGRelicKind.Ring => args.Target is { } cuffed && Loose(ent, args.User, cuffed),
            WGRelicKind.Shroud => args.Target is { } body && StartLaying(ent, args.User, body),
            WGRelicKind.Nail => StartDriving(ent, args.User, args.ClickLocation),
            _ => false,
        };
    }

    /// <summary>Adds whatever is near something to <see cref="_near"/>.</summary>
    private void Near(EntityUid uid, float range)
    {
        var at = _transform.GetMapCoordinates(uid);
        if (at.MapId != MapId.Nullspace)
            _lookup.GetEntitiesInRange(at.MapId, at.Position, range, _near);
    }

    /// <summary>The Tongue is struck: doors open, and on the Shard whoever belongs there stands as they do on the stroke.</summary>
    private bool Strike(Entity<WGRelicComponent> ent)
    {
        var at = Transform(ent).Coordinates;
        _audio.PlayPvs(ent.Comp.Sound, ent);
        _near.Clear();
        Near(ent, Opens);
        foreach (var uid in _near)
        {
            if (HasComp<AirlockComponent>(uid) && TryComp<DoorComponent>(uid, out var door) && door.State == DoorState.Closed
                && CompOrNull<DoorBoltComponent>(uid)?.BoltsDown != true && Yields(uid))
                _doors.TryOpen(uid, door, quiet: true);
        }

        if (!TryComp<WGCathedralLayerComponent>(Transform(ent).MapUid, out var layer))
        {
            if (_world.TryGetWorld(out var world) && world.Value.Comp.Phase == WGCathedralPhase.Up)
                _struck = (ent, _timing.CurTime + Answers);
            return true;
        }

        var place = _transform.GetWorldPosition(ent);
        _stroke.Hold(Transform(ent).MapUid!.Value, place, Stops, Holds);
        if (layer.Ground)
            _garrison.Noise(place, Tolls);
        return true;
    }

    /// <summary>While the Shard is up its bell answers the Tongue, however far off it is.</summary>
    private void Answer(TimeSpan now)
    {
        if (_struck is not { } struck || now < struck.At)
            return;

        _struck = null;
        if (!TerminatingOrDeleted(struck.Tongue))
            _audio.PlayPvs(Bell, struck.Tongue);
    }

    /// <summary>Whether a relic opens a door. Never armouries or high security; on a station only public doors and <paramref name="also"/>.</summary>
    private bool Yields(EntityUid door, ProtoId<AccessLevelPrototype>[]? also = null)
    {
        if (_tags.HasTag(door, HighSec))
            return false;

        // What a door asks for is written in its electronics, not on the door.
        if (!_access.GetMainAccessReader(door, out var reader) || reader.Value.Comp.AccessLists is not { Count: > 0 } asks)
            return true;

        if (asks.Any(list => list.Overlaps(Armouries)))
            return false;

        var grid = Transform(door).GridUid;
        return !HasComp<StationMemberComponent>(grid) || HasComp<ShuttleDeedComponent>(grid) || also != null && asks.Any(list => list.Overlaps(also));
    }

    /// <summary>The Whistle only sounds for somebody who is hurt. For a while no beast that heard it does them any harm.</summary>
    private bool Blow(Entity<WGRelicComponent> ent, EntityUid user)
    {
        if (!TryComp<DamageableComponent>(user, out var damage) || damage.TotalDamage.Float() < Hurt)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-relic-whistle-dumb"), user, user);
            return false;
        }

        _audio.PlayPvs(ent.Comp.Sound, ent);
        var whistled = EnsureComp<WGWhistledComponent>(user);
        whistled.Until = _timing.CurTime + Heeded;
        _near.Clear();
        Near(user, Heeds);
        foreach (var uid in _near)
        {
            if (uid == user || HasComp<ActorComponent>(uid) || HasComp<HumanoidAppearanceComponent>(uid) || !TryComp<NpcFactionMemberComponent>(uid, out var member)
                || !HasComp<WGHoundComponent>(uid) && !_factions.IsMemberOfAny((uid, member), Beasts) || _factions.IsIgnored(uid, user))
                continue;

            _aggro.Forgive(uid, user);
            _factions.IgnoreEntity(uid, user);
            whistled.Beasts.Add(uid);
        }

        return true;
    }

    private void UpdateWhistled(TimeSpan now)
    {
        var all = EntityQueryEnumerator<WGWhistledComponent>();
        while (all.MoveNext(out var uid, out var whistled))
        {
            if (now < whistled.Until)
                continue;

            foreach (var beast in whistled.Beasts)
            {
                if (!TerminatingOrDeleted(beast))
                    _factions.WGStopIgnoring(beast, uid);
            }

            RemCompDeferred<WGWhistledComponent>(uid);
        }
    }

    /// <summary>The Ring takes any cuffs off somebody at a touch.</summary>
    private bool Loose(Entity<WGRelicComponent> ent, EntityUid user, EntityUid target)
    {
        if (!TryComp<CuffableComponent>(target, out var cuffable) || cuffable.CuffedHandCount == 0)
            return false;

        _audio.PlayPvs(ent.Comp.Sound, ent);
        foreach (var cuffs in _cuffs.GetAllCuffs(cuffable).ToArray())
        {
            _cuffs.Uncuff(target, user, cuffs, cuffable);
        }

        return true;
    }

    /// <summary>No lock holds near the Ring, for whoever has it and for anybody else.</summary>
    private void Ring(TimeSpan now)
    {
        if (now < _nextRing)
            return;

        _nextRing = now + RingEvery;
        _near.Clear();
        foreach (var (uid, relic) in All())
        {
            if (relic.Kind == WGRelicKind.Ring)
                Near(uid, Unlocks);
        }

        var open = EntityQueryEnumerator<WGUnlockedByRingComponent>();
        while (open.MoveNext(out var uid, out _))
        {
            if (!_near.Contains(uid))
                RemCompDeferred<WGUnlockedByRingComponent>(uid);
        }

        foreach (var uid in _near)
        {
            // Doors, lockers and crates. A cyborg and a warhead have locks too.
            if (!HasComp<DoorComponent>(uid) && !(HasComp<LockComponent>(uid) && HasComp<EntityStorageComponent>(uid))
                || !TryComp<AccessReaderComponent>(uid, out var access) || !access.Enabled || !Yields(uid, Brigs))
                continue;

            access.Enabled = false;
            Dirty(uid, access);
            EnsureComp<WGUnlockedByRingComponent>(uid);
        }
    }

    private void OnLocked(Entity<WGUnlockedByRingComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent) || !TryComp<AccessReaderComponent>(ent, out var access))
            return;

        access.Enabled = true;
        Dirty(ent, access);
    }

    /// <summary>Pointing with the Hand: people of the Shard stop, but for a beadle in a fight, and idle squads search the place pointed at.</summary>
    private void OnPointed(Entity<ActorComponent> ent, ref AfterPointedAtEvent args)
    {
        if (Held(ent, WGRelicKind.Hand) is not { } hand || !TryComp<WGCathedralLayerComponent>(Transform(ent).MapUid, out var layer)
            || Transform(args.Pointed).MapUid != Transform(ent).MapUid || !TryComp<UseDelayComponent>(hand, out var delay) || !_delay.TryResetDelay((hand.Owner, delay), true))
            return;

        _audio.PlayPvs(hand.Comp.Sound, hand);
        var at = _transform.GetWorldPosition(args.Pointed);
        if (HasComp<WGPilgrimComponent>(args.Pointed) && !HasComp<ActorComponent>(args.Pointed))
            _stroke.Hold(Transform(ent).MapUid!.Value, at, Beckoned, HandHolds, fighters: false);
        else if (layer.Ground)
            _garrison.Noise(at, Sends);
    }

    /// <summary>On the stroke whoever carries the Hand opens theirs, and lets go of all they hold but it.</summary>
    private void Open(EntityUid hand)
    {
        if (Holder(hand) is not { } holder || _hands.EnumerateHeld(holder).All(held => held != hand))
            return;

        foreach (var held in _hands.EnumerateHeld(holder).ToArray())
        {
            if (held != hand && _hands.TryDrop(holder, held, checkActionBlocker: false))
                _popup.PopupEntity(Loc.GetString("wg-cathedral-relic-hand-opens"), holder, holder, PopupType.Small);
        }
    }
}
