using System.Linq;
using Content.Server.Chat.Systems;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.Relics;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.Lattice;
using Content.Shared.Doors.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Content.Shared._WG.Cathedral;
using Content.Shared._WG.Lattice;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral;

/// <summary>The church's rites, split by subject into partial files. <c>WGCathedralWorldSystem</c> knows where the church is and who is there.</summary>
public sealed partial class WGCathedralSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedDoorSystem _door = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGLatticeSystem _lattice = default!;
    [Dependency] private WGDriftMindSystem _driftMind = default!;
    [Dependency] private WGCodaHazardSystem _hazards = default!;
    [Dependency] private WGCathedralPrecentorSystem _precentor = default!;
    [Dependency] private WGCathedralFacesSystem _faces = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGRelicSystem _kept = default!;
    [Dependency] private WGPlayerShipSystem _ships = default!;
    [Dependency] private WGReliquarySystem _reliquary = default!;

    private static readonly ProtoId<WGCathedralPrototype> Default = "WGCathedral";

    private TimeSpan _nextSnapshot;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Reset());
        InitializeToll();
        InitializeRites();
        InitializeDead();
        InitializeKeystone();
        InitializeVigil();
    }

    private void Reset()
    {
        _stations.Clear();
        _breached.Clear();
        _raising.Clear();
        ResetDead();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        if (now >= _nextSnapshot)
        {
            _nextSnapshot = now + TimeSpan.FromSeconds(10);
            SnapshotStations();
        }

        UpdateToll(now);
        UpdateRites(now);
        UpdateDead(now);
        UpdateKeystone(now);
        UpdateVigil(now);
    }

    /// <summary>Players on a map whose Lattice band is at least the given one.</summary>
    private IEnumerable<(ICommonSession Session, EntityUid Mob)> PlayersInBand(int band)
    {
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } mob || Transform(mob).MapUid is not { } map)
                continue;

            if (_lattice.Locate(map, _transform.GetWorldPosition(mob)).Band >= band)
                yield return (session, mob);
        }
    }

    /// <summary>Everyone the church's bells reach: whoever is in the Coda, on its own ground or anywhere on its world.</summary>
    private IEnumerable<(ICommonSession Session, EntityUid Mob)> InEarshot(EntityUid grid)
    {
        return PlayersInBand(4).Concat(PlayersOn(grid)).Concat(_world.Present().Select(one => (one.Session, one.Mob))).DistinctBy(player => player.Session).ToList();
    }

    /// <summary>Players aboard a grid.</summary>
    private IEnumerable<(ICommonSession Session, EntityUid Mob)> PlayersOn(EntityUid grid)
    {
        return _players.Sessions
            .Where(s => s.AttachedEntity is { } mob && Transform(mob).GridUid == grid)
            .Select(s => (s, s.AttachedEntity!.Value));
    }
}
