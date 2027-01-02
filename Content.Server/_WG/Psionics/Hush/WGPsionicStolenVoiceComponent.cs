using Content.Shared._WG.Voice;
using Content.Shared.Speech;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Psionics.Hush;

/// <summary>
/// A psion who speaks with somebody else's voice for a while. That person has none until it goes back. It is saved with the
/// body, which would otherwise keep the voice for good.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicStolenVoiceComponent : Component
{
    /// <summary>Whose voice it is.</summary>
    [DataField]
    public EntityUid Victim;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;

    /// <summary>The name the voice is known by, and the one with the rank that goes before it.</summary>
    [ViewVariables]
    public string Name = string.Empty;

    [ViewVariables]
    public string RankedName = string.Empty;

    /// <summary>The verb of a voice mask, if the voice was one.</summary>
    [ViewVariables]
    public ProtoId<SpeechVerbPrototype>? Verb;

    /// <summary>What the psion's own voice was like.</summary>
    [DataField]
    public WGPsionicVoiceSound Own = new();
}

/// <summary>How somebody sounds: their verbs, the noise of their speech, their spoken voice and their colours in the chat.</summary>
[DataDefinition]
public sealed partial class WGPsionicVoiceSound
{
    [DataField]
    public ProtoId<SpeechVerbPrototype> Verb = "Default";

    [DataField]
    public Dictionary<string, ProtoId<SpeechVerbPrototype>>? Suffixes;

    [DataField]
    public ProtoId<SpeechSoundsPrototype>? Sounds;

    [DataField]
    public SpeechVoice? Voice;

    [DataField]
    public int[]? Colors;
}
