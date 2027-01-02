using Content.Server._WG.Blueprints;
using Content.Server.Research.Systems;
using Content.Shared._WG.Blueprints;
using Content.Shared.Anomaly.Components;

namespace Content.Server.Anomaly;

/// <summary>An anomaly in a vessel pays points up to a limit while pattern hunts are on, so it can't buy a tree by itself.</summary>
public sealed partial class AnomalySystem
{
    [Dependency] private ResearchSystem _wgResearch = default!;

    /// <summary>
    /// What a vessel earns from its anomaly in a second, of the value <paramref name="raw"/> the anomaly has now. The limit
    /// counts that value, so a vessel that multiplies it pays more in all.
    /// </summary>
    private int WGVesselPoints(EntityUid anomaly, int raw, float multiplier)
    {
        if (_wgResearch.WGHunting && TryComp<AnomalyComponent>(anomaly, out var comp))
            raw = Math.Min(raw, WGPointsLeft(comp));

        var points = (int) (raw * multiplier);
        _wgResearch.WGCountPoints(WGPointSource.Anomaly, points);
        return points;
    }

    /// <summary>
    /// How much of its value an anomaly may still turn into points. <see cref="AnomalyComponent.PointsEarned"/> goes on past
    /// the limit, as what its core sells for follows it.
    /// </summary>
    private int WGPointsLeft(AnomalyComponent anomaly)
    {
        return Math.Max(0, _configuration.GetCVar(WGBlueprintCVars.AnomalyLimit) - anomaly.PointsEarned);
    }

    /// <summary>Whether a vessel's anomaly has paid all it will.</summary>
    private bool WGIsSpent(EntityUid? anomaly)
    {
        return _wgResearch.WGHunting && TryComp<AnomalyComponent>(anomaly, out var comp) && WGPointsLeft(comp) == 0;
    }
}
