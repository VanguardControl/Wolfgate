using Content.Server._WG.Voice;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Content.Shared.Emag.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.Megaphone;

/// <summary>Amplifies the speech of whoever speaks with an active megaphone in hand.</summary>
public sealed class WGMegaphoneSystem : EntitySystem
{
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TransformSpeechEvent>(OnTransformSpeech);
        SubscribeLocalEvent<WGMegaphoneComponent, GotEmaggedEvent>(OnEmagged);
        SubscribeLocalEvent<WGMegaphoneSpeakerComponent, TransformSpeakerNameEvent>(OnSpeakerName);
        SubscribeLocalEvent<WGMegaphoneSpeakerComponent, SpeechVoiceModifyEvent>(OnVoice);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<WGMegaphoneSpeakerComponent>();
        while (query.MoveNext(out var uid, out var speaker))
        {
            if (_timing.CurTime > speaker.Expires)
                RemCompDeferred<WGMegaphoneSpeakerComponent>(uid);
        }
    }

    private void OnTransformSpeech(TransformSpeechEvent args)
    {
        RemComp<WGMegaphoneSpeakerComponent>(args.Sender);

        if (_hands.GetActiveItem(args.Sender) is not { } held || !TryComp(held, out WGMegaphoneComponent? megaphone))
            return;

        if (_timing.CurTime < megaphone.NextUse)
        {
            _popup.PopupEntity(Loc.GetString("wg-megaphone-recharging", ("megaphone", held)), args.Sender, args.Sender);
            return;
        }

        megaphone.NextUse = _timing.CurTime + megaphone.Cooldown;
        _audio.PlayPvs(megaphone.Sound, held);

        var speaker = EnsureComp<WGMegaphoneSpeakerComponent>(args.Sender);
        speaker.Verb = megaphone.Emagged ? megaphone.EmaggedVerb : megaphone.Verb;
        speaker.Overloaded = megaphone.Emagged;
        speaker.Expires = _timing.CurTime + TimeSpan.FromSeconds(0.5);
    }

    private void OnEmagged(Entity<WGMegaphoneComponent> ent, ref GotEmaggedEvent args)
    {
        if (!_emag.CompareFlag(args.Type, EmagType.Interaction) || ent.Comp.Emagged)
            return;

        ent.Comp.Emagged = true;
        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-megaphone-emagged"), ent, args.UserUid);
    }

    private void OnSpeakerName(Entity<WGMegaphoneSpeakerComponent> ent, ref TransformSpeakerNameEvent args)
    {
        if (_timing.CurTime <= ent.Comp.Expires)
            args.SpeechVerb = ent.Comp.Verb;
    }

    private void OnVoice(Entity<WGMegaphoneSpeakerComponent> ent, ref SpeechVoiceModifyEvent args)
    {
        if (_timing.CurTime <= ent.Comp.Expires)
            args.Megaphone = ent.Comp.Overloaded ? (byte) 2 : (byte) 1;
    }
}
