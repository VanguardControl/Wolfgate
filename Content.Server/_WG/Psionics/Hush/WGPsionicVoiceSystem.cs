using System.Diagnostics.CodeAnalysis;
using Content.Server._WG.ChatFormatting;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Travel;
using Content.Server.Chat.Systems;
using Content.Server.Speech.Components;
using Content.Shared._WG.Voice;
using Content.Shared.Chat;
using Content.Shared.Examine;
using Content.Shared.Popups;
using Content.Shared.Speech;
using Robust.Shared.GameObjects.Components.Localization;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using static Content.Server.Chat.Systems.ChatSystem;

namespace Content.Server._WG.Psionics.Hush;

/// <summary>
/// Throw Voice: for a while, what a psion says out loud comes from a spot they can see and not from their own mouth. It is
/// still their voice, under their own name or their mask's. ChatSystem.ThrownVoice.cs says the words there.
/// </summary>
public sealed partial class WGPsionicVoiceSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGChatStyleBlockSystem _styles = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicSilenceSystem _silence = default!;
    [Dependency] private WGPsionicStolenVoiceSystem _stolen = default!;

    private static readonly EntProtoId VoiceProto = "WGPsionicVoice";

    /// <summary>The spot has to stay this close, and in sight.</summary>
    private const float Reach = 20f;

    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(0.5);

    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ExpandICChatRecipientsEvent>(OnExpandRecipients);
        SubscribeLocalEvent<WGPsionicThrownVoiceComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGPsionicThrownVoiceComponent, WGPsionicLetGoEvent>(OnLetGo);
    }

    /// <summary>Throws a psion's voice to a spot. False, with why, if no voice sounds there.</summary>
    public bool Throw(EntityUid psion, EntityCoordinates at, TimeSpan time, out string? refusal)
    {
        refusal = null;
        var spot = _transform.ToMapCoordinates(at);
        if (_silence.TryGetSilence(spot, out _))
        {
            refusal = Loc.GetString("wg-psionics-voice-silence");
            return false;
        }

        RemComp<WGPsionicThrownVoiceComponent>(psion);
        var voice = Spawn(VoiceProto, spot);
        EnsureComp<WGPsionicVoiceComponent>(voice).Psion = psion;
        SoundLike(psion, voice);
        var thrown = AddComp<WGPsionicThrownVoiceComponent>(psion);
        thrown.Voice = voice;
        thrown.Until = _timing.CurTime + time;
        _popup.PopupEntity(Loc.GetString("wg-psionics-voice-thrown"), voice, psion, PopupType.Medium);
        return true;
    }

    /// <summary>What speaks for somebody who threw their voice, sounding as they do now. False if it is where it belongs.</summary>
    public bool TryGetVoice(EntityUid psion, [NotNullWhen(true)] out EntityUid? voice)
    {
        voice = null;
        if (!TryComp<WGPsionicThrownVoiceComponent>(psion, out var thrown))
            return false;

        if (!Carries((psion, thrown)))
        {
            Return(psion);
            return false;
        }

        voice = thrown.Voice;
        SoundLike(psion, thrown.Voice);
        return true;
    }

    /// <summary>Gives the voice its psion's name, grammar, mask, verbs, colours and sound.</summary>
    private void SoundLike(EntityUid psion, EntityUid voice)
    {
        // Somebody else's voice is thrown as readily as their own.
        var name = _stolen.TryGetName(psion, out var borrowed) ? borrowed : Name(psion);
        _meta.SetEntityName(voice, name);

        // The chat colours only a proper name, so without this the trick would show.
        if (TryComp<GrammarComponent>(psion, out var grammar))
        {
            var spoken = EnsureComp<GrammarComponent>(voice);
            spoken.Attributes = new Dictionary<string, string>(grammar.Attributes);
            Dirty(voice, spoken);
        }

        var heard = new TransformSpeakerNameEvent(psion, name) { FromRadio = true };
        RaiseLocalEvent(psion, heard);
        var mask = EnsureComp<VoiceOverrideComponent>(voice);
        mask.Enabled = heard.WgDisguised || heard.VoiceName != name || heard.SpeechVerb != null;
        mask.NameOverride = heard.VoiceName;
        mask.SpeechVerbOverride = heard.SpeechVerb;

        if (TryComp<SpeechComponent>(psion, out var own))
        {
            var speech = EnsureComp<SpeechComponent>(voice);
            speech.SpeechVerb = own.SpeechVerb;
            speech.SuffixSpeechVerbs = own.SuffixSpeechVerbs;
            speech.SpeechSounds = own.SpeechSounds;
        }

        if (TryComp<WGVoiceColorComponent>(psion, out var colours)
            && !(TryComp<ActorComponent>(psion, out var actor) && _styles.IsBlocked(actor.PlayerSession.UserId)))
            EnsureComp<WGVoiceColorComponent>(voice).Colors = colours.Colors;
        else
            RemComp<WGVoiceColorComponent>(voice);

        if (!TryComp<SpeechVoiceComponent>(psion, out var sound))
            return;

        var copy = EnsureComp<SpeechVoiceComponent>(voice);
        copy.Voice = sound.Voice.Clone();
        Dirty(voice, copy);
    }

    /// <summary>Whether the spot is still in sight, the time isn't up and nobody carries them.</summary>
    private bool Carries(Entity<WGPsionicThrownVoiceComponent> ent)
    {
        return _timing.CurTime < ent.Comp.Until
            && !TerminatingOrDeleted(ent.Comp.Voice)
            && !_bodies.IsCarried(ent)
            && _examine.InRangeUnOccluded(ent.Owner, _transform.GetMapCoordinates(ent.Comp.Voice), Reach);
    }

    /// <summary>Gives somebody their own voice back, and says so.</summary>
    private void Return(EntityUid psion)
    {
        if (RemComp<WGPsionicThrownVoiceComponent>(psion))
            _popup.PopupEntity(Loc.GetString("wg-psionics-voice-back"), psion, psion);
    }

    private void OnShutdown(Entity<WGPsionicThrownVoiceComponent> ent, ref ComponentShutdown args)
    {
        QueueDel(ent.Comp.Voice);
    }

    private void OnLetGo(Entity<WGPsionicThrownVoiceComponent> ent, ref WGPsionicLetGoEvent args)
    {
        Return(ent);
    }

    /// <summary>A psion always knows what they said, even from too far to hear it.</summary>
    private void OnExpandRecipients(ExpandICChatRecipientsEvent ev)
    {
        if (TryComp<WGPsionicVoiceComponent>(ev.Source, out var voice) && TryComp<ActorComponent>(voice.Psion, out var actor))
            ev.Recipients.TryAdd(actor.PlayerSession, new ICChatRecipientData(ev.VoiceRange, false));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + CheckEvery;
        var query = EntityQueryEnumerator<WGPsionicThrownVoiceComponent>();
        while (query.MoveNext(out var uid, out var thrown))
        {
            if (!Carries((uid, thrown)))
                Return(uid);
        }
    }
}
