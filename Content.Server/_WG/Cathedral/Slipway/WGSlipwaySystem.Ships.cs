using System.Linq;
using System.Numerics;
using Content.Server._Mono.ShipRepair;
using Content.Server._WG.Administration.Systems;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Drydock;
using Content.Server._WG.Encounters;
using Content.Shared._Mono.Ships.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.Announcements;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Encounters;
using Content.Shared.Ghost;
using Content.Shared.Mind.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Slipway;

/// <summary>The ships themselves: who she was, how she comes to be at the top, and where she goes from there.</summary>
public sealed partial class WGSlipwaySystem
{
    /// <summary>The steeple's storey that the moorings are on.</summary>
    private const int Top = 4;

    /// <summary>The widest a ship can be to lie there, and names there are for those nobody has lost.</summary>
    private const float Widest = 60f;
    private const int Names = 12;

    /// <summary>The share of the pews that has to be taken for two to go out at once, and how far from the world they are first seen.</summary>
    private const float TwoGo = 0.5f, Nearest = 700f, Farthest = 2200f;

    private const string Raider = "raider";

    private static readonly TimeSpan TryAgain = TimeSpan.FromSeconds(5);
    private static readonly ProtoId<WGEncounterPrototype> Encounter = "WGEncounterCathedralRaider";
    private static readonly ProtoId<VesselPrototype>[] Spare = { "Metis", "Mudskipper" };
    private static readonly EntProtoId Altar = "WGCathedralCandleStand";
    private static readonly Color Theirs = Color.FromHex("#8f7ad8");

    [Dependency] private ShipRepairSystem _repair = default!;
    [Dependency] private GridPowerSystem _power = default!;

    private readonly HashSet<EntityUid> _manned = new();

    /// <summary>Whom they have: the last to be lost this round that they haven't had yet, or one that nobody remembers.</summary>
    private WGEncounterHull Whom(WGSlipwayComponent slip)
    {
        foreach (var lost in _log.Lost())
        {
            if (slip.Found.Contains(lost) || !_proto.TryIndex(lost.Hull, out var hull) || hull.ShuttlePath == default)
                continue;

            // She is somebody's again, or can't be had yet.
            if (!_log.TakeApart(lost))
                continue;

            slip.Found.Add(lost);
            return new WGEncounterHull(lost.Hull, lost.Name);
        }

        return Forgotten(slip);
    }

    private WGEncounterHull Forgotten(WGSlipwayComponent slip)
    {
        return new WGEncounterHull(_random.Pick(Spare), Loc.GetString($"wg-cathedral-slipway-name-{slip.Built % Names + 1}"));
    }

    /// <summary>She is out of the hall. Her file is read a little at a time, and then she is tied up.</summary>
    private void Launch(WGSlipwayComponent slip)
    {
        Load(slip, Whom(slip));
        slip.ComingOurs = _chapels.Turned(Kind);
        slip.Built++;
    }

    private void Load(WGSlipwayComponent slip, WGEncounterHull hull)
    {
        var vessel = _proto.Index(hull.Vessel);
        slip.ComingAs = hull;
        slip.Coming = _loads.Begin(vessel.ShuttlePath, vessel.AddComponents);
        slip.NextTry = TimeSpan.Zero;
    }

    /// <summary>Ties up whoever is on her way to the top, once there is nobody there to see her come.</summary>
    private void Tie(Entity<WGCathedralLandComponent> ground, WGSlipwayComponent slip, TimeSpan now)
    {
        if (slip is not { Coming: { Finished: true } load, ComingAs: { } hull } || now < slip.NextTry)
            return;

        slip.NextTry = now + TryAgain;
        if (load.Grid is { } grid && !TerminatingOrDeleted(grid) && Comp<MapGridComponent>(grid).LocalAABB is var box && MathF.Max(box.Width, box.Height) <= Widest)
        {
            if (AtTheTop(ground) || !ground.Comp.Decks.TryGetValue(Top, out var deck) || TerminatingOrDeleted(deck))
                return;

            // Its place is given from the steeple's own middle, and a ship hangs on the map.
            if (_docking.GetDockingConfig(grid, deck) is { } config && Transform(deck).MapUid is { } map
                && _loads.Place(load, new EntityCoordinates(map, _transform.ToMapCoordinates(config.Coordinates).Position)))
            {
                _shuttles.FTLDock((grid, Transform(grid)), config);
                (slip.Coming, slip.ComingAs) = (null, null);
                Fit(grid, hull, slip.ComingOurs);
                slip.Moored.Add(new WGMooredShip(grid, hull, slip.ComingOurs));
                return;
            }

            // Somebody else lies where she would. She waits for them to go.
            if (_docking.GetDocks(deck).Any(dock => dock.Comp.DockedWith != null))
                return;
        }

        // One that can't lie there is broken up for the next.
        Log.Info($"{hull.Name} ({hull.Vessel}) can't lie at the steeple.");
        if (load.Grid is { } whole)
            _deletes.QueueDel(whole);
        _loads.Abort(load);
        (slip.Coming, slip.ComingAs) = (null, null);
        if (!Spare.Contains(hull.Vessel))
            Load(slip, new WGEncounterHull(_random.Pick(Spare), hull.Name));
    }

    /// <summary>Has a ship ready to fly for whoever has her helm. She can't be sold, nor broken up for her parts.</summary>
    private void Fit(EntityUid grid, WGEncounterHull hull, bool ours)
    {
        _meta.SetEntityName(grid, hull.Name);
        EnsureComp<VesselComponent>(grid).VesselId = hull.Vessel;
        EnsureComp<WGDrydockUnbreakableComponent>(grid);
        _power.SetPower(true, grid, false);
        _work.Commission(grid);
        _repair.GenerateRepairData(grid);
        if (_planner.HoldTiles(grid, 1).FirstOrNull() is { } at)
        {
            var sale = EnsureComp<ShipyardSellConditionComponent>(SpawnAttachedTo(Altar, at));
            sale.BlockSale = true;
            sale.Reason = "wg-cathedral-slipway-no-sale";
        }

        Log.Info($"{hull.Name} ({hull.Vessel}) lies at the steeple, for {(ours ? "the visitors" : "the Choir")}.");
        if (!ours)
            return;

        foreach (var (_, mob, _) in _world.Present())
        {
            if (!_world.IsChoir(mob))
                _world.Show(mob, Loc.GetString("wg-cathedral-slipway-ours", ("ship", hull.Name)), PopupType.Large);
        }
    }

    /// <summary>Whether a visitor is on the steeple's highest deck.</summary>
    private bool AtTheTop(Entity<WGCathedralLandComponent> ground)
    {
        return ground.Comp.Decks.TryGetValue(Top, out var deck)
            && _world.Visitors().Any(visitor => Transform(visitor.Mob).GridUid == deck && !HasComp<GhostComponent>(visitor.Mob) && !_world.Belongs(visitor.Mob));
    }

    /// <summary>Whether a ship is tied up at the steeple, and not only to another ship.</summary>
    private bool IsMoored(Entity<WGCathedralLandComponent> ground, EntityUid grid)
    {
        return _docking.GetDocks(grid).Any(dock => dock.Comp.DockedWith is { } with && Transform(with).GridUid is { } deck && ground.Comp.Decks.ContainsValue(deck));
    }

    /// <summary>Whether nobody who could mind is aboard.</summary>
    private bool IsEmpty(EntityUid grid)
    {
        var minds = EntityQueryEnumerator<MindContainerComponent, TransformComponent>();
        while (minds.MoveNext(out var uid, out var mind, out var xform))
        {
            if (xform.GridUid == grid && (mind.HasMind || HasComp<ActorComponent>(uid)))
                return false;
        }

        _manned.Clear();
        _log.CountInVehicles(_manned);
        return !_manned.Contains(grid);
    }

    /// <summary>While the world is up a moored ship goes out for people, or two when the pews fill. None goes while a visitor is at the moorings.</summary>
    private void Raid(Entity<WGCathedralLandComponent> ground, WGSlipwayComponent slip)
    {
        if (AtTheTop(ground) || !_world.TryGetWorld(out var found) || found.Value.Comp is not { Phase: WGCathedralPhase.Up, Spot: { } spot } world)
            return;

        var go = _pews.Filled >= TwoGo ? 2 : 1;
        for (; go > 0 && slip.Raiders.Count < MostOut; go--)
        {
            if (slip.Moored.Find(ship => !ship.Ours && IsEmpty(ship.Grid)) is not { } next || !Send(slip, next, world.Sector, spot))
                return;
        }
    }

    /// <summary>Sends a ship out. What was at the moorings goes, and she is seen again a way off from the world, under her own name.</summary>
    private bool Send(WGSlipwayComponent slip, WGMooredShip ship, EntityUid sector, Vector2 spot)
    {
        var map = Comp<MapComponent>(sector).MapId;
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var at = spot + _random.NextAngle().ToVec() * _random.NextFloat(Nearest, Farthest);
            if (!_scheduler.IsClearSpace(map, at, 200f, 1500f))
                continue;

            if (!_encounters.TrySpawn(_proto.Index(Encounter), new MapCoordinates(at, map), out var encounter, offBudget: true,
                    hulls: new Dictionary<string, WGEncounterHull> { [Raider] = ship.As }))
                return false;

            slip.Raiders.Add(encounter);
            slip.Moored.Remove(ship);
            _deletes.QueueDel(ship.Grid);
            RaiseNetworkEvent(new WGAnnouncementChipEvent
            {
                Level = WGAnnounceChipLevel.Warning,
                Accent = Theirs,
                Title = Loc.GetString("wg-cathedral-raider-title"),
                Text = Loc.GetString("wg-cathedral-raider-out", ("ship", ship.As.Name)),
                Sender = Loc.GetString("wg-lattice-chip-sender"),
                Duration = 15f,
            });
            Log.Info($"{ship.As.Name} ({ship.As.Vessel}) flies out from the Shard.");
            return true;
        }

        return false;
    }

    /// <summary>Whoever they have taken wakes in the Cells, if there is room there and somebody at the door.</summary>
    private void OnCarriedOff(ref WGAbductCarriedOffEvent args)
    {
        if (args.Handled || !TryGet(out _, out var slip) || !slip.Raiders.Contains(args.Encounter) || _cells.Vacant(args.Prisoner) is not { } cell)
            return;

        args.Handled = true;
        _cells.Imprison(args.Prisoner, cell, true);
    }
}
