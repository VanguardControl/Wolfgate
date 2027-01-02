using Content.Shared._WG.Psionics;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Player;

namespace Content.Client._WG.Psionics.Breach;

/// <summary>Breaks an Esper's own view for a moment on the first severe burn. Nobody else sees it.</summary>
public sealed partial class WGPsionicBreachSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    private static readonly SoundSpecifier Crack = new SoundPathSpecifier("/Audio/Effects/glass_crack3.ogg",
        AudioParams.Default.WithVolume(-6f).WithPitchScale(0.7f));

    private WGPsionicBreachOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGPsionicBreachEvent>(_ => Play());
        _overlay = new WGPsionicBreachOverlay();
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }

    /// <summary>Plays the flash for this player, slowed down if asked, unless they have turned such effects off.</summary>
    public void Play(float slow = 1f)
    {
        if (!_cfg.GetCVar(WGPsionicsCVars.TellVisual))
            return;

        _overlay.Start(_cfg.GetCVar(CCVars.ReducedMotion), slow);
        _audio.PlayGlobal(Crack, Filter.Local(), false);
    }
}
