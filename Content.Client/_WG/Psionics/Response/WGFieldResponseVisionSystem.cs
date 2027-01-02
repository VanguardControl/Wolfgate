using Content.Client._WG.Noise;
using Content.Shared._WG.DarkFlash;
using Content.Shared._WG.Psionics.Response;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Response;

/// <summary>Plays the visual and audio effects of a field response.</summary>
public sealed partial class WGFieldResponseVisionSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private WGMasterGainSystem _gain = default!;

    private const string GainKey = "psionics-response";

    /// <summary>Seconds for the sound to fall away, and to come back.</summary>
    private const float Fall = 0.3f;
    private const float Rise = 1.2f;

    private WGFieldResponseVisionOverlay _overlay = default!;
    private TimeSpan _quietStart;
    private float _quietSeconds;
    private float _quietFloor = 1f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGFieldResponseVisionEvent>(OnVision);
        SubscribeNetworkEvent<WGFieldResponsePresenceEvent>(OnPresence);
        _overlay = new WGFieldResponseVisionOverlay();
        _overlays.AddOverlay(_overlay);
        Subs.CVar(_cfg, CCVars.ReducedMotion, reduced => _overlay.Still = reduced, true);
        Subs.CVar(_cfg, DarkFlashCVars.Enabled, dark => _overlay.Dark = dark, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
        _gain.Clear(GainKey);
    }

    private void OnVision(WGFieldResponseVisionEvent ev)
    {
        if (ev.Kind == WGFieldResponseVisionKind.Silence)
        {
            _overlay.Silence(ev.Seconds, Loc.GetString("wg-response-be-silent-first"), Loc.GetString("wg-response-be-silent-second"));
            Quiet(ev.Seconds, 0f);
            return;
        }

        _overlay.Eyes(ev.Seconds, ev.Line);
        Quiet(ev.Seconds, 0.3f);
    }

    private void OnPresence(WGFieldResponsePresenceEvent ev)
    {
        switch (ev.Strength)
        {
            case WGFieldResponsePresence.Doubt:
                _overlay.Veil(ev.Seconds, 0.4f, null);
                Quiet(ev.Seconds, 0.6f);
                break;
            case WGFieldResponsePresence.Hush:
                _overlay.Veil(ev.Seconds, 0.7f, ev.Line);
                Quiet(ev.Seconds, 0.25f);
                break;
            default:
                _overlay.Veil(ev.Seconds, 1f, ev.Line);
                _overlay.Eyes(Math.Max(2f, ev.Seconds - 3f), null, 0.5f);
                Quiet(ev.Seconds, 0.03f);
                break;
        }
    }

    /// <summary>Takes the sound down to <paramref name="floor"/> of the mix for this long. A deeper quiet still running is left alone.</summary>
    private void Quiet(float seconds, float floor)
    {
        var left = _quietSeconds - (float) (_timing.RealTime - _quietStart).TotalSeconds;
        if (left > 0f && _quietFloor < floor)
            return;

        _quietStart = _timing.RealTime;
        _quietSeconds = seconds;
        _quietFloor = floor;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var t = (float) (_timing.RealTime - _quietStart).TotalSeconds;
        var factor = 1f;
        if (t >= 0f && t < _quietSeconds + Rise)
        {
            var down = Math.Clamp(t / Fall, 0f, 1f);
            var up = Math.Clamp((t - _quietSeconds) / Rise, 0f, 1f);
            factor = MathHelper.Lerp(MathHelper.Lerp(1f, _quietFloor, down), 1f, up);
        }

        _gain.Set(GainKey, factor);
    }
}
