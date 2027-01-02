using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.Performance;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Shared._WG.Cathedral.People;

/// <summary>What the Shard does with a visitor's footsteps: they are louder on the stroke, and with enough Drift in their head they fall on the beat.</summary>
public sealed partial class WGFootfallSystem : EntitySystem
{
    /// <summary>Drift from which the steps wait for the beat, whatever the legs do.</summary>
    private const float OnTheBeat = 45f;

    /// <summary>Seconds from one beat to the next. The pilgrims walk by the same.</summary>
    public const double Beat = 0.5;

    /// <summary>How much louder a step is on the stroke, and how many tiles it carries then.</summary>
    private const float Louder = 6f, Carries = 14f;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedWGLightSoundSystem _light = default!;

    /// <summary>The steps that wait, and the beat each is for.</summary>
    private readonly List<(long Beat, EntityUid Who, SoundSpecifier Sound, AudioParams Audio)> _waiting = new();

    /// <summary>Gives a step the sound it has here. Whether that comes later than the foot does.</summary>
    public bool Holds(EntityUid uid, SoundSpecifier sound, ref AudioParams audio)
    {
        if (!TryComp<WGCathedralLayerComponent>(Transform(uid).MapUid, out var layer) || HasComp<WGChoirMemberComponent>(uid))
            return false;

        var now = _timing.CurTime;
        if (layer.Held(now))
        {
            audio = audio.AddVolume(Louder).WithMaxDistance(MathF.Max(audio.MaxDistance, Carries));
            return false;
        }

        if ((CompOrNull<WGDriftComponent>(uid)?.MindLevel ?? 0) * WGDriftComponent.LevelStep < OnTheBeat)
            return false;

        // One for each beat, however quick they are.
        var beat = (long) Math.Ceiling(now.TotalSeconds / Beat);
        if (_timing.IsFirstTimePredicted && !_waiting.Exists(step => step.Who == uid && step.Beat == beat))
            _waiting.Add((beat, uid, sound, audio));
        return true;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_net.IsServer)
            Fall();
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        Fall();
    }

    private void Fall()
    {
        var now = _timing.CurTime.TotalSeconds / Beat;
        for (var i = _waiting.Count - 1; i >= 0; i--)
        {
            var step = _waiting[i];
            if (step.Beat > now)
                continue;

            _waiting.RemoveAt(i);
            if (TerminatingOrDeleted(step.Who))
                continue;

            // Each hears their own from their own client.
            if (_net.IsServer)
                _light.PlayPredicted(step.Sound, step.Who, step.Who, step.Audio);
            else
                _audio.PlayEntity(step.Sound, Filter.Local(), step.Who, false, step.Audio);
        }
    }
}
