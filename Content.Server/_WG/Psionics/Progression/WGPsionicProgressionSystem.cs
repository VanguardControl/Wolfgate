using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.SideServer;
using Content.Server.GameTicking;
using Content.Shared._WG.Psionics;
using Content.Shared.Popups;
using Robust.Shared.Configuration;

namespace Content.Server._WG.Psionics.Progression;

/// <summary>
/// How a psion grows: experience from stillness, careful use and company, banked until there is enough for a trial.
/// The trials themselves are at the shrines.
/// </summary>
public sealed partial class WGPsionicProgressionSystem : EntitySystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGPsionicChatHooks _chatHooks = default!;
    [Dependency] private WGSideServerManager _side = default!;

    /// <summary>Experience for each second spent drawing.</summary>
    private const float StillnessExperience = 0.1f;

    /// <summary>Experience for each Hold spent without borrowing.</summary>
    private const float CarefulExperience = 1f;

    /// <summary>What a psion needs before the next rank's trial opens to them. Nothing more is needed at the last rank.</summary>
    public float Needed(WGPsionComponent psion)
    {
        return psion.Rank >= WGPsionicRanks.Max
            ? 0f
            : WGPsionicRanks.Needed(psion.Rank + 1, _cfg.GetCVar(WGPsionicsCVars.RankExperience));
    }

    /// <summary>Time spent drawing.</summary>
    public void Stillness(Entity<WGPsionComponent> ent, float seconds)
    {
        Earn(ent, seconds * StillnessExperience, ref ent.Comp.EarnedStillness, _cfg.GetCVar(WGPsionicsCVars.StillnessCap));
    }

    /// <summary>Holds spent on a power with none of them borrowed.</summary>
    public void Careful(Entity<WGPsionComponent> ent, int holds)
    {
        Earn(ent, holds * CarefulExperience, ref ent.Comp.EarnedUse, _cfg.GetCVar(WGPsionicsCVars.UseCap));
    }

    /// <summary>Time spent in company: talking and emoting with other people close by.</summary>
    public void Company(Entity<WGPsionComponent> ent, float amount)
    {
        Earn(ent, amount, ref ent.Comp.EarnedCompany, _cfg.GetCVar(WGPsionicsCVars.CompanyCap));
    }

    /// <summary>Experience from one source, which gives no more than its cap in a round, and nothing on a side server.</summary>
    private void Earn(Entity<WGPsionComponent> ent, float amount, ref float earned, float cap)
    {
        if (amount <= 0f || _side.IsSide || !_cfg.GetCVar(WGPsionicsCVars.Progression))
            return;

        NewRound(ent.Comp);
        amount = Math.Min(amount, cap - earned);
        if (amount <= 0f)
            return;

        earned += amount;
        Grant(ent, amount * Quickening(ent.Comp));
    }

    /// <summary>What a psion has earned this round, before anything that multiplies it.</summary>
    public float EarnedThisRound(WGPsionComponent psion)
    {
        NewRound(psion);
        return psion.EarnedStillness + psion.EarnedUse + psion.EarnedCompany;
    }

    /// <summary>A body out of a file can have slept since an earlier round, and then what it earned in that one doesn't count.</summary>
    private void NewRound(WGPsionComponent psion)
    {
        if (psion.EarnedRound == _ticker.RoundId)
            return;

        psion.EarnedRound = _ticker.RoundId;
        psion.EarnedStillness = 0f;
        psion.EarnedUse = 0f;
        psion.EarnedCompany = 0f;
    }

    /// <summary>What earned experience is multiplied by: a little more on the path the character's awakening leaned towards.</summary>
    public float Quickening(WGPsionComponent psion)
    {
        return psion.Affinity is { } leaning && (psion.Primary == leaning || psion.Secondary == leaning)
            ? 1f + Math.Max(0f, _cfg.GetCVar(WGPsionicsCVars.AffinityBonus))
            : 1f;
    }

    /// <summary>Experience from anywhere, uncapped: a storyteller's gift, a trial's reward.</summary>
    public void Grant(Entity<WGPsionComponent> ent, float amount)
    {
        var psion = ent.Comp;
        var needed = Needed(psion);
        if (needed <= 0f)
            return;

        var before = psion.Experience;
        psion.Experience = Math.Clamp(psion.Experience + amount, 0f, needed);
        if (MathF.Floor(before) != MathF.Floor(psion.Experience))
        {
            psion.Unsaved = true;
            Dirty(ent);
        }

        // A side server holds no trials, so it sends nobody off to look for one.
        if (psion.TrialReady || psion.Experience < needed || _side.IsSide)
            return;

        psion.TrialReady = true;
        psion.Unsaved = true;
        Dirty(ent);
        _popup.PopupEntity(Loc.GetString("wg-psionics-trial-ready-popup"), ent, ent, PopupType.Medium);
        _chatHooks.Private(ent, Loc.GetString("wg-psionics-trial-ready"));
    }
}
