using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;

namespace Content.Client._WG.Psionics.Mend;

/// <summary>Draws every Harbour in sight, for everybody.</summary>
public sealed partial class WGPsionicHarbourViewSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IOverlayManager _overlays = default!;

    private WGPsionicHarbourOverlay _harbour = default!;

    public override void Initialize()
    {
        base.Initialize();
        _harbour = new WGPsionicHarbourOverlay();
        _overlays.AddOverlay(_harbour);
        Subs.CVar(_cfg, CCVars.ReducedMotion, reduced => _harbour.Still = reduced, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_harbour);
    }
}
