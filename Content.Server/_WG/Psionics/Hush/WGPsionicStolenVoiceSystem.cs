using System.Diagnostics.CodeAnalysis;
using Content.Server.Crescent.Chat;
using Content.Server._WG.ChatFormatting;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Travel;
using Content.Server.Inventory;
using Content.Server.Speech.EntitySystems;
using Content.Shared._WG.Voice;
using Content.Shared.Chat;
using Content.Shared.Popups;
using Content.Shared.Speech;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Hush;

/// <summary>
/// Hush: a psion takes somebody's voice and speaks with it, aloud, in whispers and over the radio. A psion holds one voice at
/// a time, and it goes back when the time is up, when they can't hold it any more, or when the hush on its owner is lifted.
/// Accents and languages stay with whoever has them.
/// </summary>
public sealed partial class WGPsionicStolenVoiceSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGChatStyleBlockSystem _styles = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicHushSystem _hush = default!;

    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(0.25);

    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();
        // Last, so neither the psion's own mask nor their rank is heard over the voice they took.
        SubscribeLocalEvent<WGPsionicStolenVoiceComponent, TransformSpeakerNameEvent>(OnSpeakerName,
            after: new[] { typeof(ServerInventorySystem), typeof(ChatRankSystem), typeof(VoiceOverrideSystem) });
        SubscribeLocalEvent<WGPsionicStolenVoiceComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGPsionicStolenVoiceComponent, WGPsionicLetGoEvent>(OnLetGo);
    }

    /// <summary>Takes a voice for this long. False if there is none to take.</summary>
    public bool Steal(EntityUid psion, EntityUid victim, TimeSpan time, out string? refusal)
    {
        refusal = null;
        if (time <= TimeSpan.Zero)
            return false;

        if (_hush.IsHushed(victim) && HoldsVoiceOf(psion) != victim)
        {
            refusal = Loc.GetString("wg-psionics-hush-none");
            return false;
        }

        // The voice they had borrowed goes home before their own is taken.
        Return(psion);
        Return(victim);

        var stolen = new WGPsionicStolenVoiceComponent
        {
            Victim = victim,
            Until = _timing.CurTime + time,
            Own = Listen(psion),
        };
        var heard = new TransformSpeakerNameEvent(victim, Name(victim));
        RaiseLocalEvent(victim, heard);
        var ranked = new TransformSpeakerNameEvent(victim, Name(victim)) { FromRadio = true };
        RaiseLocalEvent(victim, ranked);
        stolen.Name = heard.VoiceName;
        stolen.RankedName = ranked.VoiceName;
        stolen.Verb = heard.SpeechVerb;

        var sound = Listen(victim);
        if (heard.WgDisguised)
            sound.Colors = null;

        _hush.Hush(victim, time, psion);
        AddComp(psion, stolen);
        Sound(psion, sound);
        _popup.PopupEntity(Loc.GetString("wg-psionics-hush-stolen"), victim, victim, PopupType.MediumCaution);
        _popup.PopupEntity(Loc.GetString("wg-psionics-hush-taken", ("name", stolen.Name)), psion, psion, PopupType.Medium);
        return true;
    }

    /// <summary>Whose voice a psion speaks with, if it isn't their own.</summary>
    public EntityUid? HoldsVoiceOf(EntityUid psion)
    {
        return CompOrNull<WGPsionicStolenVoiceComponent>(psion)?.Victim;
    }

    /// <summary>The name a psion's borrowed voice is known by.</summary>
    public bool TryGetName(EntityUid psion, [NotNullWhen(true)] out string? name)
    {
        name = CompOrNull<WGPsionicStolenVoiceComponent>(psion)?.Name;
        return name != null;
    }

    /// <summary>Gives a borrowed voice back to whoever it belongs to.</summary>
    public void Return(EntityUid psion)
    {
        if (RemComp<WGPsionicStolenVoiceComponent>(psion))
            _popup.PopupEntity(Loc.GetString("wg-psionics-hush-returned"), psion, psion);
    }

    /// <summary>How somebody sounds now.</summary>
    private WGPsionicVoiceSound Listen(EntityUid uid)
    {
        var sound = new WGPsionicVoiceSound();
        if (TryComp<SpeechComponent>(uid, out var speech))
        {
            sound.Verb = speech.SpeechVerb;
            sound.Suffixes = speech.SuffixSpeechVerbs;
            sound.Sounds = speech.SpeechSounds;
        }

        if (TryComp<SpeechVoiceComponent>(uid, out var voice))
            sound.Voice = voice.Voice.Clone();

        if (TryComp<WGVoiceColorComponent>(uid, out var colours)
            && !(TryComp<ActorComponent>(uid, out var actor) && _styles.IsBlocked(actor.PlayerSession.UserId)))
            sound.Colors = colours.Colors;

        return sound;
    }

    /// <summary>Makes somebody sound like this.</summary>
    private void Sound(EntityUid uid, WGPsionicVoiceSound sound)
    {
        if (TryComp<SpeechComponent>(uid, out var speech) && sound.Suffixes != null)
        {
            speech.SpeechVerb = sound.Verb;
            speech.SuffixSpeechVerbs = sound.Suffixes;
            speech.SpeechSounds = sound.Sounds;
        }

        if (sound.Voice != null)
        {
            var voice = EnsureComp<SpeechVoiceComponent>(uid);
            voice.Voice = sound.Voice.Clone();
            Dirty(uid, voice);
        }
        else
            RemComp<SpeechVoiceComponent>(uid);

        if (sound.Colors != null)
            EnsureComp<WGVoiceColorComponent>(uid).Colors = sound.Colors;
        else
            RemComp<WGVoiceColorComponent>(uid);
    }

    private void OnSpeakerName(Entity<WGPsionicStolenVoiceComponent> ent, ref TransformSpeakerNameEvent args)
    {
        args.VoiceName = args.FromRadio ? ent.Comp.RankedName : ent.Comp.Name;
        args.SpeechVerb = ent.Comp.Verb;
        // The voice's own colours, over whatever mask the psion wears.
        args.WgDisguised = false;
    }

    private void OnShutdown(Entity<WGPsionicStolenVoiceComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            Sound(ent, ent.Comp.Own);

        // Somebody else's silence isn't theirs to lift.
        if (TryComp<WGPsionicHushedComponent>(ent.Comp.Victim, out var hushed) && hushed.Source == ent.Owner && !TerminatingOrDeleted(ent.Comp.Victim))
            _hush.Release(ent.Comp.Victim);
    }

    private void OnLetGo(Entity<WGPsionicStolenVoiceComponent> ent, ref WGPsionicLetGoEvent args)
    {
        Return(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + CheckEvery;
        var query = EntityQueryEnumerator<WGPsionicStolenVoiceComponent>();
        while (query.MoveNext(out var uid, out var stolen))
        {
            if (_timing.CurTime >= stolen.Until || _bodies.CannotAct(uid) || !_hush.IsHushed(stolen.Victim))
                Return(uid);
        }
    }
}
