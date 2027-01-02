using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server._Mono.Radar;
using Content.Server._NF.Bank;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.BankLedger;
using Content.Server._WG.Contracts;
using Content.Server._WG.DroneFlight;
using Content.Server._WG.Newbie;
using Content.Server._WG.ShipAdmin;
using Content.Server._WG.VgContracts;
using Content.Server.Administration.Logs;
using Content.Server.CrewManifest;
using Content.Server.GameTicking;
using Content.Server.Radio.EntitySystems;
using Content.Server.Shuttles.Systems;
using Content.Shared._Mono.Detection;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Newbie;
using Content.Shared._WG.SearchDrone;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Access.Components;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.SearchDrone;

/// <summary>
/// The Viper Group's search drones. A Viper buys one at a console, already set to a ship or a person, and launches it in
/// open space. It flies between random spots, scans the ships it senses and reports where it saw its target. The drones,
/// their toggles and the sightings belong to the Group, so every console shows the same ones. How a drone gets about is up to
/// <see cref="WGDroneFlightSystem"/>.
/// </summary>
public sealed partial class WGSearchDroneSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private BankSystem _bank = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private CryoSleepSystem _cryo = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private DetectionSystem _detection = default!;
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private WGDroneFlightSystem _flight = default!;
    [Dependency] private WGContractSystem _holders = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private WGBankLedgerSystem _ledger = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private CrewManifestSystem _manifest = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private WGNewbieTagSystem _newbie = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private WGShipAdminSystem _ships = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private VehicleInteriorSystem _vehicles = default!;
    [Dependency] private ViewSubscriberSystem _views = default!;
    [Dependency] private WGVgContractSystem _vipers = default!;

    /// <summary>How many drones the Group may own at once, launched or not.</summary>
    public const int MaxDrones = 4;

    /// <summary>How many sightings the consoles keep.</summary>
    public const int MaxSightings = 20;

    /// <summary>How far out a drone that stays central goes.</summary>
    public const float CentralRange = 25000f;

    /// <summary>The radius of a drone as it is delivered.</summary>
    private const float PackedRadius = 0.4f;

    /// <summary>How far inside its scanning range a drone comes, so a drifting ship doesn't slip out of it.</summary>
    private const float ScanSlack = 20f;

    private static readonly TimeSpan SenseStep = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RepairStep = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Marks a ship scanned without the target aboard. It is left alone for good, unless the person looked for boards it.
    /// </summary>
    private static readonly TimeSpan WrongShip = TimeSpan.MaxValue;

    /// <summary>How often an open console hears of new targets.</summary>
    private static readonly TimeSpan TargetStep = TimeSpan.FromSeconds(10);

    /// <summary>The least time between two requests of one kind from one viewer, and between two toggles.</summary>
    private static readonly TimeSpan RequestGap = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan ToggleGap = TimeSpan.FromSeconds(0.1);

    /// <summary>The same for turning the camera on from another map, as every ship on the drone's map is then sent anew.</summary>
    private static readonly TimeSpan FarCameraGap = TimeSpan.FromSeconds(5);

    /// <summary>The tiles round a console a drone may be delivered to, nearest first.</summary>
    private static readonly Vector2i[] Beside =
    {
        new(0, -1), new(1, 0), new(-1, 0), new(0, 1), new(1, -1), new(-1, -1), new(1, 1), new(-1, 1),
    };

    private readonly List<Drone> _drones = new();
    private readonly List<(int Drone, WGSearchDroneSighting Sighting)> _sightings = new();
    private int _nextId = 1;

    /// <summary>Who has a drone's camera on, at which console.</summary>
    private readonly Dictionary<EntityUid, (EntityUid Console, ICommonSession Session, EntityUid Drone)> _watchers = new();

    private readonly Dictionary<(EntityUid User, Type Kind), TimeSpan> _requests = new();
    private TimeSpan _nextRepair;
    private TimeSpan _nextTargets;

    /// <summary>A ship or a person a drone can be set to find, and whether the sector map shows it already.</summary>
    private sealed record Known(string Name, EntityUid Uid, bool Lit);

    /// <summary>One drone the Group owns, from the counter until it is destroyed.</summary>
    private sealed class Drone
    {
        public int Id;
        public EntProtoId Packed;

        /// <summary>The packed drone, then the flying one.</summary>
        public EntityUid Entity;
        public bool Launched;
        public WGSearchDroneOptions Options;

        /// <summary>The ship it looks for, or the body of the person.</summary>
        public EntityUid Wanted;
        public string Target = string.Empty;
        public bool Person;

        /// <summary>When it next looks for a ship.</summary>
        public TimeSpan NextSense;

        /// <summary>The ship it is after, how long it has scanned it, and when it gives up on reaching it.</summary>
        public EntityUid? Contact;
        public TimeSpan Scanned;
        public TimeSpan GiveUp;

        /// <summary>Set while it shadows its target.</summary>
        public TimeSpan? ShadowUntil;
        public TimeSpan NextReport;

        /// <summary>Ships it leaves alone, and until when.</summary>
        public readonly Dictionary<EntityUid, TimeSpan> Ignored = new();

        public bool Has(WGSearchDroneOptions option) => (Options & option) != 0;
    }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSearchDroneConsoleComponent, BoundUserInterfaceMessageAttempt>(OnMessageAttempt);
        SubscribeLocalEvent<WGSearchDroneConsoleComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<WGSearchDroneConsoleComponent, BoundUIClosedEvent>(OnClosed);
        SubscribeLocalEvent<WGSearchDroneConsoleComponent, WGSearchDroneRefreshMessage>(OnRefresh);
        SubscribeLocalEvent<WGSearchDroneConsoleComponent, WGSearchDroneBuyMessage>(OnBuy);
        SubscribeLocalEvent<WGSearchDroneConsoleComponent, WGSearchDroneOptionMessage>(OnOption);
        SubscribeLocalEvent<WGSearchDroneConsoleComponent, WGSearchDroneCameraMessage>(OnCamera);
        SubscribeLocalEvent<WGSearchDroneConsoleComponent, WGSearchDroneDestroyMessage>(OnDestroy);
        SubscribeLocalEvent<WGSearchDronePackedComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<WGSearchDronePackedComponent, EntityTerminatingEvent>(OnPackedGone);
        SubscribeLocalEvent<WGSearchDroneComponent, EntityTerminatingEvent>(OnFlyingGone);
        SubscribeLocalEvent<WGSearchDroneComponent, WGDroneStepEvent>(OnStep);
        SubscribeLocalEvent<WGSearchDroneComponent, WGDroneIdleEvent>(OnIdle);
        SubscribeLocalEvent<WGSearchDroneComponent, WGDroneDrivenOffEvent>(OnDrivenOff);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
    }

    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        _drones.Clear();
        _sightings.Clear();
        _requests.Clear();
        _watchers.Clear();
        _nextId = 1;
        _nextRepair = _nextTargets = TimeSpan.Zero;
    }

    // The console: who may use it, what it shows, buying, the toggles and destroying.

    /// <summary>Lets only Vipers' messages through to the console, so nothing below has to ask who sent one.</summary>
    private void OnMessageAttempt(Entity<WGSearchDroneConsoleComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey is WGSearchDroneUiKey.Key && !_vipers.IsViper(args.Actor))
            args.Cancel();
    }

    private void OnOpened(Entity<WGSearchDroneConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey is WGSearchDroneUiKey.Key)
            Send(ent, args.Actor, TooSoon(args.Actor, typeof(BoundUIOpenedEvent), ToggleGap) ? null : Ships());
    }

    /// <summary>The window asks once it is open, in case what was sent as it opened came before it.</summary>
    private void OnRefresh(Entity<WGSearchDroneConsoleComponent> ent, ref WGSearchDroneRefreshMessage args)
    {
        if (!TooSoon(args.Actor, args.GetType(), RequestGap))
            Send(ent, args.Actor, Ships());
    }

    private void OnBuy(Entity<WGSearchDroneConsoleComponent> ent, ref WGSearchDroneBuyMessage args)
    {
        if (TooSoon(args.Actor, args.GetType(), RequestGap))
            return;

        if (Buy(ent, args.Actor, args.Drone, args.Target, args.Person) is { } refusal)
            _popup.PopupEntity(refusal, ent, args.Actor);

        PushAll();
    }

    /// <summary>Whether a viewer sent a request of the same kind only a moment ago. A double click buys one drone.</summary>
    private bool TooSoon(EntityUid user, Type kind, TimeSpan gap)
    {
        var now = _timing.CurTime;
        if (_requests.TryGetValue((user, kind), out var last) && now < last + gap)
            return true;

        _requests[(user, kind)] = now;
        return false;
    }

    /// <summary>
    /// Sells someone a drone set to a target and puts it beside the console. Returns why it was refused, or null. No
    /// money is taken for a refusal.
    /// </summary>
    public string? Buy(Entity<WGSearchDroneConsoleComponent> console, EntityUid user, EntProtoId packed, string target, bool person)
    {
        if (!console.Comp.Drones.Contains(packed) || !TryGoods(packed, out var goods))
            return Loc.GetString("wg-search-drone-error-unavailable");

        if (_drones.Count >= MaxDrones)
            return Loc.GetString("wg-search-drone-error-full", ("max", MaxDrones));

        var known = person ? People(user) : Ships();
        if (string.IsNullOrEmpty(target) || !known.TryGetValue(target, out var found) || found == null)
            return Loc.GetString("wg-search-drone-error-no-target");

        if (FreeTile(console) is not { } spot)
            return Loc.GetString("wg-search-drone-error-no-room");

        var name = _proto.Index(packed).Name;
        using (_ledger.Reason(WGBankLedgerKind.Purchase, name))
        {
            if (!_bank.TryBankWithdraw(user, goods.Price))
                return Loc.GetString("wg-search-drone-error-no-funds");
        }

        var drone = new Drone
        {
            Id = _nextId++,
            Packed = packed,
            Entity = SpawnAtPosition(packed, spot),
            Wanted = found.Uid,
            Target = found.Name,
            Person = person,
        };
        _drones.Add(drone);
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(user):player} bought {ToPrettyString(drone.Entity)} for {goods.Price} to find {ToPrettyString(found.Uid):target}");
        return null;
    }

    private bool TryGoods(EntProtoId packed, [NotNullWhen(true)] out WGSearchDronePackedComponent? goods)
    {
        return _proto.Index(packed).TryComp(out goods, Factory);
    }

    /// <summary>A clear tile beside the console, within its reach, where nobody stands.</summary>
    private EntityCoordinates? FreeTile(EntityUid console)
    {
        var xform = Transform(console);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map))
            return null;

        var at = _map.TileIndicesFor(grid, map, xform.Coordinates);
        foreach (var offset in Beside)
        {
            if (!_map.TryGetTileRef(grid, map, at + offset, out var tile) || _turf.IsSpace(tile)
                || _turf.IsTileBlocked(tile, CollisionGroup.MobMask))
                continue;

            var spot = _map.GridTileToLocal(grid, map, at + offset);
            if (_interaction.InRangeUnobstructed(console, spot)
                && _lookup.GetEntitiesInRange<MobStateComponent>(spot, PackedRadius, LookupFlags.Uncontained).Count == 0)
                return spot;
        }

        return null;
    }

    private void OnOption(Entity<WGSearchDroneConsoleComponent> ent, ref WGSearchDroneOptionMessage args)
    {
        if (TooSoon(args.Actor, args.GetType(), ToggleGap))
        {
            // So the window shows the toggle as it still is.
            Send(ent, args.Actor, null);
            return;
        }

        if (!SetOption(args.Id, args.Option, args.On))
            return;

        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(args.Actor):player} set {args.Option} to {args.On} on {ToPrettyString(EntityOf(args.Id))}");
    }

    /// <summary>Turns one toggle of a drone on or off. False when the drone is gone, or was set that way already.</summary>
    public bool SetOption(int id, WGSearchDroneOptions option, bool on)
    {
        if (option == WGSearchDroneOptions.None || !Enum.IsDefined(option) || _drones.Find(d => d.Id == id) is not { } drone
            || drone.Has(option) == on)
            return false;

        drone.Options = on ? drone.Options | option : drone.Options & ~option;

        switch (option)
        {
            // It heads for a new spot, since the old one may lie outside the middle.
            case WGSearchDroneOptions.StayCentral
                when drone.Contact == null && TryComp<WGDroneFlightComponent>(drone.Entity, out var flight) && !flight.Fleeing:
                Apply(drone);
                _flight.Wander((drone.Entity, flight));
                break;
            // It ends its shadowing with the next step.
            case WGSearchDroneOptions.Shadow when !on && drone.ShadowUntil != null:
                drone.ShadowUntil = _timing.CurTime;
                break;
            // A drone that stops loses what it was after.
            case WGSearchDroneOptions.Pause when TryComp<WGSearchDroneComponent>(drone.Entity, out var comp):
                if (drone.ShadowUntil != null)
                    Leave(drone, comp);
                drone.Contact = null;
                _flight.SetActive(drone.Entity, !on);
                break;
        }

        Apply(drone);
        PushAll();
        return true;
    }

    // The camera. It is on only for a viewer who has the console open, since the server sends them all that is near the drone.

    private void OnCamera(Entity<WGSearchDroneConsoleComponent> ent, ref WGSearchDroneCameraMessage args)
    {
        var id = args.Id;
        var on = _watchers.TryGetValue(args.Actor, out var watcher) && _drones.Exists(d => d.Entity == watcher.Drone);
        var far = !on && _drones.Find(d => d.Id == id) is { } drone && Transform(drone.Entity).MapID != Transform(args.Actor).MapID;
        if (TooSoon(args.Actor, args.GetType(), far ? FarCameraGap : ToggleGap))
        {
            // So the window shows whether it is on.
            Send(ent, args.Actor, null);
            return;
        }

        Watch(ent, args.Actor, id);

        // It may have been on at another console, whose window is told too.
        PushAll();
    }

    /// <summary>Turns a drone's camera on for a viewer, in place of the one they had on. Only a drone in flight has a view.</summary>
    private void Watch(EntityUid console, EntityUid viewer, int? id)
    {
        StopWatching(viewer);
        if (_drones.Find(d => d.Id == id) is not { Launched: true } drone || !TryComp<ActorComponent>(viewer, out var actor))
            return;

        _views.AddViewSubscriber(drone.Entity, actor.PlayerSession);
        _watchers[viewer] = (console, actor.PlayerSession, drone.Entity);
    }

    private void StopWatching(EntityUid viewer)
    {
        if (_watchers.Remove(viewer, out var watcher))
            _views.RemoveViewSubscriber(watcher.Drone, watcher.Session);
    }

    private void OnClosed(Entity<WGSearchDroneConsoleComponent> ent, ref BoundUIClosedEvent args)
    {
        if (args.UiKey is WGSearchDroneUiKey.Key && _watchers.TryGetValue(args.Actor, out var watcher) && watcher.Console == ent.Owner)
            StopWatching(args.Actor);
    }

    /// <summary>Turns the camera off for those no longer at the console. One who left their body still has it open.</summary>
    private void DropAbsentWatchers()
    {
        foreach (var (viewer, watcher) in _watchers.ToArray())
        {
            if (watcher.Session.AttachedEntity != viewer || !_ui.IsUiOpen(watcher.Console, WGSearchDroneUiKey.Key, viewer))
                StopWatching(viewer);
        }
    }

    /// <summary>The drone whose camera a viewer has on at a console.</summary>
    private NetEntity? Watched(EntityUid console, EntityUid viewer)
    {
        return _watchers.TryGetValue(viewer, out var watcher) && watcher.Console == console && _drones.Exists(d => d.Entity == watcher.Drone)
            ? GetNetEntity(watcher.Drone)
            : null;
    }

    private void OnDestroy(Entity<WGSearchDroneConsoleComponent> ent, ref WGSearchDroneDestroyMessage args)
    {
        var id = args.Id;
        if (_drones.Find(d => d.Id == id) is not { } drone)
            return;

        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(args.Actor):player} destroyed {ToPrettyString(drone.Entity)}, set to find {drone.Target}");
        Destroy(drone);
    }

    /// <summary>Ends a drone wherever it is and frees its place.</summary>
    private void Destroy(Drone drone)
    {
        _drones.Remove(drone);
        QueueDel(drone.Entity);
        PushAll();
    }

    private void OnPackedGone(Entity<WGSearchDronePackedComponent> ent, ref EntityTerminatingEvent args) => OnGone(ent);

    private void OnFlyingGone(Entity<WGSearchDroneComponent> ent, ref EntityTerminatingEvent args) => OnGone(ent);

    /// <summary>
    /// A drone shot down, broken or otherwise lost frees its place too. One lost in flight leaves word of where it was.
    /// </summary>
    private void OnGone(EntityUid uid)
    {
        if (DroneOf(uid) is not { } drone)
            return;

        _drones.Remove(drone);
        var name = _proto.Index(drone.Packed).Name;
        var target = TargetName(drone);
        if (drone.Launched)
        {
            var place = _transform.GetWorldPosition(uid).Rounded();
            Keep(drone, new WGSearchDroneSighting(_ticker.RoundDuration(), drone.Packed, target, null, place, true));
            Call(drone, Loc.GetString("wg-search-drone-lost-at", ("drone", name), ("target", target), ("x", (int) place.X), ("y", (int) place.Y)));
        }
        else
        {
            Call(drone, Loc.GetString("wg-search-drone-lost", ("drone", name), ("target", target)));
        }

        PushAll();
    }

    /// <summary>Brings every open console up to date, with the list of targets too if asked.</summary>
    private void PushAll(bool targets = false)
    {
        // Listed once for all viewers, and only if there are any.
        Dictionary<string, Known?>? ships = null;
        var consoles = EntityQueryEnumerator<WGSearchDroneConsoleComponent>();
        while (consoles.MoveNext(out var uid, out var console))
        {
            foreach (var actor in _ui.GetActors(uid, WGSearchDroneUiKey.Key).ToList())
            {
                Send((uid, console), actor, targets ? ships ??= Ships() : null);
            }
        }
    }

    /// <summary>Shows a viewer the console as it is now, with the list of targets if it is given the ships for it.</summary>
    private void Send(Entity<WGSearchDroneConsoleComponent> ent, EntityUid user, Dictionary<string, Known?>? ships)
    {
        if (ships != null)
            _ui.ServerSendUiMessage(ent.Owner, WGSearchDroneUiKey.Key, new WGSearchDroneTargetsMessage(Targets(user, ships)), user);

        int? balance = _bank.TryGetBalance(user, out var funds) ? funds : null;
        _ui.ServerSendUiMessage(ent.Owner, WGSearchDroneUiKey.Key,
            new WGSearchDroneStateMessage(Offers(ent), Rows(), Sightings(), MaxDrones, balance, Watched(ent, user)), user);
    }

    /// <summary>What a console sells, with the numbers that set the drones apart.</summary>
    public List<WGSearchDroneOffer> Offers(WGSearchDroneConsoleComponent console)
    {
        var offers = new List<WGSearchDroneOffer>();
        foreach (var packed in console.Drones)
        {
            if (!TryGoods(packed, out var goods))
                continue;

            var flying = _proto.Index(goods.Flying);
            if (!flying.TryComp<WGDroneFlightComponent>(out var flight, Factory))
                continue;

            // It senses as well as a ship does if its prototype sets nothing.
            var sensors = flying.TryComp<DetectionRangeMultiplierComponent>(out var range, Factory) ? range.InfraredMultiplier : 1f;
            offers.Add(new WGSearchDroneOffer(packed, goods.Price, flight.Speed, sensors));
        }

        return offers;
    }

    /// <summary>Every drone the Group owns, oldest first.</summary>
    public List<WGSearchDroneRow> Rows()
    {
        return _drones.ConvertAll(d => new WGSearchDroneRow(d.Id, d.Packed, TargetName(d), Status(d), d.Options,
            d.Launched ? GetNetEntity(d.Entity) : null));
    }

    /// <summary>The name a drone's target had when it was bought. A ship renamed since then shows its new name too.</summary>
    private string TargetName(Drone drone)
    {
        if (drone.Person || TerminatingOrDeleted(drone.Wanted) || Name(drone.Wanted) == drone.Target)
            return drone.Target;

        return Loc.GetString("wg-search-drone-renamed", ("old", drone.Target), ("new", Name(drone.Wanted)));
    }

    private WGSearchDroneStatus Status(Drone drone)
    {
        if (TerminatingOrDeleted(drone.Wanted) || drone.Person && _cryo.WgIsStored(drone.Wanted))
            return WGSearchDroneStatus.Gone;

        if (!drone.Launched)
            return WGSearchDroneStatus.Waiting;

        return drone.Has(WGSearchDroneOptions.Pause) ? WGSearchDroneStatus.Paused : WGSearchDroneStatus.Flying;
    }

    /// <summary>The latest sightings, newest first.</summary>
    public List<WGSearchDroneSighting> Sightings() => _sightings.ConvertAll(s => s.Sighting);

    /// <summary>The drone the Group owns that is a packed or a flying one, or null for one that is nobody's.</summary>
    private Drone? DroneOf(EntityUid uid) => _drones.Find(d => d.Entity == uid);

    /// <summary>The packed drone, or the flying one, behind a row.</summary>
    public EntityUid? EntityOf(int id) => _drones.Find(d => d.Id == id)?.Entity;

    // What a drone can be set to find. A name two targets share is left out, as in V.NET.

    /// <summary>Everything a viewer can set a drone to find, by name, for tests.</summary>
    public List<WGSearchDroneTarget> Targets(EntityUid viewer) => Targets(viewer, Ships());

    private List<WGSearchDroneTarget> Targets(EntityUid viewer, Dictionary<string, Known?> ships)
    {
        var targets = new List<WGSearchDroneTarget>();
        foreach (var (name, ship) in ships)
        {
            if (ship != null)
                targets.Add(new WGSearchDroneTarget(name, false, ship.Lit));
        }

        foreach (var (name, person) in People(viewer))
        {
            if (person != null)
                targets.Add(new WGSearchDroneTarget(name, true, false));
        }

        targets.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return targets;
    }

    /// <summary>Every ship players fly, by name, and whether the sector map shows it already.</summary>
    private Dictionary<string, Known?> Ships()
    {
        var ships = new Dictionary<string, Known?>(StringComparer.OrdinalIgnoreCase);
        foreach (var grid in _flight.Hulls())
        {
            if (!TerminatingOrDeleted(grid) && _flight.IsPlayerShip(grid) && !HasComp<WGNewbieShipComponent>(grid))
                Add(ships, Name(grid), grid, Lit(grid));
        }

        return ships;
    }

    /// <summary>
    /// Everyone on the crew manifest by name, which leaves out ghosts and those who have left the game. New players and
    /// the viewer are left out too. The name is the body's, since a role can have a name of its own.
    /// </summary>
    private Dictionary<string, Known?> People(EntityUid viewer)
    {
        var people = new Dictionary<string, Known?>(StringComparer.OrdinalIgnoreCase);
        if (!_cfg.GetCVar(CCVars.CrewManifestUnsecure) || _manifest.GetCrewManifest() is not { } manifest)
            return people;

        // The manifest reads a name off the ID card, which cuts a long one short.
        static string CardName(string name) => string.Concat(name.Trim().Take(IdCardConsoleComponent.MaxFullNameLength)).TrimEnd();
        var listed = manifest.Entries.Select(entry => CardName(entry.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var minds = EntityQueryEnumerator<MindComponent>();
        while (minds.MoveNext(out _, out var mind))
        {
            if (mind.UserId is not { } user || mind.OwnedEntity is not { } body || body == viewer
                || _holders.HolderOf(body) == null || !listed.Contains(CardName(Name(body))) || !_vipers.GoesBy(body, Name(body)) || IsNew(user))
                continue;

            Add(people, Name(body).Trim(), body, false);
        }

        return people;
    }

    /// <summary>Whether a player is new, or may be, since their playtime isn't known.</summary>
    private bool IsNew(NetUserId user)
    {
        return !_players.TryGetSessionById(user, out var session) || !_newbie.TryGetTagged(session, out var tagged) || tagged;
    }

    private static void Add(Dictionary<string, Known?> known, string name, EntityUid uid, bool lit)
    {
        if (!known.TryAdd(name, new Known(name, uid, lit)))
            known[name] = null;
    }

    private bool Dark(EntityUid grid) => Hides(grid, IFFFlags.HideLabel);

    /// <summary>Whether the sector map names a ship: nothing on it is hidden, and it is in the sector.</summary>
    private bool Lit(EntityUid grid)
    {
        return !Hides(grid, IFFFlags.HideLabel | IFFFlags.HideLabelAlways | IFFFlags.Hide)
            && HasComp<WGLatticeFieldComponent>(Transform(grid).MapUid);
    }

    private bool Hides(EntityUid grid, IFFFlags flags)
    {
        return TryComp<IFFComponent>(grid, out var iff) && (iff.Flags & flags) != 0;
    }

    // Launching.

    private void OnActivate(Entity<WGSearchDronePackedComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        args.Handled = true;
        if (Launch(ent, args.User) is { } refusal)
            _popup.PopupEntity(refusal, args.User, args.User);
    }

    /// <summary>Launches a packed drone from where it floats. Returns why it was refused, or null.</summary>
    public string? Launch(Entity<WGSearchDronePackedComponent> packed, EntityUid user)
    {
        if (!_vipers.IsViper(user))
            return Loc.GetString("wg-search-drone-error-not-viper");

        if (DroneOf(packed) is not { } drone)
            return Loc.GetString("wg-search-drone-error-not-set");

        var xform = Transform(packed);
        if (xform.GridUid != null || xform.MapUid is not { } map || xform.ParentUid != map || !HasComp<WGLatticeFieldComponent>(map))
            return Loc.GetString("wg-search-drone-error-not-space");

        var at = _transform.GetWorldPosition(xform);
        if (!_flight.InDissonance(map, at))
            return Loc.GetString("wg-search-drone-error-too-far");

        drone.Entity = SpawnAtPosition(packed.Comp.Flying, new EntityCoordinates(map, at));
        drone.Launched = true;
        QueueDel(packed);
        _flight.SetActive(drone.Entity, !drone.Has(WGSearchDroneOptions.Pause));
        Apply(drone);
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(user):player} launched {ToPrettyString(drone.Entity)} to find {ToPrettyString(drone.Wanted):target}");
        _popup.PopupEntity(Loc.GetString("wg-search-drone-launched", ("target", TargetName(drone))), user, user);
        PushAll();
        return null;
    }

    /// <summary>Puts the toggles into effect on a flying drone. Shadowing and fleeing put quiet flight on hold.</summary>
    private void Apply(Drone drone)
    {
        if (!TryComp<WGSearchDroneComponent>(drone.Entity, out var comp) || !TryComp<WGDroneFlightComponent>(drone.Entity, out var flight))
            return;

        var running = !drone.Has(WGSearchDroneOptions.Pause);
        _appearance.SetData(drone.Entity, WGSearchDroneVisuals.Running, running);
        _light.SetEnabled(drone.Entity, running);

        var quiet = drone.Has(WGSearchDroneOptions.QuietFlight) && drone.ShadowUntil == null;
        _flight.SetPace(drone.Entity, quiet ? 0.5f : 1f);
        _flight.SetWithin(drone.Entity, drone.Has(WGSearchDroneOptions.StayCentral) ? CentralRange : null);
        EnsureComp<RadarBlipComponent>(drone.Entity).MaxDistance = quiet && !flight.Fleeing ? comp.QuietRadarRange : comp.RadarRange;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now >= _nextTargets)
        {
            _nextTargets = now + TargetStep;
            PushAll(true);
        }

        if (now < _nextRepair)
            return;

        _nextRepair = now + RepairStep;
        DropAbsentWatchers();
        foreach (var drone in _drones)
        {
            Repair(drone.Entity);
        }
    }

    // The search. The flight says when there is something to decide, and is told to go after a ship or to wander on.

    private void OnStep(Entity<WGSearchDroneComponent> ent, ref WGDroneStepEvent args)
    {
        if (DroneOf(ent) is not { } drone || !TryComp<WGDroneFlightComponent>(ent, out var flight))
            return;

        if (drone.Contact != null && !Inspect(drone, ent, flight, args.Map, args.At))
        {
            if (!LetGo(drone, ent))
                return;

            Apply(drone);
            _flight.Wander((ent, flight));
        }

        var now = _timing.CurTime;
        if (drone.Contact == null && now >= drone.NextSense)
        {
            // Counted from when it was due, so it doesn't stretch to the next step.
            drone.NextSense = drone.NextSense + SenseStep > now ? drone.NextSense + SenseStep : now + SenseStep;
            Sense(drone, ent, flight, args.Map, args.At);
        }

        Apply(drone);
    }

    private void OnIdle(Entity<WGSearchDroneComponent> ent, ref WGDroneIdleEvent args)
    {
        if (DroneOf(ent) is not { } drone)
            return;

        _flight.Wander(ent.Owner);
        Apply(drone);
    }

    /// <summary>
    /// A shot ends its shadowing as running out of time does, but only breaks off a scan. A ship it hadn't scanned to the end
    /// isn't dealt with, so it may come back for it.
    /// </summary>
    private void OnDrivenOff(Entity<WGSearchDroneComponent> ent, ref WGDroneDrivenOffEvent args)
    {
        if (DroneOf(ent) is not { } drone || drone.ShadowUntil != null && !LetGo(drone, ent))
            return;

        drone.Contact = null;
        Apply(drone);
    }

    /// <summary>Mends a second's worth of a drone's damage, each kind in proportion.</summary>
    private void Repair(EntityUid uid)
    {
        if (!TryComp<WGSearchDroneComponent>(uid, out var comp) || !TryComp<DamageableComponent>(uid, out var damage)
            || damage.TotalDamage <= 0)
            return;

        _damageable.SetDamage(uid, damage, damage.Damage * MathF.Max(0f, 1f - comp.Repair / damage.TotalDamage.Float()));
    }

    /// <summary>Scans the ship the drone is after, or shadows it. False once it is done with the ship.</summary>
    private bool Inspect(Drone drone, WGSearchDroneComponent comp, WGDroneFlightComponent flight, EntityUid map, Vector2 at)
    {
        var ship = drone.Contact!.Value;
        if (!TryComp<MapGridComponent>(ship, out var grid) || Transform(ship).MapUid != map || !Searchable((ship, grid)))
            return false;

        var now = _timing.CurTime;
        var spot = _flight.Centre((ship, grid));
        var distance = (spot - at).Length();
        if (!_flight.InBounds(flight, map, spot))
            return false;

        if (drone.ShadowUntil is { } until)
        {
            // It reports only what it can still see.
            if (!Aboard(drone, ship) || distance > comp.NoticeRange)
                return false;

            if (now >= drone.NextReport)
            {
                drone.NextReport = now + comp.ShadowReport;
                Report(drone, (ship, grid));
            }

            return now < until;
        }

        // One that leads it out of Dissonance it only scans as far as it still can.
        if (flight.AtEdge)
            drone.GiveUp = TimeSpan.Zero;

        if (distance > comp.ScanRange)
            return now < drone.GiveUp;

        drone.Scanned += WGDroneFlightSystem.FlightStep;
        if (drone.Scanned < comp.ScanTime)
            return true;

        if (!Aboard(drone, ship))
        {
            drone.Ignored[ship] = WrongShip;
            return false;
        }

        // A find without shadowing is one that is over at once.
        Report(drone, (ship, grid));
        drone.ShadowUntil = drone.Has(WGSearchDroneOptions.Shadow) ? now + comp.ShadowTime : now;
        drone.NextReport = now + comp.ShadowReport;
        return now < drone.ShadowUntil;
    }

    /// <summary>Whether the target is the ship itself, or someone aboard it.</summary>
    private bool Aboard(Drone drone, EntityUid ship)
    {
        if (!drone.Person)
            return drone.Wanted == ship;

        // The cabin of a vehicle is a map of its own, so someone in one is where the vehicle stands.
        var body = _vehicles.TryGetVehicleFromInterior(drone.Wanted, out var vehicle) ? vehicle : drone.Wanted;
        return TryComp(body, out TransformComponent? xform) && xform.GridUid == ship;
    }

    /// <summary>Lets go of the ship a drone is done with. False if the drone retires with that.</summary>
    private bool LetGo(Drone drone, WGSearchDroneComponent comp)
    {
        var found = drone.ShadowUntil != null;
        Leave(drone, comp);
        if (!found || !drone.Has(WGSearchDroneOptions.RetireOnFind))
            return true;

        Destroy(drone);
        return false;
    }

    /// <summary>Leaves the ship a drone was after alone for a while, unless it is marked as the wrong one.</summary>
    private void Leave(Drone drone, WGSearchDroneComponent comp)
    {
        var now = _timing.CurTime;
        var ship = drone.Contact!.Value;
        if (drone.Ignored.GetValueOrDefault(ship) <= now)
            drone.Ignored[ship] = now + comp.IgnoreTime;
        drone.Contact = null;
        drone.ShadowUntil = null;
    }

    /// <summary>Goes after the nearest ship the drone can sense and has not dealt with yet.</summary>
    private void Sense(Drone drone, WGSearchDroneComponent comp, WGDroneFlightComponent flight, EntityUid map, Vector2 at)
    {
        var now = _timing.CurTime;
        var nearest = float.MaxValue;
        EntityUid? found = null;
        foreach (var ship in _flight.Ships)
        {
            if (!TryComp<MapGridComponent>(ship, out var grid) || Transform(ship).MapUid != map
                // The wrong ship is scanned once, and again only when the person has come aboard since.
                || drone.Ignored.TryGetValue(ship, out var until) && now < until && !(until == WrongShip && Aboard(drone, ship))
                // A ship that shows its IFF is known for what it is, so only a search for a person looks inside it.
                || !drone.Person && ship != drone.Wanted && !Dark(ship))
                continue;

            var spot = _flight.Centre((ship, grid));
            var distance = (spot - at).Length();
            if (distance >= nearest
                || distance > comp.NoticeRange && _detection.IsGridDetected((ship, grid), drone.Entity) == DetectionLevel.Undetected
                || !_flight.InBounds(flight, map, spot) || !Searchable((ship, grid)))
                continue;

            nearest = distance;
            found = ship;
        }

        if (found == null)
            return;

        drone.Contact = found;
        drone.Ignored.Remove(found.Value);
        drone.Scanned = TimeSpan.Zero;
        drone.GiveUp = now + comp.ChaseTime + _flight.FlightTime(flight, nearest);
        _flight.Follow((drone.Entity, flight), found.Value, comp.ScanRange - ScanSlack);
    }

    /// <summary>Whether a drone may look into a ship: not a new player's, not cloaked, and not at a station.</summary>
    private bool Searchable(Entity<MapGridComponent> ship)
    {
        return _flight.IsPlayerShip(ship) && !HasComp<WGNewbieShipComponent>(ship) && !Hides(ship, IFFFlags.Hide | IFFFlags.HideLabelAlways)
            && !DockedAtStation(ship) && !InsideStation(ship);
    }

    /// <summary>Whether a ship lies within a station's own bounds, as one in a drydock's berth does.</summary>
    private bool InsideStation(Entity<MapGridComponent> ship)
    {
        var centre = _flight.Centre(ship);
        var map = Transform(ship).MapID;
        foreach (var station in _flight.Stations)
        {
            if (!TerminatingOrDeleted(station) && Transform(station).MapID == map
                && station.Comp.LocalAABB.Contains(Vector2.Transform(centre, _transform.GetInvWorldMatrix(station))))
                return true;
        }

        return false;
    }

    /// <summary>Whether a ship is docked at a station, directly or through other ships.</summary>
    private bool DockedAtStation(EntityUid ship)
    {
        var seen = new HashSet<EntityUid> { ship };
        var open = new Queue<EntityUid>(seen);
        while (open.TryDequeue(out var grid))
        {
            if (_ships.IsPort(grid))
                return true;

            foreach (var dock in _docking.GetDocks(grid))
            {
                if (dock.Comp.DockedWith is { } other && Transform(other).GridUid is { } next && seen.Add(next))
                    open.Enqueue(next);
            }
        }

        return false;
    }

    /// <summary>
    /// Shows on the consoles where the target is, and calls it out if the drone is set to. A shadowing drone brings its last
    /// sighting up to date instead of adding another.
    /// </summary>
    private void Report(Drone drone, Entity<MapGridComponent> ship)
    {
        var place = _flight.Centre(ship).Rounded();
        var sighting = new WGSearchDroneSighting(_ticker.RoundDuration(), drone.Packed, TargetName(drone),
            drone.Person ? Name(ship) : null, place);

        if (drone.ShadowUntil != null && _sightings.FindIndex(s => s.Drone == drone.Id) is >= 0 and var last)
            _sightings.RemoveAt(last);

        Keep(drone, sighting);
        var text = Loc.GetString(sighting.Ship == null ? "wg-search-drone-found-ship" : "wg-search-drone-found-person",
            ("target", sighting.Target), ("ship", sighting.Ship ?? string.Empty), ("x", (int) place.X), ("y", (int) place.Y));
        Call(drone, text);

        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(drone.Entity)} found {ToPrettyString(drone.Wanted):target} at {place}");
        PushAll();
    }

    /// <summary>Puts a sighting at the top of the consoles' list, which holds only the latest.</summary>
    private void Keep(Drone drone, WGSearchDroneSighting sighting)
    {
        _sightings.Insert(0, (drone.Id, sighting));
        if (_sightings.Count > MaxSightings)
            _sightings.RemoveRange(MaxSightings, _sightings.Count - MaxSightings);
    }

    /// <summary>Says something on the Viper channel, if the drone is set to.</summary>
    private void Call(Drone drone, string text)
    {
        if (drone.Has(WGSearchDroneOptions.RadioCall))
            _radio.SendRadioMessage(drone.Entity, text, WGVgContractSystem.ViperChannel, drone.Entity);
    }
}
