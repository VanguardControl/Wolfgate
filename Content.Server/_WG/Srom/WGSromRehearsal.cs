#if DEBUG
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Srom;
using Content.Shared.Atmos;
using Content.Shared.GameTicking;
using Content.Shared.Gravity;
using Content.Shared.Light.Components;
using Content.Server._Mono.Cleanup;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Robust.Shared.Configuration;
using Robust.Shared.Map;

namespace Content.Server._WG.Srom;

/// <summary>Loopback preview on the Empty map. Only the named test seats change bodies.</summary>
public sealed partial class WGSromRehearsal : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private WGSromSystem _srom = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    private EntityUid _room;
    private readonly Queue<(EntityUid Original, bool Partner, bool Moyo, bool Solo)> _pending = new();
    private EntityUid? _solo;
    private float _delay;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawn);
    }

    private void OnSpawn(PlayerSpawnCompleteEvent ev)
    {
        if (!_cfg.GetCVar(WGSromCVars.Rehearsal))
            return;
        var name = ev.Player.Name.Replace("localhost@", "");
        if (name is "Dreamer" or "MoonJelly" or "Tidekeeper" or "Drifter")
            _pending.Enqueue((ev.Mob, name is "MoonJelly" or "Drifter", name == "MoonJelly", name == "Dreamer"));
    }

    public override void Update(float frameTime)
    {
        if (_pending.TryDequeue(out var seat) && _minds.TryGetMind(seat.Original, out var mind, out _))
        {
            if (!Exists(_room))
            {
                var map = _maps.CreateMap(out var id);
                _maps.SetAmbientLight(id, Color.White);
                var gases = new float[Atmospherics.AdjustedNumberOfGases];
                gases[(int) Gas.Oxygen] = 21.824779f;
                gases[(int) Gas.Nitrogen] = 82.10312f;
                _atmos.SetMapAtmosphere(map, false, new GasMixture(gases, Atmospherics.T20C));
                var grid = _maps.CreateGridEntity(id);
                _room = grid.Owner;
                var tile = new Tile(_tiles["FloorSteel"].TileId);
                for (var x = -5; x <= 5; x++)
                for (var y = -4; y <= 4; y++)
                    _maps.SetTile(_room, grid.Comp, new Vector2i(x, y), tile);
                RemComp<ImplicitRoofComponent>(_room);
                EnsureComp<CleanupImmuneComponent>(_room);
                var gravity = EnsureComp<GravityComponent>(_room);
                gravity.Enabled = gravity.Inherent = true;
                Dirty(_room, gravity);
                SpawnAttachedTo("Bed", new EntityCoordinates(_room, .5f, 1.5f));
                SpawnAttachedTo("Bed", new EntityCoordinates(_room, 1.5f, 1.5f));
            }

            var body = SpawnAttachedTo(seat.Moyo ? "WGMobMoyo" : "RMCMobSkrell",
                new EntityCoordinates(_room, seat.Partner ? 1.5f : .5f, .5f));
            _minds.TransferTo(mind, body);
            if (!seat.Partner && TryComp<Robust.Shared.Player.ActorComponent>(body, out var actor))
            {
                var owner = EnsureComp<WGSromOwnerComponent>(body);
                owner.User = actor.PlayerSession.UserId;
                owner.Rehearsal = true;
            }
            if (seat.Solo)
            {
                _solo = body;
                _delay = 4;
            }
        }
        if (_solo is { } alone && (_delay -= frameTime) <= 0f)
        {
            Log.Info($"Solo pool entered: {_srom.Begin(alone)}");
            _solo = null;
        }
    }
}
#endif
