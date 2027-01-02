using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Hush;
using Content.Server.Administration.Logs;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Response;
using Content.Shared.Database;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Server.GameObjects;
using Robust.Shared.Player;

namespace Content.Server._WG.Psionics.Response;

/// <summary>Escalating effects, triggered automatically or by event staff.</summary>
public sealed partial class WGFieldResponseSystem
{
    [Dependency] private WGFieldStorySystem _stories = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WGPsionicChatHooks _chatHooks = default!;
    [Dependency] private WGPsionicHushSystem _hush = default!;
    [Dependency] private Strain.WGPsionicStrainSystem _strain = default!;

    /// <summary>The attention each rung is answered at, lowest first.</summary>
    private static readonly float[] Rungs = { 25f, 45f, 65f, 85f, 110f, 140f };

    public const int HeadacheRung = 1;
    public const int NosebleedRung = 2;
    public const int WhisperRung = 3;
    public const int EyesRung = 4;
    public const int SilenceRung = 5;
    public const int StillingRung = 6;

    /// <summary>A rung can be answered again once attention has fallen this far below it.</summary>
    private const float RungSlack = 10f;

    /// <summary>Borrowed Holds inside the time window that trigger forced silence.</summary>
    private const int BloodForSilence = 3;

    /// <summary>Exposure cap after Stilling.</summary>
    private const float AttentionAfterStilling = 50f;

    private const float EyesSeconds = 2.2f;

    /// <summary>The first part of the Stilling takes the voice as well.</summary>
    private static readonly TimeSpan StillingHush = TimeSpan.FromMinutes(1);

    /// <summary>Apply a newly reached stage when automatic responses are enabled.</summary>
    private void Climb(Entity<WGPsionComponent> ent, TimeSpan now)
    {
        var psion = ent.Comp;
        while (psion.Rung > 0 && psion.Attention < Rungs[psion.Rung - 1] - RungSlack)
        {
            psion.Rung--;
        }

        if (!_cfg.GetCVar(WGPsionicsCVars.AutomaticResponses) || WGPsionicsSystem.Stilled(psion, now))
            return;

        if (psion.BloodPaid >= BloodForSilence)
        {
            psion.BloodPaid = 0;
            psion.Rung = Math.Max(psion.Rung, SilenceRung);
            BeSilent(ent);
            return;
        }

        var reached = psion.Rung;
        while (reached < Rungs.Length && psion.Attention >= Rungs[reached])
        {
            reached++;
        }

        if (reached == psion.Rung)
            return;

        psion.Rung = reached;
        Answer(ent, reached);
    }

    /// <summary>Gives the answer of one rung.</summary>
    public void Answer(Entity<WGPsionComponent> ent, int rung)
    {
        switch (rung)
        {
            case HeadacheRung:
                Headache(ent);
                break;
            case NosebleedRung:
                Nosebleed(ent);
                break;
            case WhisperRung:
                Whisper(ent);
                break;
            case EyesRung:
                Eyes(ent, _stories.Vision() ?? Loc.GetString("wg-response-eyes"));
                break;
            case SilenceRung:
                BeSilent(ent);
                break;
            case StillingRung:
                if (TryComp<WGPsionComponent>(ent, out var psion))
                    Still((ent, psion), TimeSpan.FromMinutes(_cfg.GetCVar(WGPsionicsCVars.StillingMinutes)));
                break;
        }
    }

    /// <summary>The first warning: pressure behind the eyes.</summary>
    public void Headache(EntityUid uid)
    {
        _popup.PopupEntity(Loc.GetString("wg-response-headache"), uid, uid, PopupType.SmallCaution);
    }

    /// <summary>The second warning, in the colour of their own blood. A body without any finds nothing to wipe away, in plain grey.</summary>
    public void Nosebleed(EntityUid uid)
    {
        _bodies.Nosebleed(uid);
        if (_bodies.BloodColour(uid) is { } colour)
            _chatHooks.Over(uid, uid, Loc.GetString("wg-response-nosebleed"), colour);
        else
            _popup.PopupEntity(Loc.GetString("wg-response-nosebleed-none"), uid, uid, PopupType.Medium);
    }

    /// <summary>Whisper to one player, using a supplied line if present.</summary>
    public void Whisper(EntityUid uid, string? line = null)
    {
        line ??= _stories.Whisper() ?? Loc.GetString("wg-response-whisper");
        _chatHooks.Private(uid, Loc.GetString("wg-response-voice", ("line", _chatHooks.Escape(line))));
        _popup.PopupEntity(line, uid, uid, PopupType.Medium);
        Ring(uid, 0.6f);
    }

    /// <summary>A personal vision with an optional line.</summary>
    public void Eyes(EntityUid uid, string? line = null, float seconds = EyesSeconds)
    {
        if (!TryComp<ActorComponent>(uid, out var actor))
            return;

        RaiseNetworkEvent(new WGFieldResponseVisionEvent(WGFieldResponseVisionKind.Eyes, line, seconds), actor.PlayerSession);
        Ring(uid, 1f);
        if (line != null)
            _chatHooks.Private(uid, Loc.GetString("wg-response-voice", ("line", _chatHooks.Escape(line))));
    }

    /// <summary>
    /// Forced silence and stillness: stunned, voiceless and emptied of Holds for a few
    /// seconds, and a hole in the sound for everyone close enough to see it happen.
    /// </summary>
    public void BeSilent(EntityUid uid)
    {
        var seconds = Math.Max(1f, _cfg.GetCVar(WGPsionicsCVars.SilenceSeconds));
        var time = TimeSpan.FromSeconds(seconds);
        var line = Loc.GetString("wg-response-be-silent");
        if (TryComp<ActorComponent>(uid, out var actor))
            RaiseNetworkEvent(new WGFieldResponseVisionEvent(WGFieldResponseVisionKind.Silence, line, seconds), actor.PlayerSession);

        _chatHooks.Private(uid, Loc.GetString("wg-response-voice-order", ("line", line)));
        _stun.TryParalyze(uid, time, true);
        _hush.Hush(uid, time + time);
        if (TryComp<WGPsionComponent>(uid, out var psion))
        {
            _psionics.EndStill((uid, psion));
            _psionics.SetHolds((uid, psion), 0, psion.Debt);
        }

        Ring(uid, 1.5f);
        _psionics.Tell(_transform.GetMapCoordinates(uid), SilenceTellRadius, 1f, WGPsionics.FieldBlue, WGPsionicTellKind.Capstone);
        _popup.PopupEntity(Loc.GetString("wg-response-be-silent-others", ("target", uid)), uid, Filter.PvsExcept(uid), true, PopupType.MediumCaution);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"Forced silence on {ToPrettyString(uid):player} for {seconds} seconds");
    }

    private const float SilenceTellRadius = 9f;

    /// <summary>Apply a fraction of the post-capstone ringing.</summary>
    private void Ring(EntityUid uid, float share)
    {
        _strain.Ring(uid, _cfg.GetCVar(WGPsionicsCVars.RingingSeconds) * share);
    }

    /// <summary>The Stilling: shut out of the field for this long, and without a voice for the first part of it.</summary>
    public void Still(Entity<WGPsionComponent> ent, TimeSpan time)
    {
        var psion = ent.Comp;
        var now = _timing.CurTime;
        psion.StilledUntil = now + time;
        psion.Attention = Math.Min(psion.Attention, AttentionAfterStilling);
        psion.Rung = 0;
        while (psion.Rung < Rungs.Length && psion.Attention >= Rungs[psion.Rung])
        {
            psion.Rung++;
        }

        psion.BloodPaid = 0;
        _psionics.EndStill(ent);
        _psionics.SetHolds(ent, 0, 0);
        _hush.Hush(ent, time < StillingHush ? time : StillingHush);
        if (TryComp<ActorComponent>(ent, out var actor))
            RaiseNetworkEvent(new WGFieldResponseVisionEvent(WGFieldResponseVisionKind.Eyes, Loc.GetString("wg-response-stilling"), EyesSeconds * 1.5f), actor.PlayerSession);

        _chatHooks.Private(ent, Loc.GetString("wg-response-voice", ("line", Loc.GetString("wg-response-stilling"))));
        _popup.PopupEntity(Loc.GetString("wg-response-stilling-popup"), ent, ent, PopupType.LargeCaution);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"Stilled {ToPrettyString(ent):player} for {time.TotalSeconds:0} seconds");
    }

    /// <summary>Lets a stilled psion back in early.</summary>
    public void Release(Entity<WGPsionComponent> ent)
    {
        if (!WGPsionicsSystem.Stilled(ent.Comp, _timing.CurTime))
            return;

        ent.Comp.StilledUntil = TimeSpan.Zero;
        _hush.Lift(ent);
        _psionics.SetHolds(ent, 0, 0);
        _popup.PopupEntity(Loc.GetString("wg-response-release"), ent, ent, PopupType.Medium);
    }

    /// <summary>Set exposure without retriggering previous stages.</summary>
    public void SetAttention(Entity<WGPsionComponent> ent, float attention, bool answer = false)
    {
        var psion = ent.Comp;
        psion.Attention = Math.Max(0f, attention);
        if (answer)
            return;

        psion.Rung = 0;
        while (psion.Rung < Rungs.Length && psion.Attention >= Rungs[psion.Rung])
        {
            psion.Rung++;
        }
    }
}
