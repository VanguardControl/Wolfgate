using System.Linq;
using Content.Server._WG.CodaSites;
using Content.Server._WG.Noise;
using Content.Server._WG.Psionics.Perception;
using Content.Server._WG.Psionics.Progression;
using Content.Server.Administration.Logs;
using Content.Server.Decals;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.JobCards;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Database;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Lab;

/// <summary>
/// The Esper lab's control console: doors, lights, the coil and the interference generators, the detector plates' log,
/// and three trials an Esper and an ordinary person can both sit. Reading and testing are open to anyone at the console;
/// what could hold somebody takes the console's access.
/// </summary>
public sealed partial class WGEsperLabControlSystem : EntitySystem
{
    [Dependency] private WGCodaGridSystem _grids = default!;
    [Dependency] private WGCoherencySystem _coherency = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MapSystem _map = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private PointLightSystem _lights = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TileSystem _turf = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGEsperInterferenceSystem _interference = default!;
    [Dependency] private WGEsperLabSystem _lab = default!;
    [Dependency] private WGJobCardSystem _cards = default!;
    [Dependency] private WGLivingFloorSystem _floor = default!;
    [Dependency] private WGNoiseSystem _noise = default!;
    [Dependency] private WGPsionicProgressionSystem _progression = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;

    private const float Tick = 0.25f;
    private const int LogLines = 40;
    private static readonly TimeSpan PrintDelay = TimeSpan.FromSeconds(3);

    private float _accumulator;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGEsperLabControlComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGEsperLabControlComponent, PowerChangedEvent>(OnPower);
        SubscribeLocalEvent<WGEsperLabControlComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<WGEsperLabControlComponent, BoundUIClosedEvent>(OnClosed);
        SubscribeLocalEvent<WGEsperLabControlComponent, WGEsperLabInterferenceMessage>(OnInterference);
        SubscribeLocalEvent<WGEsperLabControlComponent, WGEsperLabLightsMessage>(OnLights);
        SubscribeLocalEvent<WGEsperLabControlComponent, WGEsperLabDoorsMessage>(OnDoors);
        SubscribeLocalEvent<WGEsperLabControlComponent, WGEsperLabCoilMessage>(OnCoil);
        SubscribeLocalEvent<WGEsperLabControlComponent, WGEsperLabFloorMessage>(OnFloor);
        SubscribeLocalEvent<WGEsperLabControlComponent, WGEsperLabContainMessage>(OnContain);
        SubscribeLocalEvent<WGEsperLabControlComponent, WGEsperLabSubjectMessage>(OnSubject);
        SubscribeLocalEvent<WGEsperLabControlComponent, WGEsperLabTrialMessage>(OnTrial);
        SubscribeLocalEvent<WGEsperLabControlComponent, WGEsperLabPrintMessage>(OnPrint);
        SubscribeLocalEvent<WGEsperLabLampComponent, ComponentStartup>(OnLampStartup);
        SubscribeLocalEvent<WGPsionicPowerUsedEvent>(OnPowerUsed);
        InitializeRegister();
    }

    private void OnStartup(Entity<WGEsperLabControlComponent> ent, ref ComponentStartup args)
    {
        UpdateScreen(ent);
    }

    private void OnPower(Entity<WGEsperLabControlComponent> ent, ref PowerChangedEvent args)
    {
        UpdateScreen(ent);
    }

    private void OnOpened(Entity<WGEsperLabControlComponent> ent, ref BoundUIOpenedEvent args)
    {
        UpdateScreen(ent);
        UpdateUi(ent);
    }

    private void OnClosed(Entity<WGEsperLabControlComponent> ent, ref BoundUIClosedEvent args)
    {
        ent.Comp.Readers.Remove(args.Actor);
        UpdateScreen(ent);
    }

    private void UpdateScreen(Entity<WGEsperLabControlComponent> ent)
    {
        var screen = !_power.IsPowered(ent)
            ? WGEsperConsoleScreen.Dead
            : _ui.IsUiOpen(ent.Owner, WGEsperLabControlUiKey.Key)
                ? WGEsperConsoleScreen.InUse
                : WGEsperConsoleScreen.Idle;
        _appearance.SetData(ent, WGEsperLabControlVisuals.Screen, screen);
    }

    #region Machines

    /// <summary>Everything of one kind on the console's grid within its reach, top left first.</summary>
    private List<Entity<T>> Find<T>(Entity<WGEsperLabControlComponent> ent) where T : IComponent
    {
        var found = new List<Entity<T>>();
        var xform = Transform(ent);
        if (xform.GridUid is not { } grid)
            return found;

        var query = EntityQueryEnumerator<T, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var other))
        {
            if (other.GridUid == grid && Offset(ent, uid).Length() <= ent.Comp.Range)
                found.Add((uid, comp));
        }

        return found.OrderByDescending(f => MathF.Round(Offset(ent, f).Y)).ThenBy(f => Offset(ent, f).X).ToList();
    }

    /// <summary>Where something stands from the console, along the grid.</summary>
    private System.Numerics.Vector2 Offset(EntityUid console, EntityUid other)
    {
        var grid = Transform(console).GridUid ?? console;
        var into = _transform.GetInvWorldMatrix(grid);
        return System.Numerics.Vector2.Transform(_transform.GetWorldPosition(other), into)
               - System.Numerics.Vector2.Transform(_transform.GetWorldPosition(console), into);
    }

    /// <summary>The lab's coils: a calibration coil that draws power.</summary>
    private List<EntityUid> Coils(Entity<WGEsperLabControlComponent> ent)
    {
        return Find<WGMagneticSignatureComponent>(ent)
            .Where(c => HasComp<ApcPowerReceiverComponent>(c) && Transform(c).Anchored)
            .Select(c => c.Owner)
            .ToList();
    }

    /// <summary>Sets every generator in reach.</summary>
    public void SetInterference(Entity<WGEsperLabControlComponent> ent, WGEsperInterferenceLevel level, EntityUid? user = null)
    {
        ent.Comp.Interference = level;
        foreach (var generator in Find<WGEsperInterferenceComponent>(ent))
        {
            _interference.SetLevel(generator, level);
        }

        Note(ent, Loc.GetString("wg-esper-log-interference", ("level", Loc.GetString($"wg-esper-interference-name-{level.ToString().ToLowerInvariant()}"))));
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{Who(user)} set the interference of {ToPrettyString(ent)} to {level}");
    }

    public void SetLights(Entity<WGEsperLabControlComponent> ent, WGEsperLabLights lights)
    {
        ent.Comp.Lights = lights;
        foreach (var lamp in Find<WGEsperLabLampComponent>(ent))
        {
            Shine(lamp, lights);
        }
    }

    private void OnLampStartup(Entity<WGEsperLabLampComponent> ent, ref ComponentStartup args)
    {
        Shine(ent, WGEsperLabLights.Normal);
    }

    private void Shine(Entity<WGEsperLabLampComponent> ent, WGEsperLabLights lights)
    {
        var lamp = ent.Comp;
        _appearance.SetData(ent, WGEsperLabControlVisuals.Lights, lights);
        if (!TryComp<PointLightComponent>(ent, out var light))
            return;

        _lights.SetEnabled(ent, lights != WGEsperLabLights.Off, light);
        _lights.SetEnergy(ent, lights == WGEsperLabLights.Low ? lamp.LowEnergy : lamp.Energy, light);
        _lights.SetColor(ent, lights switch
        {
            WGEsperLabLights.Low => lamp.Low,
            WGEsperLabLights.Emergency => lamp.Emergency,
            _ => lamp.Normal,
        }, light);
    }

    /// <summary>Opens or shuts every lab door in reach.</summary>
    public void SetDoors(Entity<WGEsperLabControlComponent> ent, bool shut, EntityUid? user = null)
    {
        foreach (var door in Find<WGEsperLabDoorComponent>(ent))
        {
            if (!TryComp<DoorComponent>(door, out var comp))
                continue;

            if (shut)
                _doors.TryClose(door, comp);
            else
                _doors.TryOpen(door, comp);
        }

        Note(ent, Loc.GetString(shut ? "wg-esper-log-doors-shut" : "wg-esper-log-doors-open"));
        _adminLog.Add(LogType.WGPsionics, LogImpact.Low, $"{Who(user)} {(shut ? "shut" : "opened")} the lab doors from {ToPrettyString(ent)}");
    }

    public void SetCoil(Entity<WGEsperLabControlComponent> ent, bool on)
    {
        foreach (var coil in Coils(ent))
        {
            _power.SetPowerDisabled(coil, !on);
        }

        Note(ent, Loc.GetString(on ? "wg-esper-log-coil-on" : "wg-esper-log-coil-off"));
    }

    public void SetFloor(Entity<WGEsperLabControlComponent> ent, bool on)
    {
        ent.Comp.Floor = on;
        Note(ent, Loc.GetString(on ? "wg-esper-log-floor-on" : "wg-esper-log-floor-off"));
    }

    /// <summary>
    /// Containment: the doors shut, the lights go to emergency and every generator to Silence. Lifting it puts back what
    /// was there before.
    /// </summary>
    public void SetContained(Entity<WGEsperLabControlComponent> ent, bool contain, EntityUid? user = null)
    {
        if (contain == ent.Comp.Before.HasValue)
            return;

        if (contain)
        {
            var shut = Find<WGEsperLabDoorComponent>(ent).Any(Shut);
            ent.Comp.Before = (ent.Comp.Interference, ent.Comp.Lights, shut);
            EndTrial(ent, Loc.GetString("wg-esper-trial-stopped"));
            Note(ent, Loc.GetString("wg-esper-log-contained"));
            SetDoors(ent, true, user);
            SetLights(ent, WGEsperLabLights.Emergency);
            SetInterference(ent, WGEsperInterferenceLevel.Silence, user);
            _audio.PlayPvs(ent.Comp.ContainSound, ent);
            _popup.PopupEntity(Loc.GetString("wg-esper-contained-popup"), ent, PopupType.LargeCaution);
        }
        else if (ent.Comp.Before is { } before)
        {
            ent.Comp.Before = null;
            Note(ent, Loc.GetString("wg-esper-log-lifted"));
            SetInterference(ent, before.Interference, user);
            SetLights(ent, before.Lights);
            if (!before.Shut)
                SetDoors(ent, false, user);
        }

        _adminLog.Add(LogType.WGPsionics, LogImpact.High, $"{Who(user)} {(contain ? "started" : "lifted")} containment at {ToPrettyString(ent)}");
    }

    private bool Shut(Entity<WGEsperLabDoorComponent> door)
    {
        return TryComp<DoorComponent>(door, out var comp) && comp.State is DoorState.Closed or DoorState.Closing or DoorState.Welded;
    }

    private string Who(EntityUid? user)
    {
        return user is { } uid ? ToPrettyString(uid) : "The lab";
    }

    #endregion

    #region Test room

    /// <summary>
    /// Puts the console and its machines into a built test room (<see cref="WGEsperLabRoomKit"/>), powered, and with
    /// nothing at the console held back for ASF access.
    /// </summary>
    public List<EntityUid> Furnish(EntityUid grid)
    {
        var placed = new List<EntityUid>();
        foreach (var (prototype, x, y) in WGEsperLabRoomKit.Fixtures)
        {
            var uid = SpawnAttachedTo(prototype, new EntityCoordinates(grid, x + 0.5f, y + 0.5f));
            if (TryComp<ApcPowerReceiverComponent>(uid, out var receiver))
                _grids.Feed(uid, grid, receiver);
            if (HasComp<WGEsperLabControlComponent>(uid))
                RemComp<AccessReaderComponent>(uid);
            placed.Add(uid);
        }

        LiveIn(grid);
        return placed;
    }

    /// <summary>Gives whoever plays the Handler in a test room a Handler's ID card to wear. The card they came with goes in a hand.</summary>
    public void Badge(EntityUid mob)
    {
        if (_cards.HasCard(mob, "WGAsfHandler"))
            return;

        var pda = SpawnAtPosition("WGAsfHandlerPDA", Transform(mob).Coordinates);
        if (_inventory.TryUnequip(mob, "id", out var old, silent: true, force: true))
            _hands.PickupOrDrop(mob, old.Value);
        if (!_inventory.TryEquip(mob, pda, "id", silent: true))
            _hands.PickupOrDrop(mob, pda);
    }

    /// <summary>The marks of the people who were here before: old deck showing through, tape, scuffs, a count of days, a pen.</summary>
    private void LiveIn(EntityUid grid)
    {
        if (!TryComp<MapGridComponent>(grid, out var comp))
            return;

        void Mark(string decal, int x, int y) => _decals.TryAddDecal(decal, new EntityCoordinates(grid, x, y), out _);

        var old = (ContentTileDefinition) _tiles["WGEsperLabOldDeck"];
        var (left, bottom, right, top) = WGEsperLabRoomKit.OldDeck;
        for (var x = left; x <= right; x++)
        for (var y = bottom; y <= top; y++)
        {
            _map.SetTile(grid, comp, new Vector2i(x, y), _turf.GetVariantTile(old, _random.Next()));
            var sides = (y == top ? "N" : y == bottom ? "S" : "") + (x == left ? "W" : x == right ? "E" : "");
            if (sides != "")
                Mark($"WGEsperLabCut{sides}", x, y);
        }

        foreach (var (decal, x, y) in WGEsperLabRoomKit.Marks)
            Mark(decal, x, y);
        SpawnAttachedTo("Pen", new EntityCoordinates(grid, WGEsperLabRoomKit.Pen));
    }

    /// <summary>Notes the start or the end of an echo hunt in the log of every console that reaches it.</summary>
    public void RecordHunt(EntityUid source, bool active)
    {
        var grid = Transform(source).GridUid;
        var consoles = EntityQueryEnumerator<WGEsperLabControlComponent, TransformComponent>();
        while (consoles.MoveNext(out var uid, out var comp, out var xform))
        {
            var ent = (uid, comp);
            if (grid == null || xform.GridUid != grid || !_power.IsPowered(uid) || Offset(uid, source).Length() > comp.Range)
                continue;

            Note(ent, Loc.GetString(active ? "wg-esper-log-hunt-started" : "wg-esper-log-hunt-ended"));
            UpdateUi(ent);
        }
    }

    #endregion

    #region Messages

    /// <summary>Whether someone may use the parts of the console that can hold a person. Tells them if not.</summary>
    private bool Cleared(Entity<WGEsperLabControlComponent> ent, EntityUid user)
    {
        if (_access.IsAllowed(user, ent))
            return true;

        _popup.PopupEntity(Loc.GetString("wg-esper-control-not-cleared"), ent, user, PopupType.SmallCaution);
        return false;
    }

    private void OnInterference(Entity<WGEsperLabControlComponent> ent, ref WGEsperLabInterferenceMessage args)
    {
        if (_power.IsPowered(ent) && Enum.IsDefined(args.Level) && ent.Comp.Before == null && Cleared(ent, args.Actor))
            SetInterference(ent, args.Level, args.Actor);
        UpdateUi(ent);
    }

    private void OnLights(Entity<WGEsperLabControlComponent> ent, ref WGEsperLabLightsMessage args)
    {
        if (_power.IsPowered(ent) && Enum.IsDefined(args.Lights))
            SetLights(ent, args.Lights);
        UpdateUi(ent);
    }

    private void OnDoors(Entity<WGEsperLabControlComponent> ent, ref WGEsperLabDoorsMessage args)
    {
        if (_power.IsPowered(ent) && ent.Comp.Before == null && Cleared(ent, args.Actor))
            SetDoors(ent, args.Shut, args.Actor);
        UpdateUi(ent);
    }

    private void OnCoil(Entity<WGEsperLabControlComponent> ent, ref WGEsperLabCoilMessage args)
    {
        if (_power.IsPowered(ent))
            SetCoil(ent, args.On);
        UpdateUi(ent);
    }

    private void OnFloor(Entity<WGEsperLabControlComponent> ent, ref WGEsperLabFloorMessage args)
    {
        if (_power.IsPowered(ent) && ent.Comp.Floor != args.On)
            SetFloor(ent, args.On);
        UpdateUi(ent);
    }

    private void OnContain(Entity<WGEsperLabControlComponent> ent, ref WGEsperLabContainMessage args)
    {
        if (_power.IsPowered(ent) && Cleared(ent, args.Actor))
            SetContained(ent, args.Contain, args.Actor);
        UpdateUi(ent);
    }

    private void OnSubject(Entity<WGEsperLabControlComponent> ent, ref WGEsperLabSubjectMessage args)
    {
        SetSubject(ent, GetEntity(args.Subject));
        UpdateUi(ent);
    }

    /// <summary>Chooses whom the console reads and tests: anyone it can find, or nobody.</summary>
    public bool SetSubject(Entity<WGEsperLabControlComponent> ent, EntityUid? subject)
    {
        ent.Comp.Subject = subject is { } uid && People(ent).Contains(uid) ? uid : null;
        return ent.Comp.Subject != null;
    }

    private void OnTrial(Entity<WGEsperLabControlComponent> ent, ref WGEsperLabTrialMessage args)
    {
        if (!_power.IsPowered(ent))
            return;

        ent.Comp.Difficulty = Math.Clamp(args.Difficulty, 1, 3);
        if (args.Kind is { } kind && Enum.IsDefined(kind))
        {
            if (StartTrial(ent, kind, out var refusal, args.Actor))
                _adminLog.Add(LogType.WGPsionics, LogImpact.Low, $"{ToPrettyString(args.Actor):player} started a {kind} trial on {ToPrettyString(ent.Comp.Subject!.Value):target}");
            else
                _popup.PopupEntity(refusal, ent, args.Actor, PopupType.SmallCaution);
        }
        else
        {
            EndTrial(ent, Loc.GetString("wg-esper-trial-stopped"));
        }

        UpdateUi(ent);
    }

    private void OnPrint(Entity<WGEsperLabControlComponent> ent, ref WGEsperLabPrintMessage args)
    {
        var now = _timing.CurTime;
        if (!_power.IsPowered(ent) || now < ent.Comp.NextPrint || ent.Comp.Subject is not { } subject || TerminatingOrDeleted(subject))
            return;

        ent.Comp.NextPrint = now + PrintDelay;
        var paper = SpawnAttachedTo("Paper", Transform(ent).Coordinates);
        _meta.SetEntityName(paper, Loc.GetString("wg-esper-report-title", ("name", Identity.Name(subject, EntityManager))));
        if (TryComp<PaperComponent>(paper, out var comp))
            _paper.SetContent((paper, comp), string.Join("\n", Report(ent, subject)));
        _audio.PlayPvs(ent.Comp.PrintSound, ent);
    }

    #endregion

    /// <summary>The people the console can pick as a subject: anyone alive on its grid in reach, and the lab's cat.</summary>
    private List<EntityUid> People(Entity<WGEsperLabControlComponent> ent)
    {
        return Find<HumanoidAppearanceComponent>(ent).Select(p => p.Owner)
            .Concat(Find<WGEsperLabCatComponent>(ent).Select(c => c.Owner))
            .Where(p => _mobs.IsAlive(p))
            .ToList();
    }

    /// <summary>Adds a line to the console's log, with the round's clock.</summary>
    private void Note(Entity<WGEsperLabControlComponent> ent, string text)
    {
        ent.Comp.Log.Insert(0, Loc.GetString("wg-esper-log-line", ("time", _ticker.RoundDuration().ToString(@"hh\:mm\:ss")), ("text", text)));
        if (ent.Comp.Log.Count > LogLines)
            ent.Comp.Log.RemoveAt(ent.Comp.Log.Count - 1);
    }

    /// <summary>A power landed: any plate under the Esper or the target logs it, and a trial may be waiting for it.</summary>
    private void OnPowerUsed(ref WGPsionicPowerUsedEvent args)
    {
        if (args.Cost <= 0)
            return;

        var psion = args.Psion;
        var consoles = EntityQueryEnumerator<WGEsperLabControlComponent>();
        while (consoles.MoveNext(out var uid, out var comp))
        {
            var ent = (uid, comp);
            if (!_power.IsPowered(uid))
                continue;

            var plates = Find<WGEsperTestPlateComponent>(ent);
            var at = _transform.ToMapCoordinates(args.Coords);
            var hit = plates.FindIndex(p => at.InRange(_transform.GetMapCoordinates(p), p.Comp.Reach));
            var under = plates.FindIndex(p => Standing(psion, p));
            if (hit < 0 && under < 0)
            {
                Judge(ent, args, null);
                continue;
            }

            Note(ent, Loc.GetString(args.Borrowed > 0 ? "wg-esper-log-power-borrowed" : "wg-esper-log-power",
                ("plate", (hit < 0 ? under : hit) + 1),
                ("power", Loc.GetString(args.Power.Name)),
                ("cost", args.Cost),
                ("name", Identity.Name(args.Psion, EntityManager))));
            Judge(ent, args, plates[hit < 0 ? under : hit]);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulator += frameTime;
        if (_accumulator < Tick)
            return;

        var seconds = _accumulator;
        _accumulator = 0f;
        var now = _timing.CurTime;
        var plates = EntityQueryEnumerator<WGEsperTestPlateComponent>();
        while (plates.MoveNext(out var uid, out var plate))
        {
            if (plate.Until is not { } until || now < until)
                continue;

            plate.Until = null;
            SetPlate((uid, plate), WGEsperPlateState.Idle);
        }

        var consoles = EntityQueryEnumerator<WGEsperLabControlComponent>();
        while (consoles.MoveNext(out var uid, out var comp))
        {
            var ent = (uid, comp);
            if (comp.Trial != null)
                RunTrial(ent, seconds, now);

            if (_ui.IsUiOpen(uid, WGEsperLabControlUiKey.Key))
                UpdateUi(ent);
        }

        UpdateRegister(now);
    }

    private void UpdateUi(Entity<WGEsperLabControlComponent> ent)
    {
        var comp = ent.Comp;
        var generators = Find<WGEsperInterferenceComponent>(ent);
        var doors = Find<WGEsperLabDoorComponent>(ent);
        var lamps = Find<WGEsperLabLampComponent>(ent);
        var plates = Find<WGEsperTestPlateComponent>(ent);
        var coils = Coils(ent);
        if (comp.Subject is { } gone && (TerminatingOrDeleted(gone) || Offset(ent, gone).Length() > comp.Range))
            comp.Subject = null;

        var state = new WGEsperLabControlState
        {
            Interference = comp.Interference,
            Lights = comp.Lights,
            Generators = generators.Count,
            GeneratorsLive = generators.Count(g => _power.IsPowered(g)),
            Doors = doors.Count,
            DoorsShut = doors.Count(Shut),
            Lamps = lamps.Count,
            Plates = plates.Count,
            Coils = coils.Count,
            CoilOn = coils.Any(c => _power.IsPowered(c)),
            HasFloor = _floor.Nearest(ent, (int) comp.Range) != null,
            FloorOn = comp.Floor,
            FloorFeels = Find<WGFloorPresenceComponent>(ent).Count(f => _floor.OnFloor((f, Transform(f)), WGLivingFloor.Near)),
            Contained = comp.Before != null,
            Band = _lab.Band(_noise.LoudnessAt(_transform.GetMapCoordinates(ent))),
            Subject = GetNetEntity(comp.Subject),
            Difficulty = comp.Difficulty,
            Log = new List<string>(comp.Log),
        };

        state.Plan.Add(new WGEsperLabMark(WGEsperLabDevice.Console, default, 0));
        foreach (var plate in plates)
            state.Plan.Add(new WGEsperLabMark(WGEsperLabDevice.Plate, Offset(ent, plate), (byte) plate.Comp.State));
        foreach (var door in doors)
            state.Plan.Add(new WGEsperLabMark(WGEsperLabDevice.Door, Offset(ent, door), (byte) (Shut(door) ? 1 : 0)));
        foreach (var lamp in lamps)
            state.Plan.Add(new WGEsperLabMark(WGEsperLabDevice.Lamp, Offset(ent, lamp), (byte) comp.Lights));
        foreach (var coil in coils)
            state.Plan.Add(new WGEsperLabMark(WGEsperLabDevice.Coil, Offset(ent, coil), (byte) (_power.IsPowered(coil) ? 1 : 0)));
        foreach (var generator in generators)
        {
            var running = _interference.Running(generator) ? generator.Comp.Level : WGEsperInterferenceLevel.Off;
            state.Plan.Add(new WGEsperLabMark(WGEsperLabDevice.Generator, Offset(ent, generator), (byte) running));
        }

        foreach (var person in People(ent))
            state.People.Add(new WGEsperLabPerson(GetNetEntity(person), Identity.Name(person, EntityManager)));

        if (comp.Subject is { } subject)
        {
            state.Plan.Add(new WGEsperLabMark(WGEsperLabDevice.Subject, Offset(ent, subject), 0));
            state.Report = Report(ent, subject);
        }

        if (comp.Trial is { } trial)
            state.Trial = Describe(ent, trial);

        _ui.SetUiState(ent.Owner, WGEsperLabControlUiKey.Key, state);
    }
}
