using Content.Shared.Speech;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Megaphone;

/// <summary>A hand-held megaphone that makes its holder's speech loud, then needs to recharge.</summary>
[RegisterComponent]
public sealed partial class WGMegaphoneComponent : Component
{
    /// <summary>Speech style while the megaphone is working normally.</summary>
    [DataField]
    public ProtoId<SpeechVerbPrototype> Verb = "WGMegaphone";

    /// <summary>Speech style once an emag has overloaded the voice synthesizer.</summary>
    [DataField]
    public ProtoId<SpeechVerbPrototype> EmaggedVerb = "WGMegaphoneEmagged";

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/_WG/Megaphone/megaphone.ogg");

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(5);

    [DataField]
    public bool Emagged;

    /// <summary>When the megaphone has recharged.</summary>
    public TimeSpan NextUse;
}

/// <summary>Set on a speaker for the one message a megaphone is amplifying, until it expires or they speak again.</summary>
[RegisterComponent]
public sealed partial class WGMegaphoneSpeakerComponent : Component
{
    public ProtoId<SpeechVerbPrototype> Verb;

    /// <summary>Whether the megaphone is emagged, for a harsher voice.</summary>
    public bool Overloaded;

    /// <summary>Long enough for the radio to voice the line a tick after it is spoken.</summary>
    public TimeSpan Expires;
}
