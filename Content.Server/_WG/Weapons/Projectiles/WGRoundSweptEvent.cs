using System.Numerics;
using Robust.Shared.Map;

namespace Content.Server._WG.Weapons.Projectiles;

/// <summary>
/// Broadcast for each stretch a fast round crosses in a tick, up to whatever stops it. It is for what a round passes
/// through, since physics contacts can miss that at such a speed.
/// </summary>
[ByRefEvent]
public readonly record struct WGRoundSweptEvent(MapCoordinates From, Vector2 Travel);
