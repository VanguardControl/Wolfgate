using System.Numerics;
using Content.Shared._FarHorizons.StarSystem.Helpers;
using Content.Shared._FarHorizons.StarSystem.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._FarHorizons.StarSystem;

public abstract partial class SharedStarSystemMapSystem
{
    /// <summary>A star and nothing else, for a map that has no star system, as the sector of a debug round. Its star is too far off to be seen.</summary>
    private static readonly ProtoId<StarSystemPrototype> WgBareSystem = "WGSystemBare";
    private static readonly Vector2 WgBareStar = new(-200000f, 200000f);

    /// <summary>The star system a map has. Without one it has the bare one while a planet has been added to it, or that would have no sky to hang in.</summary>
    public static ProtoId<StarSystemPrototype>? WgSystemOf(StarSystemMapComponent map)
    {
        if (map.System == null && map.WgExtraPlanets.Count > 0)
            return WgBareSystem;

        return map.System;
    }

    /// <summary>Builds a star system that may be the bare one.</summary>
    public PlanetarySystem? WgBuild(ProtoId<StarSystemPrototype> id)
    {
        var system = BuildPlanetarySystem(id);
        if (system != null && id == WgBareSystem)
            system.Star.Position = WgBareStar;

        return system;
    }

    /// <summary>A map's star system with the planets added to it since.</summary>
    protected PlanetarySystem? WgBuildWithExtras(StarSystemMapComponent map)
    {
        if (WgSystemOf(map) is not { } id || WgBuild(id) is not { } system)
            return null;

        foreach (var extra in map.WgExtraPlanets)
        {
            if (_protoMan.TryIndex(extra.Type, out var type))
                system.Planets.Add(new Planet(type, _protoMan, extra.Position));
        }

        return system;
    }
}
