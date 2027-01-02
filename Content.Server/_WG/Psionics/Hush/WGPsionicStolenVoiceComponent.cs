using Content.Shared._WG.Voice;
using Content.Shared.Speech;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Hush;

/// <summary>A psion who speaks with somebody else's voice for a while. That person has none until it goes back.</summary>
[RegisterComponent, UnsavedComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicStolenVoiceComponent : Component
{
    /// <summary>Whose voice it is.</summary>
    [ViewVariables]
    public EntityUid Victim;

    [ViewVariables, AutoPausedField]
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
    [ViewVariables]
    public WGPsionicVoiceSound Own = new();
}

/// <summary>How somebody sounds: their verbs, the noise of their speech, their spoken voice and their colours in the chat.</summary>
public sealed class WGPsionicVoiceSound
{
    public ProtoId<SpeechVerbPrototype> Verb = "Default";
    public Dictionary<string, ProtoId<SpeechVerbPrototype>>? Suffixes;
    public ProtoId<SpeechSoundsPrototype>? Sounds;
    public SpeechVoice? Voice;
    public int[]? Colors;
}
