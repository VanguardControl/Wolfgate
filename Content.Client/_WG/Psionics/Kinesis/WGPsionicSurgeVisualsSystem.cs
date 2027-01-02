using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Kinesis;

/// <summary>Keeps the overlay that draws Surge and Ebb, and notes when each wave came into view.</summary>
public sealed partial class WGPsionicSurgeVisualsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private WGPsionicSurgeOverlay? _overlay;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicSurgeComponent, ComponentStartup>(OnStartup);
        Subs.CVar(_cfg, CCVars.ReducedMotion, _ => SetStill());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        if (_overlay != null)
            _overlays.RemoveOverlay(_overlay);
    }

    private void OnStartup(Entity<WGPsionicSurgeComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.Seen = _timing.RealTime;
        if (_overlay != null)
            return;

        _overlay = new WGPsionicSurgeOverlay(EntityManager, _proto, _timing);
        _overlays.AddOverlay(_overlay);
        SetStill();
    }

    private void SetStill()
    {
        if (_overlay != null)
            _overlay.Still = _cfg.GetCVar(CCVars.ReducedMotion);
    }
}
