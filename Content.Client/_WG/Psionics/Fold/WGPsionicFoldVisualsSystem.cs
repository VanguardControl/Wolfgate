using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;

namespace Content.Client._WG.Psionics.Fold;

/// <summary>Draws Fold's rifts and Seams.</summary>
public sealed partial class WGPsionicFoldVisualsSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    private WGPsionicFoldOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new WGPsionicFoldOverlay();
        _overlays.AddOverlay(_overlay);
        Subs.CVar(_cfg, CCVars.ReducedMotion, reduced => _overlay.Still = reduced, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }
}
