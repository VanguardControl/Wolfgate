using Content.Shared._WG.Proteans;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Proteans;

/// <summary>Plays a Protean's sounds (<see cref="WGProteanSoundsPrototype"/>) where they happen.</summary>
public sealed partial class WGProteanSoundSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly ProtoId<WGProteanSoundsPrototype> Sounds = "WGProteanSounds";

    /// <summary>
    /// Plays the sound where the entity stands, outside anything it is in. It stays there, so a body that changes shape,
    /// goes into its seed or is deleted doesn't take the sound with it.
    /// </summary>
    public void Play(EntityUid at, WGProteanSound sound)
    {
        if (!TerminatingOrDeleted(at))
            Play(_transform.GetMoverCoordinates(at), sound);
    }

    /// <summary>Plays the sound at the spot, unless what the spot is on is being deleted.</summary>
    public void Play(EntityCoordinates at, WGProteanSound sound)
    {
        if (!TerminatingOrDeleted(at.EntityId)
            && _proto.TryIndex(Sounds, out var sounds)
            && sounds.Sounds.TryGetValue(sound, out var specifier))
            _audio.PlayPvs(specifier, at);
    }

    /// <summary>Plays the sound to these players wherever they are, for something a whole ship hears.</summary>
    public void PlayTo(Filter players, WGProteanSound sound)
    {
        if (_proto.TryIndex(Sounds, out var sounds) && sounds.Sounds.TryGetValue(sound, out var specifier))
            _audio.PlayGlobal(specifier, players, true);
    }
}
