using Content.Client._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared.CCVar;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cathedral.World;

/// <summary>The Shard's breath and its bell for whoever is round it and not on it, softer the further off they are.</summary>
public sealed partial class WGCathedralAfarSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private WGCathedralBreathSystem _breath = default!;
    [Dependency] private WGCathedralSongSystem _song = default!;

    private readonly EntityUid?[] _playing = new EntityUid?[WGCathedralBreathSystem.Sounds.Length];

    /// <summary>The breath in which each was last begun.</summary>
    private readonly long[] _began = new long[WGCathedralBreathSystem.Sounds.Length];
    private float _volume = 1f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(WGCathedralSongSystem));
        Subs.CVar(_config, CCVars.AmbienceVolume, value => _volume = value, true);
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var now = _timing.CurTime;
        for (var i = 0; i < _playing.Length; i++)
        {
            var sound = WGCathedralBreathSystem.Sounds[i];
            var (breath, into) = WGCathedralBreathSystem.Began(sound.At, now);
            var gain = _song.Afar is { } heard && (sound.At >= WGCathedralBreath.Stroke ? heard.Rings : heard.Breathes)
                ? heard.Near * _volume / CCVars.AmbienceVolume.DefaultValue
                : 0f;
            // Asked for as soon as it may be heard, so that it has been read by the time it starts.
            if (_song.Afar != null && !_breath.IsRead(i) || gain <= 0.001f || into >= sound.Length)
            {
                _playing[i] = _audio.Stop(_playing[i]);
                continue;
            }

            var volume = sound.Afar + SharedAudioSystem.GainToVolume(gain);
            if (_playing[i] is { } playing && !TerminatingOrDeleted(playing))
            {
                _audio.SetVolume(playing, volume);
                continue;
            }

            if (_began[i] == breath + 1)
                continue;

            _began[i] = breath + 1;
            var param = AudioParams.Default.WithVolume(volume).WithPlayOffset((float) into);
            _playing[i] = _audio.PlayGlobal(new SoundPathSpecifier(sound.Path), Filter.Local(), false, param)?.Entity;
        }
    }
}
