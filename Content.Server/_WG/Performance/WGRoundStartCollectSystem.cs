using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Robust.Shared.Configuration;

namespace Content.Server._WG.Performance;

/// <summary>Server cvars for <see cref="WGRoundStartCollectSystem"/>.</summary>
[CVarDefs]
public sealed class WGRoundStartCollectCVars
{
    /// <summary>Whether the tick a round starts in also runs a full garbage collection.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.gc.round_start_collect", true, CVar.SERVERONLY);
}

/// <summary>
/// Collects what building a round left behind in the tick the round starts, which is long anyway. Left alone, the runtime
/// stops the server for it at a time of its own choosing in the round's first minutes.
/// </summary>
public sealed partial class WGRoundStartCollectSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private GameTicker _ticker = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundStartedEvent>(OnRoundStarted);
    }

    private void OnRoundStarted(RoundStartedEvent args)
    {
        if (_ticker.DummyTicker || !_cfg.GetCVar(WGRoundStartCollectCVars.Enabled))
            return;

        var before = GC.GetTotalPauseDuration();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: false);
        Log.Info($"Collected garbage at the round's start in {(GC.GetTotalPauseDuration() - before).TotalMilliseconds:F0} ms.");
    }
}
