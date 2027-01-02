using System.Numerics;
using Content.Shared._WG.Psionics.Anomaly;
using Content.Shared._WG.Psionics.Undertow;
using Robust.Server.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._WG.Psionics.Anomaly;

/// <summary>The anomaly going by underneath a shrine, a little to one side of it, where the water shows only part of it.</summary>
public sealed partial class WGFieldAnomalySystem
{
    /// <summary>How far short of the shrine it is put, and how far past it is sent, in tiles: both out of sight of whoever is there.</summary>
    private const float PassFrom = 40f;
    private const float PassTo = 100f;

    /// <summary>How far to one side its middle goes by, in tiles.</summary>
    private const float PassNearest = 3.8f;
    private const float PassFurthest = 5.2f;

    /// <summary>How near an Esper can be and see it, half its length and half their screen counted.</summary>
    private const float SightRange = 48f;

    /// <summary>
    /// Has the anomaly go by underneath a place and on its way. False if there is none on that map, somebody can see it
    /// where it is now, a storyteller holds it or a hostile encounter is too near.
    /// </summary>
    public bool TryPassUnder(MapCoordinates place)
    {
        if (Find(place.MapId) is not { } uid || !TryComp<WGFieldAnomalyComponent>(uid, out var anomaly) || anomaly.Held || anomaly.Passing || Seen(uid))
            return false;

        _threats.Clear();
        GatherThreats(place.MapId, _threats);
        if (Nearest(place.Position, _threats, out _) < _cfg.GetCVar(WGFieldAnomalyCVars.KeepClear))
            return false;

        PassUnder((uid, anomaly), place);
        return true;
    }

    /// <summary>Sends the anomaly by underneath a place whatever it was doing, for a storyteller. Makes one if there is none.</summary>
    public void SendUnder(MapCoordinates place)
    {
        var uid = Find(place.MapId) ?? Spawn(Proto, place);
        PassUnder((uid, Comp<WGFieldAnomalyComponent>(uid)), place);
    }

    private void PassUnder(Entity<WGFieldAnomalyComponent> ent, MapCoordinates place)
    {
        var anomaly = ent.Comp;
        anomaly.Heading = _random.NextAngle();
        var way = anomaly.Heading.ToVec();
        var aside = _random.NextFloat(PassNearest, PassFurthest) * (_random.Prob(0.5f) ? 1f : -1f);
        var middle = place.Offset(new Vector2(-way.Y, way.X) * aside);
        Place(ent, middle.Offset(way * -PassFrom));
        anomaly.Held = false;
        anomaly.Passing = true;
        anomaly.Target = middle.Position + way * PassTo;

        // It comes without a word: they see it or they don't.
        _psions.Clear();
        _lookup.GetEntitiesInRange(place, SightRange, _psions);
        foreach (var psion in _psions)
        {
            anomaly.Pressed.Add(psion);
        }
    }

    /// <summary>Whether an Esper with Sense on is near enough to see the anomaly.</summary>
    private bool Seen(EntityUid anomaly)
    {
        var at = _transform.GetMapCoordinates(anomaly);
        var looking = EntityQueryEnumerator<WGPsionicLookingComponent, TransformComponent>();
        while (looking.MoveNext(out _, out var xform))
        {
            if (InSight(at, xform))
                return true;
        }

        return false;
    }

    private bool InSight(MapCoordinates anomaly, TransformComponent xform)
    {
        return xform.MapID == anomaly.MapId && (_transform.GetWorldPosition(xform) - anomaly.Position).LengthSquared() < SightRange * SightRange;
    }

    /// <summary>
    /// Sends it to an Esper with Sense on before its middle is near. It is far longer than the range things are sent at, and
    /// would come out of nowhere with its nose already past them. Runs beside other sessions' work, so it only reads.
    /// </summary>
    private void OnExpandPvs(Entity<WGPsionicLookingComponent> ent, ref ExpandPvsEvent args)
    {
        var xform = Transform(ent);
        if (Find(xform.MapID) is not { } anomaly || !InSight(_transform.GetMapCoordinates(anomaly), xform))
            return;

        args.Entities ??= new List<EntityUid>();
        args.Entities.Add(anomaly);
    }
}
