using Robust.Client.Audio;
using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.Client._WG.Noise;

/// <summary>
/// The one place Wolfgate turns the whole mix down for a listener. Each effect sets a factor under its own key and the
/// factors multiply, so a silence, a dulled band and a psion's tell can overlap without undoing each other.
/// </summary>
public sealed partial class WGMasterGainSystem : EntitySystem
{
    [Dependency] private IAudioManager _audio = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    private readonly Dictionary<string, float> _factors = new();
    private bool _lowered;

    /// <summary>Sets one effect's share of the volume: 1 leaves it alone, 0 mutes everything.</summary>
    public void Set(string key, float factor)
    {
        if (factor >= 0.999f)
            _factors.Remove(key);
        else
            _factors[key] = Math.Max(0f, factor);
    }

    public void Clear(string key)
    {
        _factors.Remove(key);
    }

    /// <summary>What the player's own volume is multiplied by right now.</summary>
    public float Factor()
    {
        var factor = 1f;
        foreach (var value in _factors.Values)
        {
            factor *= value;
        }

        return factor;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        // With nothing asking, the mix is left alone, so other systems that set it keep working.
        var factor = Factor();
        if (factor >= 0.999f && !_lowered)
            return;

        _lowered = factor < 0.999f;
        var gain = _cfg.GetCVar(CVars.AudioMasterVolume) * factor;
        if (!MathHelper.CloseTo(gain, _audio.BaseGain))
            _audio.SetMasterGain(gain);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _factors.Clear();
        if (_lowered)
            _audio.SetMasterGain(_cfg.GetCVar(CVars.AudioMasterVolume));
    }
}
