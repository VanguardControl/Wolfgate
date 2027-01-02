using System.Numerics;
using Content.Server._WG.Cleanup;
using Content.Server._WG.CodaSites;
using Content.Server._WG.Psionics.Lab;
using Content.Server.Administration;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Psionics;
using Content.Shared.Access.Components;
using Content.Shared.Administration;
using Content.Shared.Atmos;
using Content.Shared.Construction.Components;
using Content.Shared.Gravity;
using Content.Shared.Maps;
using Content.Shared.Movement.Components;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Console;
using Robust.Shared.Map;

namespace Content.Server._WG.Psionics.Commands;

/// <summary>
/// Builds a furnished Esper lab on a map of its own, for testing: air, gravity, power, the control console and its
/// machines. Anyone named is brought there. The first of them is made a full Esper with both Celestial Keystones, and the
/// others get a Handler's ID card.
/// </summary>
[AdminCommand(AdminFlags.Fun)]
public sealed partial class WGEsperLabRoomCommand : LocalizedEntityCommands
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private MapSystem _maps = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private TileSystem _turf = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGEsperLabControlSystem _control = default!;
    [Dependency] private WGHullSweepSystem _hullSweep = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;

    private const int Wide = 11;
    private const int High = 7;
    private const int Divider = 1;

    /// <summary>What else stands in the room, on the Handler's side.</summary>
    private static readonly (string Prototype, int X, int Y)[] Extras =
    {
        ("WGEsperLabLamp", -8, 6),
        ("WGEsperLabLamp", -3, 6),
        ("WGEsperLabLamp", -8, -6),
        ("WGEsperLabLamp", -3, -6),
        ("WGMeditationChamber", -9, 5),
        ("WGEsperPatientMonitor", -8, 5),
        ("WGEsperMindScanner", -6, 5),
        ("WGFieldCalibrationCoil", -9, -5),
        ("WGEsperThermalBench", -5, -5),
        ("ToolboxMechanical", 9, 0),
        ("Crowbar", 7, 0),
    };

    public override string Command => "wg_esper_lab";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var grid = Build();
        var first = true;
        foreach (var name in args)
        {
            if (!_players.TryGetSessionByUsername(name, out var session) || session.AttachedEntity is not { } mob)
            {
                shell.WriteError(Loc.GetString("cmd-wg_psion-no-player", ("name", name)));
                continue;
            }

            _transform.SetCoordinates(mob, new EntityCoordinates(grid, first ? 6.5f : -2.5f, 0.5f));
            Straighten(mob, grid);
            if (!first)
                _control.Badge(mob);
            else if (!Prepare(mob))
                shell.WriteError(Loc.GetString("cmd-wg_psion-synthetic", ("name", name)));
            first = false;
        }

        shell.WriteLine(Loc.GetString("cmd-wg_esper_lab-done", ("grid", grid)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return CompletionResult.FromHintOptions(CompletionHelper.SessionNames(players: _players), Loc.GetString("cmd-wg_psion-hint-player"));
    }

    /// <summary>Turns their view to match the room, whichever way the grid they came from lay.</summary>
    private void Straighten(EntityUid mob, EntityUid grid)
    {
        if (!EntityManager.TryGetComponent<InputMoverComponent>(mob, out var mover))
            return;

        mover.RelativeEntity = grid;
        mover.RelativeRotation = Angle.Zero;
        mover.TargetRelativeRotation = Angle.Zero;
        mover.LerpTarget = TimeSpan.Zero;
        EntityManager.Dirty(mob, mover);
    }

    private bool Prepare(EntityUid mob)
    {
        if (_psionics.MakePsion(mob, WGPsionicRanks.Max, "WGPsionicKinesis", "WGPsionicEcho") is not { } ent)
            return false;

        _psionics.GrantKeystone(ent, "WGPsionicTempest");
        _psionics.GrantKeystone(ent, "WGPsionicKingTide");
        _psionics.SetHolds(ent, 6);
        return true;
    }

    /// <summary>The empty room, then everything in it.</summary>
    private EntityUid Build()
    {
        _maps.CreateMap(out var mapId);
        var grid = _maps.CreateGridEntity(mapId);
        _meta.SetEntityName(grid, Loc.GetString("wg-esper-lab-room-name"));
        _hullSweep.MarkTouched(grid, lasting: true);
        var floor = (ContentTileDefinition) _tiles["WGEsperLabCeramic"];
        var test = (ContentTileDefinition) _tiles["WGEsperLabSensitive"];
        var random = new System.Random();
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = -Wide; x <= Wide; x++)
        for (var y = -High; y <= High; y++)
            tiles.Add((new Vector2i(x, y), _turf.GetVariantTile(x > Divider && x < Wide && Math.Abs(y) < High ? test : floor, random)));
        _maps.SetTiles(grid, grid.Comp, tiles);

        EntityManager.EnsureComponent<WGSelfPoweredGridComponent>(grid);
        var air = EntityManager.EnsureComponent<WGFixedAtmosphereComponent>(grid);
        air.Pressure = Atmospherics.OneAtmosphere;
        air.Temperature = Atmospherics.T20C;
        var gravity = EntityManager.EnsureComponent<GravityComponent>(grid);
        gravity.Inherent = true;
        gravity.Enabled = true;
        EntityManager.Dirty(grid, gravity);

        for (var x = -Wide; x <= Wide; x++)
        for (var y = -High; y <= High; y++)
        {
            if (Math.Abs(x) == Wide || Math.Abs(y) == High)
                Put(grid, "WGEsperLabWall", x, y);
            else if (x == Divider && y != 0)
                Put(grid, "WGEsperLabWindow", x, y);
        }

        // Air from the first moment, so nobody arrives in a vacuum.
        _atmos.WgFixGridAtmos(grid);

        _control.Furnish(grid);
        foreach (var (prototype, x, y) in Extras)
        {
            var uid = Put(grid, prototype, x, y);
            if (EntityManager.HasComponent<AnchorableComponent>(uid))
                _transform.AnchorEntity(uid);
            EntityManager.RemoveComponent<AccessReaderComponent>(uid); // As at Lab Control: nobody here carries an ID.
        }

        return grid;
    }

    private EntityUid Put(EntityUid grid, string prototype, int x, int y)
    {
        return EntityManager.SpawnAttachedTo(prototype, new EntityCoordinates(grid, new Vector2(x + 0.5f, y + 0.5f)));
    }
}
