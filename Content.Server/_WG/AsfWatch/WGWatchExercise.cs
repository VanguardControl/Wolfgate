#if DEBUG
using System.Linq;
using System.Numerics;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Shuttles.Systems;
using Robust.Server.GameObjects;
using Content.Server._Mono.Cleanup;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Roles.Jobs;
using Content.Server.Station.Systems;
using Content.Shared._Mono.Company;
using Content.Shared._WG.AsfWatch;
using Content.Shared.Atmos;
using Content.Shared.GameTicking;
using Content.Shared.Gravity;
using Content.Shared.Light.Components;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.AsfWatch;

/// <summary>Opt-in local practice bridge with actual player seats at both desks and a fresh station every round.</summary>
public sealed partial class WGWatchExercise : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private JobSystem _jobs = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private StationSystem _stations = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private WGWatchSystem _watch = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedShuttleSystem _shuttles = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    private readonly HashSet<NetUserId> _seated = new();
    private float _scan;
    private readonly Dictionary<EntityUid, float> _seats = new();
    private static readonly ProtoId<GameMapPrototype> Lantern = "WGAsfLantern";
    private EntityUid _grid;
    private EntityUid _desk;
    private EntityUid _plotter;
    private EntityUid? _navigator;
    private EntityUid _home;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _seated.Clear();
            _seats.Clear();
            _navigator = null;
            _scan = 0;
        });
    }

    private void Bridge()
    {
        var map = _maps.CreateMap(out var id);
        _maps.SetAmbientLight(id, Color.White);
        var gases = new float[Atmospherics.AdjustedNumberOfGases];
        gases[(int) Gas.Oxygen] = 21.824779f;
        gases[(int) Gas.Nitrogen] = 82.10312f;
        _atmos.SetMapAtmosphere(map, false, new GasMixture(gases, Atmospherics.T20C));
        var grid = _maps.CreateGridEntity(id);
        _grid = grid.Owner;
        var floor = new Tile(_tiles["FloorSteel"].TileId);
        // Actual uncrewed grids on the exercise map. Their transponders never update the register.
        var berth = new Vector2(-1980, -1540);
        _transform.SetWorldPosition(_grid, berth);
        void Vessel(string callsign, int x, int y)
        {
            var ship = _maps.CreateGridEntity(id);
            _transform.SetWorldPosition(ship.Owner, berth + new Vector2(x,y));
            for (var i = -5; i <= 5; i++)
            for (var j = -7; j <= 7; j++)
                if (Math.Abs(i) * 2 + j <= 9)
                    _maps.SetTile(ship.Owner, ship.Comp, new Vector2i(i, j), floor);
            EnsureComp<CleanupImmuneComponent>(ship.Owner);
            _meta.SetEntityName(ship.Owner, callsign);
            _shuttles.SetIFFColor(ship.Owner, Color.FromHex("#8BF4BF"));
        }
        Vessel("Porter", -106, 83);
        Vessel("Lamplighter", 119, -81);
        for (var x = -6; x <= 6; x++)
        for (var y = -4; y <= 4; y++)
            _maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), floor);
        RemComp<ImplicitRoofComponent>(_grid);
        EnsureComp<CleanupImmuneComponent>(_grid);
        var gravity = EnsureComp<GravityComponent>(_grid);
        gravity.Enabled = gravity.Inherent = true;
        Dirty(_grid, gravity);
        var config = _prototypes.Index(Lantern);
        _home = _stations.InitializeNewStation(config.Stations.Values.First(), new[] { _grid }, config.MapName);
        Comp<WGWatchStationComponent>(_home).Exercise = true;
        _desk = SpawnAttachedTo("WGAsfWatchDesk", new EntityCoordinates(_grid, .5f, 1.5f));
        Comp<ApcPowerReceiverComponent>(_desk).NeedsPower = false;
        var chart = SpawnAttachedTo("WGAsfWatchChartTable", new EntityCoordinates(_grid, -3.5f, 1.5f));
        Comp<ApcPowerReceiverComponent>(chart).NeedsPower = false;
        _plotter = SpawnAttachedTo("WGPdvWatchDesk", new EntityCoordinates(_grid, 3.5f, 1.5f));
        Comp<ApcPowerReceiverComponent>(_plotter).NeedsPower = false;
        SpawnAttachedTo("WGAsfWatchChair", new EntityCoordinates(_grid, 1.5f, 1.5f), rotation: Direction.North.ToAngle());
        SpawnAttachedTo("WGPdvWatchChair", new EntityCoordinates(_grid, 4.5f, 1.5f), rotation: Direction.North.ToAngle());
        SpawnAttachedTo("WGAsfWatchPDA", new EntityCoordinates(_grid, -1.5f, 1.5f));
        SpawnAttachedTo("WGAsfWatchLogbook", new EntityCoordinates(_grid, -.5f, 1.5f));
        SpawnAttachedTo("Pen", new EntityCoordinates(_grid, 2.5f, 1.5f));
    }

    // A late join can start as an observer without raising PlayerSpawnCompleteEvent.
    // Only the opt-in practice server seats those players. Normal enrolment still requires a job.
    private void SeatPlayer()
    {
        var query = EntityQueryEnumerator<ActorComponent>();
        while (query.MoveNext(out var original, out var actor))
        {
            var player = actor.PlayerSession;
            var login = player.Name.Replace("localhost@", "");
            if (login is not ("Keeper" or "Relief" or "Plotter") || player.AttachedEntity != original ||
                !_minds.TryGetMind(original, out var mind, out _) || !_seated.Add(player.UserId))
                continue;

            var envoy = login == "Relief";
            if (!Exists(_grid))
                Bridge();
            // The plotting seat has no ASF role, private session or register membership.
            if (login == "Plotter")
            {
                var navigator = SpawnAttachedTo("MobHuman", new EntityCoordinates(_grid, 3.5f, .5f));
                _minds.TransferTo(mind, navigator);
                _navigator = navigator;
                _seats[navigator] = 4f;
                return;
            }

            var body = SpawnAttachedTo("MobHuman", new EntityCoordinates(_grid, envoy ? 1.5f : .5f, .5f));
            _minds.TransferTo(mind, body);
            _roles.MindTryRemoveRole<JobRoleComponent>(mind);
            _jobs.MindAddJob(mind, envoy ? "WGAsfEnvoy" : "WGAsfColonist");
            var company = EnsureComp<CompanyComponent>(body);
            company.CompanyName = "WGAsf";
            Dirty(body, company);
            var name = Loc.GetString(envoy ? "wg-watch-envoy" : "wg-watch-keeper");
            _watch.Enrol(body, _home, Comp<ActorComponent>(body).PlayerSession.UserId, name);
            _seats[body] = 4f;
            return;
        }
    }

    public override void Update(float frameTime)
    {
        if (!_cfg.GetCVar(WGWatchCVars.Exercise))
            return;
        if ((_scan -= frameTime) <= 0)
        {
            _scan = .5f;
            SeatPlayer();
        }
        if (_seats.Count == 0)
            return;
        foreach (var body in _seats.Keys.ToArray())
        {
            if ((_seats[body] -= frameTime) > 0)
                continue;
            _seats.Remove(body);
            if (body == _navigator)
            {
                if (Exists(body) && Exists(_plotter) && HasComp<ActorComponent>(body))
                    _ui.OpenUi(_plotter, RadarConsoleUiKey.Key, body);
                continue;
            }
            if (!_watch.Access(_desk, body, _home, out var officer))
            {
                Log.Warning("Practice desk unavailable.");
                continue;
            }
            var book = Comp<WGWatchStationComponent>(_home).Book;
            if (!officer.Envoy && book.Revision == 0)
            {
                void Prepare(WGWatchOrder order, string ship = "", string names = "")
                {
                    var request = new WGWatchRequest { Revision = book.Revision, Order = order, Text = ship, Names = names };
                    book.Apply(officer, request, TimeSpan.Zero, false);
                }
                Prepare(WGWatchOrder.TakeWatch);
                Prepare(WGWatchOrder.File, "Lamplighter", "Kwen, Fen, Nia, Iri");
                Prepare(WGWatchOrder.File, "Porter");
            }
            _watch.Open(_desk, body, _home);
            Log.Info($"Practice desk opened for {officer.Name}.");
        }
    }
}
#endif
