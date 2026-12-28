#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Blueprints;
using Content.Server._WG.PlanetPois;
using Content.Server.Power.Components;
using Content.Server.Research.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Blueprints;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Maps;
using Content.Shared.Research.Components;
using Content.Shared.Salvage;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Blueprints;

/// <summary>
/// A stand-in world ground with floor over its sites, and bought ships that each have a research server and a console.
/// Hunts are free, start at once and stay on the ground, and the round makes nothing cheaper, unless a test sets it otherwise.
/// </summary>
public sealed class WGBlueprintScene
{
    public sealed class Ship
    {
        public EntityUid Map;
        public Entity<MapGridComponent> Grid;
        public EntityUid Server;
        public Entity<WGBlueprintLocatorComponent> Console;

        public EntityCoordinates At(float x, float y = 0.5f) => new(Grid.Owner, x, y);
    }

    private static readonly CVarDef[] Touched =
    {
        WGBlueprintCVars.Enabled, WGBlueprintCVars.FeeRecovered, WGBlueprintCVars.FeeLost, WGBlueprintCVars.FeeForgotten,
        WGBlueprintCVars.WaitMinutes, WGBlueprintCVars.ArriveMinutes, WGBlueprintCVars.SearchMinutes, WGBlueprintCVars.SpaceSites,
        WGBlueprintCVars.SpaceOnly, WGBlueprintCVars.ReturnMinutes, WGBlueprintCVars.Guards, WGBlueprintCVars.SignalMinutes,
        WGBlueprintCVars.PointsShare, WGBlueprintCVars.PriceDropStart, WGBlueprintCVars.PriceDropEnd, WGBlueprintCVars.CrewSmall,
        WGBlueprintCVars.CrewFull, WGBlueprintCVars.CrewMinutes,
    };

    private readonly TestPair _pair;
    public readonly EntityUid GroundMap;
    public readonly Entity<MapGridComponent> Ground;
    public readonly WGPlanetPoiComponent Record;
    public readonly List<Ship> Ships = new();

    public IConfigurationManager Cfg => _pair.Server.CfgMan;
    public WGBlueprintSystem Blueprints => _pair.Server.System<WGBlueprintSystem>();

    /// <summary>Builds the scene, with one Moderate site for each bounds given; on the server thread.</summary>
    public WGBlueprintScene(TestPair pair, int ships, params Box2i[] sites)
    {
        _pair = pair;
        var maps = pair.Server.System<SharedMapSystem>();
        GroundMap = maps.CreateMap(out var groundMapId);
        Ground = maps.CreateGridEntity(groundMapId);
        Record = pair.Server.EntMan.AddComponent<WGPlanetPoiComponent>(Ground.Owner);
        Record.NetworkReady = true;
        foreach (var bounds in sites)
        {
            AddSite(bounds);
        }

        // The pool's rounds have no worlds, so hunts are off until this one is there.
        Blueprints.UpdateMode();
        Cfg.SetCVar(WGBlueprintCVars.FeeRecovered, 0);
        Cfg.SetCVar(WGBlueprintCVars.FeeLost, 0);
        Cfg.SetCVar(WGBlueprintCVars.FeeForgotten, 0);
        Cfg.SetCVar(WGBlueprintCVars.WaitMinutes, 0f);
        Cfg.SetCVar(WGBlueprintCVars.SpaceSites, 0);
        Cfg.SetCVar(WGBlueprintCVars.PriceDropStart, 1000000f);
        Blueprints.ResetPrices();
        Cfg.SetCVar(WGBlueprintCVars.Guards, false);
        for (var i = 0; i < ships; i++)
        {
            Ships.Add(AddShip());
        }
    }

    private Tile Floor => new(_pair.Server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"].TileId);

    public WGPlanetPoiSite AddSite(Box2i bounds, DifficultyRating rating = DifficultyRating.Moderate)
    {
        var maps = _pair.Server.System<SharedMapSystem>();
        for (var x = bounds.Left; x < bounds.Right; x++)
        for (var y = bounds.Bottom; y < bounds.Top; y++)
        {
            maps.SetTile(Ground.Owner, Ground.Comp, new Vector2i(x, y), Floor);
        }

        // As the world makes them: no list of tiles, which only a site with a footpath has.
        var site = new WGPlanetPoiSite { Name = "wg-poi-asclepiu-research", Bounds = bounds, Difficulty = rating, Signal = EntityUid.Invalid };
        Record.Sites.Add(site);
        return site;
    }

    private Ship AddShip()
    {
        var entMan = _pair.Server.EntMan;
        var maps = _pair.Server.System<SharedMapSystem>();
        var ship = new Ship { Map = maps.CreateMap(out var mapId) };
        ship.Grid = maps.CreateGridEntity(mapId);
        for (var x = 0; x < 8; x++)
        {
            maps.SetTile(ship.Grid.Owner, ship.Grid.Comp, new Vector2i(x, 0), Floor);
        }

        entMan.AddComponent<ShuttleDeedComponent>(ship.Grid.Owner);
        ship.Server = entMan.SpawnAttachedTo("ResearchAndDevelopmentServer", ship.At(0.5f));
        ship.Console = AddConsole(ship, 1.5f);
        return ship;
    }

    public Entity<WGBlueprintLocatorComponent> AddConsole(Ship ship, float x)
    {
        var entMan = _pair.Server.EntMan;
        var uid = entMan.SpawnAttachedTo("ComputerResearchAndDevelopment", ship.At(x));
        // Without a receiver it counts as powered.
        entMan.RemoveComponent<ApcPowerReceiverComponent>(uid);
        return (uid, entMan.GetComponent<WGBlueprintLocatorComponent>(uid));
    }

    /// <summary>A person aboard who holds the access given.</summary>
    public EntityUid Somebody(Ship ship, float x, params string[] access)
    {
        var entMan = _pair.Server.EntMan;
        var body = entMan.SpawnAttachedTo("MobHuman", ship.At(x));
        var tags = access.Select(level => new ProtoId<AccessLevelPrototype>(level)).ToList();
        Assert.That(_pair.Server.System<SharedAccessSystem>().TrySetTags(body, tags, entMan.EnsureComponent<AccessComponent>(body)), Is.True);
        return body;
    }

    /// <summary>Sets the access a machine asks for, as an access configurator does.</summary>
    public void Restrict(EntityUid machine, params string[] access)
    {
        var reader = _pair.Server.EntMan.EnsureComponent<AccessReaderComponent>(machine);
        _pair.Server.System<AccessReaderSystem>().SetAccesses(machine, reader, access.Select(level => new ProtoId<AccessLevelPrototype>(level)).ToList());
    }

    /// <summary>
    /// Sends a window's message the way a client's arrives: the user has the window open, and the engine checks them before any
    /// system hears of it.
    /// </summary>
    public void Send(EntityUid machine, Enum key, EntityUid user, BoundUserInterfaceMessage message)
    {
        var ui = _pair.Server.System<SharedUserInterfaceSystem>();
        if (!ui.IsUiOpen(machine, key, user))
            Assert.That(ui.TryOpenUi(machine, key, user), Is.True, "Test setup: the window didn't open.");

        message.Actor = user;
        ui.RaiseUiMessage(machine, key, message);
    }

    /// <summary>Puts another research server aboard, a faction's for example, and links the ship's console to it.</summary>
    public void GiveServer(Ship ship, string server)
    {
        ship.Server = _pair.Server.EntMan.SpawnAttachedTo(server, ship.At(4.5f));
        _pair.Server.System<ResearchSystem>().RegisterClient(ship.Console, ship.Server);
    }

    public WGBlueprintServerComponent State(EntityUid server) => _pair.Server.EntMan.EnsureComponent<WGBlueprintServerComponent>(server);

    public WGBlueprintHunt? Hunt(Ship ship) => State(ship.Server).Hunt;

    public int Points(Ship ship) => _pair.Server.EntMan.GetComponent<ResearchServerComponent>(ship.Server).Points;

    /// <summary>Starts a hunt that has to work, on a world unless told otherwise, paid for by the console itself unless somebody is given.</summary>
    public WGBlueprintHunt Locate(Ship ship, string[] patterns, EntityUid? user = null, bool inSpace = false)
    {
        Assert.That(Blueprints.TryLocate(ship.Console, user ?? ship.Console, patterns.ToList(), inSpace, out var error), Is.True, error);
        return Hunt(ship)!;
    }

    /// <summary>Asks for a hunt on a world that has to be refused, and gives the reason.</summary>
    public string Refused(Ship ship, params string[] patterns) => Refused(ship, false, patterns);

    /// <summary>The same for a hunt in space.</summary>
    public string RefusedInSpace(Ship ship, params string[] patterns) => Refused(ship, true, patterns);

    private string Refused(Ship ship, bool inSpace, string[] patterns)
    {
        Assert.That(Blueprints.TryLocate(ship.Console, ship.Console, patterns.ToList(), inSpace, out var error), Is.False, "The request was not refused.");
        return error;
    }

    /// <summary>
    /// Runs the server a few ticks at a time until something has come about, and fails with <paramref name="fault"/> if it
    /// hasn't after half a minute of game time.
    /// </summary>
    public static async Task RunUntil(TestPair pair, Func<bool> done, string fault)
    {
        for (var i = 0; i < 360; i++)
        {
            await pair.RunTicksSync(5);
            var finished = false;
            await pair.Server.WaitPost(() => finished = done());
            if (finished)
                return;
        }

        Assert.Fail(fault);
    }

    public async Task CleanUp()
    {
        await _pair.Server.WaitPost(() =>
        {
            foreach (var cvar in Touched)
            {
                Cfg.SetCVar(cvar.Name, cvar.DefaultValue);
            }

            foreach (var ship in Ships)
            {
                _pair.Server.EntMan.DeleteEntity(ship.Map);
            }

            _pair.Server.EntMan.DeleteEntity(GroundMap);
            // Now, not some seconds into the next test on this server.
            Blueprints.UpdateMode();
        });
    }
}
