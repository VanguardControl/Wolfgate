using System.Linq;
using System.Numerics;
using Content.Server._WG.PlanetPois;
using Content.Server._WG.Waypoints;
using Content.Server.Chat.Systems;
using Content.Server.Research.Components;
using Content.Shared._WG.Blueprints;
using Content.Shared.Research.Components;
using Robust.Shared.Map;

namespace Content.Server._WG.Blueprints;

/// <summary>What helps a crew find its site and search it, and what tells everyone else.</summary>
public sealed partial class WGBlueprintSystem
{
    [Dependency] private ChatSystem _announcer = default!;
    [Dependency] private WGWaypointSystem _waypoints = default!;

    /// <summary>Metres a derelict's public position is rounded to.</summary>
    private const float SignalRound = 1000f;

    /// <summary>Powered decoding arrays, research data farms included, linked to a console's server.</summary>
    public int CountArrays(EntityUid locator)
    {
        return _research.TryGetClientServer(locator, out var server, out _) ? ServerArrays(server.Value) : 0;
    }

    private int ServerArrays(EntityUid server)
    {
        if (!TryComp<ResearchServerComponent>(server, out var comp))
            return 0;

        var arrays = 0;
        foreach (var client in comp.Clients)
        {
            if (!HasComp<ResearchServerComponent>(client)
                && TryComp<ResearchPointSourceComponent>(client, out var source)
                && _research.CanProduce((client, source)))
                arrays++;
        }

        return arrays;
    }

    /// <summary>Sends an open console its state if its server has more or fewer arrays at work than it shows.</summary>
    private void UpdateArrays()
    {
        var query = AllEntityQuery<WGBlueprintLocatorComponent>();
        while (query.MoveNext(out var uid, out var locator))
        {
            if (_ui.IsUiOpen(uid, WGBlueprintLocatorUiKey.Key)
                && _ui.TryGetUiState<WGBlueprintLocatorState>(uid, WGBlueprintLocatorUiKey.Key, out var shown)
                && TryGetDatabase(uid, out var server, out _) && ServerArrays(server) != shown.Arrays)
                UpdateUi((uid, locator));
        }
    }

    /// <summary>The squares of a hunt's site that arrays have ruled out. None that a shard was hidden in is ever among them.</summary>
    public List<int> RuledOut(WGBlueprintHunt hunt, int arrays)
    {
        return hunt.EmptySquares.Take(WGBlueprintRules.RuledOut(arrays)).ToList();
    }

    /// <summary>
    /// Keeps the site marked on the hunters' own ship, or the payer's for a hunt from a station: on the world's map while
    /// they are there, on the world itself from space. A waypoint the crew deletes stays deleted.
    /// </summary>
    private void MarkWaypoint(WGBlueprintHunt hunt)
    {
        if (hunt.Position.MapId == MapId.Nullspace || hunt.WaypointTried && hunt.Waypoint == null)
            return;

        // It stays with the ship it was put on, whatever its owner buys next.
        if ((hunt.WaypointTried ? hunt.WaypointShip : FlownShip(hunt)) is not { } ship || TerminatingOrDeleted(ship))
            return;

        hunt.WaypointTried = true;
        hunt.WaypointShip = ship;
        hunt.Waypoint = _waypoints.Place(ship, hunt.Waypoint, Loc.GetString("wg-blueprint-hunt-waypoint"), _contracts.MarkerOnMap(ship, hunt.Position));
    }

    private void DropWaypoint(WGBlueprintHunt hunt)
    {
        if (hunt.Waypoint is { } waypoint && !TerminatingOrDeleted(hunt.WaypointShip))
            _waypoints.Remove(hunt.WaypointShip, waypoint);

        hunt.Waypoint = null;
    }

    /// <summary>Tells the whole sector where a Forgotten hunt's find is, some minutes after the hunters were told.</summary>
    private void SendSignal(EntityUid server, WGBlueprintHunt hunt)
    {
        if (hunt.SignalAt is not { } at || _timing.CurTime < at)
            return;

        hunt.SignalAt = null;
        if (!_cfg.GetCVar(WGBlueprintCVars.PublicSignal))
            return;

        hunt.SignalledAt = _timing.CurTime;
        string text;
        if (SiteOf(hunt) is { } site)
        {
            text = Loc.GetString("wg-blueprint-signal-world", ("site", hunt.Site), ("world", hunt.World));
            if (TryComp<WGPoiSignalComponent>(site.Signal, out var signal) && !signal.Revealed)
                _pois.Reveal((site.Signal, signal), null);
        }
        else
        {
            text = Loc.GetString("wg-blueprint-signal-space", ("x", Rough(hunt.Position.Position.X)), ("y", Rough(hunt.Position.Position.Y)));
        }

        _announcer.DispatchGlobalAnnouncement(text, Loc.GetString("wg-blueprint-signal-sender"), playSound: false, colorOverride: Color.FromHex("#d070ff"));
        UpdateConsoles(server);
    }

    private static int Rough(float value) => (int) (MathF.Round(value / SignalRound) * SignalRound);
}
