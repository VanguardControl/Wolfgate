using System.Numerics;
using Content.Shared._FarHorizons.StarSystem.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.World;

/// <summary>A planet put on a sector map mid-round, beside those its star system has.</summary>
[Serializable, NetSerializable]
public readonly record struct WGExtraPlanet(ProtoId<PlanetTypePrototype> Type, Vector2 Position);
