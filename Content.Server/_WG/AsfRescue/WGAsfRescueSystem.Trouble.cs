using System.Linq;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.AsfRescue;
using Content.Shared.Station.Components;
using Robust.Server.Player;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.AsfRescue;

public sealed partial class WGAsfRescueSystem
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedMapSystem _maps = default!;

    /// <summary>Where forward thrust sits in a shuttle's linear thrust table.</summary>
    private const int ForwardThrust = 2;
    /// <summary>The share of a ship's tiles without air from which its hull counts as open to space.</summary>
    private const float OpenHull = 0.25f;

    /// <summary>Reads what is wrong with a ship. Trouble counts towards the call only while the call stands.</summary>
    private void Read(EntityUid ship, Call call)
    {
        call.Now = Trouble(ship, call);
        if (call.Ended != null)
            return;

        call.Seen |= call.Now;
        call.ToFix |= call.Now & WGShipTrouble.Fixable;
        call.Away |= !NearHome(ship);
    }

    private WGShipTrouble Trouble(EntityUid ship, Call call)
    {
        var found = WGShipTrouble.None;
        var status = _status.Summarize(ship);
        // A few sheets in an empty generator don't get anybody home: once out, a ship needs a little more to be in fuel.
        if (status.Fuel.Emergency || (call.Now & WGShipTrouble.Fuel) != 0 && status.Fuel.Critical)
            found |= WGShipTrouble.Fuel;
        if (!HelmPowered(ship))
            found |= WGShipTrouble.Power;
        if (TryComp<ShuttleComponent>(ship, out var shuttle) && shuttle.LinearThrust[ForwardThrust] <= 0f)
            found |= WGShipTrouble.Engines;
        if (status.FireTiles > 0)
            found |= WGShipTrouble.Fire;
        if (TryComp<MapGridComponent>(ship, out var grid)
            && status.VentedTiles > _maps.GetAllTiles(ship, grid).Count() * OpenHull)
            found |= WGShipTrouble.Hull;

        foreach (var (body, person) in call.People)
        {
            if (TerminatingOrDeleted(body) || _mobs.IsDead(body))
                continue;
            if (_mobs.IsCritical(body))
            {
                person.Hurt = true;
                found |= WGShipTrouble.Injured;
            }
            else if (person.Hurt)
                person.Recovered = true;
        }

        return found;
    }

    /// <summary>Whether a helm aboard has power. A ship without a helm has none to lose.</summary>
    private bool HelmPowered(EntityUid ship)
    {
        var any = false;
        var helms = EntityQueryEnumerator<ShuttleConsoleComponent, ApcPowerReceiverComponent, TransformComponent>();
        while (helms.MoveNext(out _, out _, out var power, out var xform))
        {
            if (xform.GridUid != ship)
                continue;
            if (power.Powered)
                return true;
            any = true;
        }

        return !any;
    }

    /// <summary>Whether a ship lies at a main station or close by.</summary>
    private bool NearHome(EntityUid ship)
    {
        var at = _transform.GetMapCoordinates(ship);
        foreach (var home in Homes())
        {
            if (!TryComp<StationDataComponent>(home, out var data))
                continue;
            foreach (var uid in data.Grids)
            {
                if (TryComp<MapGridComponent>(uid, out var grid) && Transform(uid).MapID == at.MapId
                    && _transform.GetWorldMatrix(uid).TransformBox(grid.LocalAABB).Enlarged(AwayRange).Contains(at.Position))
                    return true;
            }
        }

        return false;
    }
}
