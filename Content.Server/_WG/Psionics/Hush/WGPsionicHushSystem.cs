using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Wolfmed.Sounds;
using Content.Server.Chat.Systems;
using Content.Server.Speech.EntitySystems;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Popups;
using Content.Shared.Speech;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Hush;

/// <summary>
/// Takes voices away for a time. Used by Hush, by every silence, by forced responses, and by an Angler's touch.
/// Speech, whispers and the headset fail, and so does any sound a throat makes; signing, emotes and writing do not.
/// </summary>
public sealed partial class WGPsionicHushSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private LanguageSystem _language = default!;

    /// <summary>Those nearby are told that no sound comes out at most this often.</summary>
    private static readonly TimeSpan ShownEvery = TimeSpan.FromSeconds(3);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicHushedComponent, SpeakAttemptEvent>(OnSpeakAttempt);
        SubscribeLocalEvent<WGPsionicHushedComponent, EmoteEvent>(OnEmote,
            before: new[] { typeof(VocalSystem), typeof(MumbleAccentSystem), typeof(WolfmedBodySoundSystem) });
        SubscribeLocalEvent<WGPsionicHushedComponent, ScreamActionEvent>(OnScream, before: new[] { typeof(VocalSystem) });
    }

    /// <summary>Takes someone's voice for this long, or for the longer of this and what is left of an earlier hush.</summary>
    public void Hush(EntityUid uid, TimeSpan time, EntityUid? source = null)
    {
        if (time <= TimeSpan.Zero)
            return;

        var hushed = EnsureComp<WGPsionicHushedComponent>(uid);
        var until = _timing.CurTime + time;
        if (until > hushed.Until)
            hushed.Until = until;

        hushed.Source = source ?? hushed.Source;
    }

    /// <summary>Gives a voice back at once.</summary>
    public void Lift(EntityUid uid)
    {
        RemComp<WGPsionicHushedComponent>(uid);
    }

    /// <summary>Gives a voice back at once, and tells whoever it belongs to.</summary>
    public void Release(EntityUid uid)
    {
        if (RemComp<WGPsionicHushedComponent>(uid))
            _popup.PopupEntity(Loc.GetString("wg-psionics-hushed-end"), uid, uid, PopupType.Small);
    }

    public bool IsHushed(EntityUid uid)
    {
        return HasComp<WGPsionicHushedComponent>(uid);
    }

    /// <summary>Tells someone their voice has just been taken.</summary>
    public void Told(EntityUid uid)
    {
        _popup.PopupEntity(Loc.GetString("wg-psionics-hushed-begin"), uid, uid, PopupType.MediumCaution);
    }

    private void OnSpeakAttempt(Entity<WGPsionicHushedComponent> ent, ref SpeakAttemptEvent args)
    {
        // A language of the hands was never a sound.
        if (!_language.GetLanguage(ent.Owner).SpeechOverride.RequireSpeech)
            return;

        args.Cancel();
        var now = _timing.CurTime;
        if (now < ent.Comp.NextShown)
            return;

        ent.Comp.NextShown = now + ShownEvery;
        _popup.PopupEntity(Loc.GetString("wg-psionics-hushed-self"), ent, ent, PopupType.SmallCaution);
        _popup.PopupEntity(Loc.GetString("wg-psionics-hushed-others"), ent, Filter.PvsExcept(ent), true, PopupType.Small);
    }

    /// <summary>The emote is still seen; the laugh or the scream that goes with it is not heard.</summary>
    private void OnEmote(Entity<WGPsionicHushedComponent> ent, ref EmoteEvent args)
    {
        if (!args.Handled && args.Emote.Category.HasFlag(EmoteCategory.Vocal))
            args.Handled = true;
    }

    private void OnScream(Entity<WGPsionicHushedComponent> ent, ref ScreamActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-psionics-hushed-self"), ent, ent, PopupType.SmallCaution);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGPsionicHushedComponent>();
        while (query.MoveNext(out var uid, out var hushed))
        {
            if (now < hushed.Until)
                continue;

            RemCompDeferred<WGPsionicHushedComponent>(uid);
            _popup.PopupEntity(Loc.GetString("wg-psionics-hushed-end"), uid, uid, PopupType.Small);
        }
    }
}
