using System.Numerics;
using Content.Shared._FarHorizons.StarSystem;
using Content.Shared._FarHorizons.StarSystem.Helpers;
using Content.Shared._FarHorizons.StarSystem.Prototypes;
using Content.Shared._WG.Cathedral.World;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._FarHorizons.StarSystem;

public sealed partial class StarSystemMapSystem
{
    /// <summary>Adds a planet to a map mid-round, drawn and pinned like the system's own. The caller registers what is under it.</summary>
    public EntityUid WgAddPlanet(Entity<StarSystemMapComponent> map, ProtoId<PlanetTypePrototype> type, Vector2 at)
    {
        var body = SpawnAttachedTo(Planet.PLANET_ENTITY, new EntityCoordinates(map, at));
        _metadata.SetEntityName(body, _protoMan.Index(type).Name);
        WgPinBody(map, body, at);
        _pvs.AddGlobalOverride(body);

        map.Comp.WgExtraPlanets.Add(new WGExtraPlanet(type, at));
        map.Comp.StarSystem = WgBuildWithExtras(map.Comp);
        Dirty(map);
        return body;
    }

    /// <summary>Takes an added planet off its map again. Its body must have let go of its network first, or the world on it is deleted with it.</summary>
    public void WgRemovePlanet(Entity<StarSystemMapComponent> map, EntityUid body, Vector2 at)
    {
        map.Comp.WgExtraPlanets.RemoveAll(extra => extra.Position == at);
        map.Comp.StarSystem = WgBuildWithExtras(map.Comp);
        Dirty(map);
        Del(body);
    }
}
