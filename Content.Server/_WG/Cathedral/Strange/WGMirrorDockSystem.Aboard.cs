using System.Linq;
using System.Numerics;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared.Ghost;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>The crew of the ship as it is sung, dressed as they are now. Each goes when the real one comes in.</summary>
public sealed partial class WGMirrorDockSystem
{
    /// <summary>How many of them there are at most, and tiles from the door that they keep.</summary>
    private const int MostAboard = 4;
    private const float FromDoor = 4f;

    /// <summary>Lamps that are on in her at most, and tiles between two of them.</summary>
    private const int MostLamps = 10;
    private const float LampsApart = 4f;

    private static readonly EntProtoId Double = "WGCathedralSungDouble", Lamp = "WGCathedralSungShipLamp";
    private static readonly Vector2i[] Steps = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };
    private static readonly TimeSpan LooksEvery = TimeSpan.FromSeconds(0.5);

    [Dependency] private TurfSystem _turf = default!;

    private readonly List<EntityUid> _aboard = new();
    private TimeSpan _nextLook;

    /// <summary>Those who are aboard as it is sung.</summary>
    public IReadOnlyList<EntityUid> Aboard => _aboard;

    /// <summary>Puts the crew about her deck, away from the door.</summary>
    private void Crew(Entity<WGMirrorShipComponent, MapGridComponent> ship, WGMirroredShip like)
    {
        _aboard.Clear();
        var door = ship.Comp1.Door is { } entry && !TerminatingOrDeleted(entry) ? Transform(entry).LocalPosition : ship.Comp2.LocalAABB.Center;
        var free = _maps.GetAllTiles(ship, ship.Comp2).Select(tile => tile.GridIndices)
            .Where(tile => IsFree(ship, tile) && (tile + new Vector2(0.5f, 0.5f) - door).Length() >= FromDoor && Steps.Any(step => IsFree(ship, tile + step))).ToList();
        foreach (var (_, mob) in _world.Visitors())
        {
            if (_aboard.Count >= MostAboard || free.Count == 0)
                return;

            // A ghost has their name as well, and only looks like one.
            if (HasComp<GhostComponent>(mob) || !like.Crew.Contains(Name(mob)))
                continue;

            var one = SpawnAttachedTo(Double, new EntityCoordinates(ship, _random.PickAndTake(free) + new Vector2(0.5f, 0.5f)));
            var twin = Comp<WGSungDoubleComponent>(one);
            twin.Of = mob;
            Dirty(one, twin);
            _transform.SetLocalRotation(one, ((Vector2) _random.Pick(Steps)).ToWorldAngle());
            _aboard.Add(one);
        }
    }

    /// <summary>Her lamps are on as it is sung, some of them.</summary>
    private void Light(List<(EntityCoordinates At, Angle Turn)> lamps)
    {
        var lit = new List<Vector2>();
        foreach (var (at, turn) in lamps)
        {
            if (lit.Count >= MostLamps)
                return;

            if (lit.Any(other => (other - at.Position).Length() < LampsApart))
                continue;

            _transform.SetLocalRotation(SpawnAttachedTo(Lamp, at), turn);
            lit.Add(at.Position);
        }
    }

    private bool IsFree(Entity<WGMirrorShipComponent, MapGridComponent> ship, Vector2i tile)
    {
        return _maps.TryGetTileRef(ship, ship.Comp2, tile, out var at) && !at.Tile.IsEmpty && !_turf.IsTileBlocked(ship, tile, CollisionGroup.MobMask, ship.Comp2);
    }

    /// <summary>Whoever has met themselves is there once. The others go on with what they are doing.</summary>
    private void Mind(TimeSpan now)
    {
        if (_aboard.Count == 0 || now < _nextLook)
            return;

        _nextLook = now + LooksEvery;
        for (var i = _aboard.Count - 1; i >= 0; i--)
        {
            var one = _aboard[i];
            if (TerminatingOrDeleted(one) || !TryComp<WGSungDoubleComponent>(one, out var twin))
            {
                _aboard.RemoveAt(i);
                continue;
            }

            var xform = Transform(one);
            if (twin.Of is not { } of || TerminatingOrDeleted(of) || Transform(of).GridUid == xform.ParentUid)
            {
                _aboard.RemoveAt(i);
                QueueDel(one);
                continue;
            }

            if (!_random.Prob(0.12f) || !TryComp<WGMirrorShipComponent>(xform.ParentUid, out var mirror) || !TryComp<MapGridComponent>(xform.ParentUid, out var grid))
                continue;

            var step = _random.Pick(Steps);
            _transform.SetLocalRotation(one, ((Vector2) step).ToWorldAngle());
            var to = xform.LocalPosition.Floored() + step;
            if (_random.Prob(0.6f) && IsFree((xform.ParentUid, mirror, grid), to))
                _transform.SetLocalPosition(one, to + new Vector2(0.5f, 0.5f));
        }
    }
}
