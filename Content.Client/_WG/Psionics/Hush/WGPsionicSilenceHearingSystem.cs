using Content.Client._WG.Noise;
using Content.Shared._WG.Psionics.Hush;
using Content.Shared.CCVar;
using Robust.Client.Audio;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Audio.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Map;

namespace Content.Client._WG.Psionics.Hush;

/// <summary>
/// The client's half of a silence: whoever stands in one hears nothing, a sound made inside one is not heard outside
/// it, and each is drawn as a faint hex shell in its psion's colour.
/// </summary>
public sealed partial class WGPsionicSilenceHearingSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGMasterGainSystem _gain = default!;

    private const string GainKey = "psionics-silence";

    private readonly List<(MapCoordinates At, float Radius)> _fields = new();
    private WGPsionicSilenceOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(AudioSystem));
        _overlay = new WGPsionicSilenceOverlay();
        _overlays.AddOverlay(_overlay);
        Subs.CVar(_cfg, CCVars.ReducedMotion, reduced => _overlay.Still = reduced, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
        _gain.Clear(GainKey);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_player.LocalEntity is { } local && HasComp<WGPsionicSilencedComponent>(local))
            _gain.Set(GainKey, 0f);
        else
            _gain.Clear(GainKey);

        _fields.Clear();
        var fields = EntityQueryEnumerator<WGPsionicSilenceComponent, TransformComponent>();
        while (fields.MoveNext(out var uid, out var silence, out var xform))
        {
            _fields.Add((_transform.GetMapCoordinates(uid, xform), silence.Radius));
        }

        if (_fields.Count == 0)
            return;

        // The audio system sets each source's gain every frame; this runs after it and turns down those inside.
        var sources = EntityQueryEnumerator<AudioComponent, TransformComponent>();
        while (sources.MoveNext(out var uid, out var audio, out var xform))
        {
            if (audio.Global || xform.MapID == MapId.Nullspace)
                continue;

            var at = _transform.GetMapCoordinates(uid, xform);
            foreach (var (centre, radius) in _fields)
            {
                if (centre.MapId != at.MapId || (centre.Position - at.Position).LengthSquared() > radius * radius)
                    continue;

                audio.Gain = 0f;
                break;
            }
        }
    }
}
