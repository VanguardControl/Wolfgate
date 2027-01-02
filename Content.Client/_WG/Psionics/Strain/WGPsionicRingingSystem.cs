using Content.Client._WG.Noise;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Strain;
using Robust.Client.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Strain;

/// <summary>
/// Ringing ears. After a great power, or field exposure, everything this Esper hears is further off for a minute or
/// two, under a thin note that fades in the first few seconds. A player can turn it off.
/// </summary>
public sealed partial class WGPsionicRingingSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private WGMasterGainSystem _gain = default!;

    private const string Key = "psionics-ringing";

    /// <summary>What is left of the mix while it is at its worst.</summary>
    private const float Muffled = 0.5f;

    /// <summary>Seconds for the world to fall away, and the share of the whole that it takes to come back.</summary>
    private const float Fall = 1.5f;
    private const float Return = 0.4f;

    private static readonly SoundSpecifier Note = new SoundPathSpecifier("/Audio/_WG/Psionics/Strain/ringing.ogg",
        AudioParams.Default.WithVolume(-8f));

    private TimeSpan _heard;

    public override void Shutdown()
    {
        base.Shutdown();
        _gain.Clear(Key);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (!_cfg.GetCVar(WGPsionicsCVars.RingingEars) || !TryComp<WGPsionicRingingComponent>(_player.LocalEntity, out var ringing))
        {
            _gain.Clear(Key);
            return;
        }

        var now = _timing.CurTime;
        _gain.Set(Key, Left((float) (now - ringing.Start).TotalSeconds, (float) (ringing.Until - ringing.Start).TotalSeconds));
        if (_heard == ringing.Start)
            return;

        _heard = ringing.Start;
        if ((now - ringing.Start).TotalSeconds < Fall)
            _audio.PlayGlobal(Note, Filter.Local(), false);
    }

    /// <summary>How much of the mix is left this long into a ringing of this length: 1 is all of it.</summary>
    public static float Left(float at, float whole)
    {
        if (at < 0f || at >= whole)
            return 1f;

        var back = whole * Return;
        var gone = Math.Min(Math.Clamp(at / Fall, 0f, 1f), Math.Clamp((whole - at) / back, 0f, 1f));
        return MathHelper.Lerp(1f, Muffled, gone);
    }
}
