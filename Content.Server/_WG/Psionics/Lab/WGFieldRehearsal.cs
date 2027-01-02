#if DEBUG
using Content.Shared.Inventory;
using Content.Shared.Paper;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Access.Components;
using Content.Shared.GameTicking;
using Content.Shared.Atmos;
using Content.Shared.Movement.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.GameTicking.Events;
using Content.Shared.Hands.EntitySystems;
using Content.Server._WG.CodaSites;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Progression;
using Content.Server._WG.Psionics.Undertow;
using Content.Server.Atmos.Components;
using Content.Server.Power.Components;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.Gravity;
using Content.Shared.Humanoid;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Robust.Server.Player;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Psionics.Lab;

/// <summary>Explicitly enabled, isolated ASF deck for the two local development roles, with a shrine a short flight away.</summary>
public sealed partial class WGFieldRehearsal : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedWGBiotypeSystem _biotypes = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;
    [Dependency] private WGPsionicUndertowSystem _sense = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TileSystem _turf = default!;
    [Dependency] private PointLightSystem _lights = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGCodaGridSystem _grids = default!;
    [Dependency] private WGEsperLabControlSystem _control = default!;
    [Dependency] private WGRelaySystem _relay = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private WGPsionicShrineSystem _shrines = default!;
    [Dependency] private MetaDataSystem _meta = default!;

    /// <summary>How far from the room its one shrine floats, in tiles. The way there is different every time.</summary>
    public const float ShrineDistance = 300f;

    /// <summary>Where the door out to the jetty stands in the south wall.</summary>
    private const int DoorX = -5;

    private EntityUid _monitor;
    private EntityUid _console;
    private EntityUid? _reviewHandler;
    private float _screenDelay;
    private EntityUid _reviewEsper;
    private EntityUid? _reviewTarget;
    private float _reviewDelay;
    private float _stormDelay;
    private EntityUid? _lab;
    private readonly HashSet<EntityUid> _placed = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawn);
        SubscribeLocalEvent<RoundStartingEvent>(_ =>
        {
            if (_cfg.GetCVar(WGPsionicsCVars.FieldRehearsal) && (_lab == null || !Exists(_lab.Value)))
                _lab = MakeRoom();
        });
    }

    private void OnSpawn(PlayerSpawnCompleteEvent ev)
    {
        if (!_cfg.GetCVar(WGPsionicsCVars.FieldRehearsal) ||
            ev.Player.Name is not ("localhost@LabEsper" or "localhost@LabHandler" or "LabEsper" or "LabHandler"))
            return;

        // Move before the first vacuum check. Role setup waits for the mind to attach.
        if (_lab is not { } grid || !Exists(grid))
            _lab = MakeRoom();
        _transform.SetCoordinates(ev.Mob, new EntityCoordinates(_lab.Value, -3.5f, .5f));
        if (ev.Player.Name.EndsWith("LabEsper"))
            MakeFlesh(ev.Mob);
    }

    /// <summary>A new account's character is a random one. If that is a machine, the lab's Esper gets the same person Organic.</summary>
    private void MakeFlesh(EntityUid uid)
    {
        if (_bodies.IsMachine(uid) && TryComp<HumanoidAppearanceComponent>(uid, out var looks) && _proto.TryIndex(looks.Species, out var species))
            _biotypes.Apply(uid, WGBiotype.Organic, species, looks);
    }

    public override void Update(float frameTime)
    {
        if (!_cfg.GetCVar(WGPsionicsCVars.FieldRehearsal))
            return;
        if (_reviewTarget is { } winding && (_reviewDelay -= frameTime) <= 0)
        {
            _reviewTarget = null;
            if (TryComp<WGPsionComponent>(_reviewEsper, out var subject))
                Log.Info($"ASF recorded Resonance cast: {_psionics.TryCast((_reviewEsper, subject), "WGPsionicResonance", winding, null)}.");
        }

        // Only the scripted two-client capture. One borrowed edge lights the alert around the hex.
        if (_stormDelay > 0f && (_stormDelay -= frameTime) <= 0f && _lab is { } deck
            && TryComp<WGPsionComponent>(_reviewEsper, out var psion))
        {
            var caster = (_reviewEsper, psion);
            _psionics.SetHolds(caster, 5);
            _psionics.ToggleOverdraw(caster);
            var storm = new EntityCoordinates(deck, -6.5f, -1.5f);
            Log.Info($"ASF recorded Tempest cast: {_psionics.TryCast(caster, "WGPsionicTempest", null, storm)}.");
        }

        if (_reviewHandler is { } operatorId && (_screenDelay -= frameTime) <= 0)
        {
            _reviewHandler = null;
            if (Exists(operatorId) && Exists(_console))
            {
                _ui.CloseUi(_monitor, WGRelayUiKey.Trace, operatorId);
                _transform.SetCoordinates(operatorId, new EntityCoordinates(_lab!.Value, -.5f, 1.5f));
                if (Exists(_reviewEsper))
                {
                    // The fixed instrument should acquire a reading only after the subject has stepped on a plate.
                    _transform.SetCoordinates(_reviewEsper, new EntityCoordinates(_lab.Value, 4.5f, 2.5f));
                    var station = (_console, Comp<WGEsperLabControlComponent>(_console));
                    if (_control.SetSubject(station, _reviewEsper))
                    {
                        var started = _control.StartTrial(station, WGEsperTrialKind.Stillness, out _);
                        Log.Info($"ASF fixed Stillness trial: {started}.");
                    }
                }
                _ui.OpenUi(_console, WGEsperLabControlUiKey.Key, operatorId);
            }
        }

        foreach (var s in _players.Sessions)
        {
            var handler = s.Name is "localhost@LabHandler" or "LabHandler";
            if (!handler && s.Name is not ("localhost@LabEsper" or "LabEsper") ||
                s.AttachedEntity is not { } uid || !HasComp<MobStateComponent>(uid) ||
                !HasComp<InventoryComponent>(uid) || !_placed.Add(uid))
                continue;

            if (_lab is not { } grid || !Exists(grid))
                _lab = MakeRoom();
            var at = new EntityCoordinates(_lab.Value, handler ? -5.5f : -3.5f, .5f);
            _transform.SetCoordinates(uid, at);
            _transform.SetLocalRotation(uid, Angle.Zero);
            if (TryComp<InputMoverComponent>(uid, out var mover))
            {
                mover.RelativeEntity = _lab;
                mover.RelativeRotation = mover.TargetRelativeRotation = Angle.Zero;
                mover.LerpTarget = TimeSpan.Zero;
                Dirty(uid, mover);
            }
            void Wear(string proto, string slot)
            {
                if (!_inventory.TryGetSlotEntity(uid, slot, out _))
                    _inventory.TryEquip(uid, SpawnAtPosition(proto, at), slot, silent: true);
            }
            if (handler)
            {
                Wear("WGEsperHandlerRelay", "neck");
                Wear("WGEsperMantle", "outerClothing");
                _control.Badge(uid);
                _hands.TryPickupAnyHand(uid, SpawnAtPosition("WGEsperFieldMeter", at));
                _hands.TryPickupAnyHand(uid, SpawnAtPosition("WGEsperTestMat", at));
                if (_cfg.GetCVar(WGPsionicsCVars.LabReview))
                {
                    // Only the automatic paired capture runs a study. Both subjects are local test actors.
                    if (Exists(_reviewEsper))
                    {
                        _transform.SetCoordinates(_reviewEsper, new EntityCoordinates(_lab.Value, -3.5f, 1.5f));
                        _transform.SetCoordinates(uid, new EntityCoordinates(_lab.Value, -4.5f, -.5f));
                        if (_relay.Deploy(uid) is { } floor)
                        {
                            var mat = Comp<WGRelayFloorComponent>(floor);
                            _relay.Tap((floor, mat), uid);
                            _transform.SetCoordinates(_reviewEsper, new EntityCoordinates(_lab.Value, -3.5f, .5f));
                            _relay.Tap((floor, mat), _reviewEsper);
                            _reviewTarget = _relay.StartHunt(uid);
                            _reviewDelay = 2;
                        }
                    }
                    _transform.SetCoordinates(uid, new EntityCoordinates(_lab.Value, -1.5f, 1.5f));
                    _ui.OpenUi(_monitor, WGRelayUiKey.Trace, uid);
                    _reviewHandler = uid;
                    _screenDelay = 12;
                    _stormDelay = 5;
                }
            }
            else
            {
                _reviewEsper = uid;
                SeatEsper(uid);
            }
            Log.Info($"ASF rehearsal ready for {s.Name} on {_lab} at {Transform(uid).Coordinates}.");
        }
    }

    /// <summary>Prepare the dedicated local subject using the normal grant and capacity gates. Null for a machine.</summary>
    public Entity<WGPsionComponent>? SeatEsper(EntityUid uid)
    {
        if (_psionics.MakePsion(uid, 6, "WGPsionicKinesis", "WGPsionicEcho") is not { } ent)
            return null;

        ent.Comp.Colour = Color.FromHex("#66F4D5");
        _psionics.GrantKeystone(ent, "WGPsionicTempest");
        _psionics.GrantKeystone(ent, "WGPsionicKingTide");
        _psionics.SetHolds(ent, 6);
        if (!HasComp<WGPsionicLookingComponent>(uid))
            _sense.ToggleLook(uid);
        return ent;
    }

    /// <summary>Coordinates are grid-local. The east bay is furnished by Lab Control.</summary>
    public EntityUid MakeRoom()
    {
        var mapUid = _map.CreateMap(out var id);
        var airMix = new float[Atmospherics.AdjustedNumberOfGases];
        airMix[(int) Gas.Oxygen] = 21.824779f;
        airMix[(int) Gas.Nitrogen] = 82.10312f;
        _atmos.SetMapAtmosphere(mapUid, false, new GasMixture(airMix, Atmospherics.T20C));
        _map.SetAmbientLight(id, Color.FromHex("#858593"));
        var grid = _map.CreateGridEntity(id);
        var uid = grid.Owner;
        var tiles = new List<(Vector2i, Tile)>();
        var random = new System.Random();
        for (var x = -11; x <= 11; x++)
        for (var y = -7; y <= 7; y++)
        {
            var tile = Math.Abs(x) == 10 || Math.Abs(y) == 6 ? "WGEsperLabService" :
                y == 0 && Math.Abs(x - 1) <= 1 ? "WGEsperLabThreshold" :
                x > 2 && x < 10 && Math.Abs(y) < 5 ? "WGEsperLabSensitive" : "WGEsperLabCeramic";
            tiles.Add((new Vector2i(x, y), _turf.GetVariantTile((ContentTileDefinition) _tiles[tile], random)));
        }
        for (var x = DoorX - 1; x <= DoorX + 1; x++)
        for (var y = -11; y <= -8; y++)
            tiles.Add((new Vector2i(x, y), _turf.GetVariantTile((ContentTileDefinition) _tiles["WGEsperLabService"], random)));
        _map.SetTiles(uid, grid.Comp, tiles);
        var gravity = EnsureComp<GravityComponent>(uid);
        gravity.Enabled = gravity.Inherent = true;
        Dirty(uid, gravity);
        EnsureComp<GridAtmosphereComponent>(uid);
        var air = EnsureComp<WGFixedAtmosphereComponent>(uid);
        air.Interval = TimeSpan.FromSeconds(5);
        air.Pressure = 101.3f;
        air.Temperature = 293.15f;
        EnsureComp<WGSelfPoweredGridComponent>(uid);

        EntityUid Put(string proto, int x, int y, bool fixedInPlace = true)
        {
            var thing = SpawnAtPosition(proto, new EntityCoordinates(uid, x + .5f, y + .5f));
            if (fixedInPlace && !Transform(thing).Anchored)
                _transform.AnchorEntity(thing);
            if (TryComp<ApcPowerReceiverComponent>(thing, out var receiver))
                _grids.Feed(thing, uid, receiver);
            return thing;
        }

        for (var x = -11; x <= 11; x++)
        {
            Put("WGEsperLabWall", x, 7);
            Put(x == DoorX ? "AirlockGlass" : "WGEsperLabWall", x, -7);
        }
        for (var y = -6; y <= 6; y++)
        {
            Put("WGEsperLabWall", -11, y);
            Put("WGEsperLabWall", 11, y);
            if (y != 0)
                Put(Math.Abs(y) < 5 ? "WGEsperLabWindow" : "WGEsperLabWallObservation", 1, y);
        }

        _monitor = Put("WGEsperLabTerminal", -2, 2);
        Put("WGEsperSuperpositionCradle", -8, 4);
        Put("WGEsperSuperpositionCradle", -5, 4);
        Put("WGEsperCalibrationPuck", -7, 3, false);
        Put("WGMeditationChamber", -9, 1);
        RemComp<AccessReaderComponent>(Put("WGEsperPatientMonitor", -8, 1)); // As at Lab Control: nobody here carries an ID.
        Put("WGEsperMindScanner", -9, -2);
        Put("WGEsperThermalBench", -7, -3);
        Put("WGEsperHeatSink", -6, -3, false);
        Put("WGEsperKineticBalance", -3, -2, false);
        Put("WGEsperSurveyFork", -4, -2, false);
        Put("WGEsperRelayPad", -3, 4, false);
        Put("WGEsperRelayPad", -1, 4, false);
        Put("WGEsperHuntCoil", -8, 0);
        Put("WGEsperHuntCoil", -4, 3);
        Put("WGEsperHuntCoil", -1, -2);
        void Brief(int x, string name, string contents)
        {
            var card = Put("Paper", x, 2, false);
            _meta.SetEntityName(card, Loc.GetString(name));
            _paper.SetContent((card, Comp<PaperComponent>(card)), Loc.GetString(contents));
        }
        Brief(-6, "wg-relay-card-handler", "wg-relay-brief-handler");
        Brief(-5, "wg-relay-card-esper", "wg-relay-brief-esper");
        Put("WGEsperFieldMeter", -5, 1, false);
        Put("WGEsperTestMat", -6, 1, false);
        Put("WGEsperHandlerCuffs", -8, -5, false);
        Put("WGPsionicSuppressionCollar", -8, -4, false);
        Put("WGPsionicCollarController", -7, -4, false);
        Put("WGEsperHandlerRelay", -7, -5, false);
        Put("WGEsperMantle", -6, -5, false);
        Put("WGClothingUniformJumpsuitEsperSounding", -4, -5, false);
        Put("WGClothingUniformJumpsuitEsperCurrent", -3, -5, false);
        Put("WGClothingUniformJumpsuitEsperMantle", -2, -5, false);
        Put("WGClothingHandsEsperSounding", -4, -4, false);
        Put("WGClothingHandsEsperCurrent", -3, -4, false);
        Put("WGClothingHandsEsperMantle", -2, -4, false);
        Put("WGClothingShoesEsperSounding", -4, -3, false);
        Put("WGClothingShoesEsperCurrent", -3, -3, false);
        Put("WGClothingShoesEsperMantle", -2, -3, false);
        // Out on the jetty: what it takes to follow the lanterns to the shrine and find the way back.
        foreach (var x in new[] { DoorX - 1, DoorX + 1 })
        {
            Put("JetpackBlueFilled", x, -9, false);
            Put("HandHeldMassScanner", x, -10, false);
        }
        _shrines.SpawnShrine(new MapCoordinates(_random.NextAngle().ToVec() * ShrineDistance, id),
            _random.Prob(0.5f) ? WGPsionicTrial.Relic : WGPsionicTrial.Phantom);
        foreach (var x in new[] { -8, -5, -2 })
            Put("WGEsperLabStrip", x, 6);
        foreach (var (x, y) in new[] { (-8, -4), (-8, 1), (-8, 5), (-3, -4), (-3, 1), (-3, 5), (DoorX, -10) })
        {
            var lamp = SpawnAtPosition(null, new EntityCoordinates(uid, x + .5f, y + .5f));
            var light = EnsureComp<PointLightComponent>(lamp);
            _lights.SetColor(lamp, Color.FromHex(y < 0 ? "#FFDFBE" : "#D7E5FF"), light);
            _lights.SetRadius(lamp, 6f);
            _lights.SetEnergy(lamp, 2.2f);
        }
        foreach (var device in _control.Furnish(uid))
        {
            if (HasComp<WGEsperLabControlComponent>(device))
                _console = device;
        }
        // Seed every tile before the first life tick. The periodic top-up alone leaves a vacuum on entry.
        _atmos.WgFixGridAtmos(uid);
        return uid;
    }
}
#endif
