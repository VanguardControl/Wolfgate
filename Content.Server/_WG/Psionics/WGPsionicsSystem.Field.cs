using Content.Server._WG.Defcon;
using Content.Server._WG.Lattice;
using Content.Shared._WG.Defcon;
using Content.Shared._WG.Psionics;
using Robust.Shared.Map;

namespace Content.Server._WG.Psionics;

/// <summary>
/// The field: strongest on Central, weaker with each Lattice band outward and with each anchor lost, stronger near the
/// anomaly. It sets how fast a psion draws and how much noise they can stand.
/// </summary>
public sealed partial class WGPsionicsSystem
{
    [Dependency] private WGLatticeSystem _lattice = default!;
    [Dependency] private WGDefconSystem _defcon = default!;

    /// <summary>The field can be pushed this far above its strength on Central, and no further.</summary>
    private const float FieldMax = 2f;

    /// <summary>The field's strength where someone stands. 1 is Central with every anchor standing.</summary>
    public float Field(EntityUid uid)
    {
        var strength = 1f;
        var sector = MapCoordinates.Nullspace;
        if (_lattice.TryLocate(uid, out var band, out var depth, out var integrity, out sector))
            strength = FieldStrength(band + depth, integrity);

        var ev = new WGPsionicFieldEvent(uid, sector, strength);
        RaiseLocalEvent(ref ev);
        return Math.Clamp(ev.Strength, _cfg.GetCVar(WGPsionicsCVars.FieldFloor), FieldMax);
    }

    /// <summary>The field from the Lattice alone: how far out through the bands, and how much of the Lattice holds.</summary>
    public float FieldStrength(float bands, float integrity)
    {
        var falloff = _cfg.GetCVar(WGPsionicsCVars.FieldBandFalloff);
        var anchorFloor = Math.Clamp(_cfg.GetCVar(WGPsionicsCVars.FieldAnchorFloor), 0f, 1f);
        var byBand = Math.Max(0f, 1f - falloff * Math.Max(0f, bands));
        var byAnchors = anchorFloor + (1f - anchorFloor) * Math.Clamp(integrity, 0f, 1f);
        return byBand * byAnchors;
    }

    /// <summary>Whether something aboard a grid keeps the whole hull too loud for the field: nothing can be drawn, sunk into or reached there.</summary>
    public bool GridIsLoud(EntityUid grid)
    {
        var ev = new WGPsionicGridLoudEvent(grid);
        RaiseLocalEvent(ref ev);
        return ev.Loud;
    }

    /// <summary>The sector's mood as noise: a little more everywhere for each DEFCON step below 5.</summary>
    public float DefconNoise()
    {
        if (!_cfg.GetCVar(DefconCVars.Enabled))
            return 0f;

        return Math.Max(0, WGDefconTracker.Calmest - _defcon.Level) * _cfg.GetCVar(WGPsionicsCVars.DefconNoise);
    }
}

/// <summary>
/// Raised broadcast when the field's strength at someone's place is worked out. <see cref="Sector"/> is where they are
/// on the sector map, or nullspace if no Lattice reaches them. Whatever bends the field (the anomaly, a storyteller)
/// changes <see cref="Strength"/>.
/// </summary>
[ByRefEvent]
public record struct WGPsionicFieldEvent(EntityUid Uid, MapCoordinates Sector, float Strength);

/// <summary>Raised broadcast to ask whether a grid is kept loud, as by a running white-noise generator. Whatever does it sets <see cref="Loud"/>.</summary>
[ByRefEvent]
public record struct WGPsionicGridLoudEvent(EntityUid Grid)
{
    public bool Loud;
}
