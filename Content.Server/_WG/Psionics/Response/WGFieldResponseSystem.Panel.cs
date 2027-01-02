using System.Linq;
using Content.Server._WG.Psionics.Lab;
using Content.Server._WG.Psionics.Progression;
using Content.Server._WG.Psionics.Anomaly;
using Content.Server.Administration.Managers;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Response;
using Content.Shared._WG.Psionics.Anomaly;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Eui;
using Content.Shared.Mobs.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Response;

/// <summary>Authorised actions and live settings for the Esper panel.</summary>
public sealed partial class WGFieldResponseSystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private WGFieldAnomalySystem _anomaly = default!;
    [Dependency] private WGPsionicShrineSystem _shrines = default!;
    [Dependency] private WGLivingFloorSystem _floor = default!;

    /// <summary>Panels that are open, kept up to date while they are.</summary>
    public readonly HashSet<WGFieldResponseEui> Panels = new();

    private static readonly TimeSpan PanelPeriod = TimeSpan.FromSeconds(1);
    private TimeSpan _nextPanels;

    /// <summary>The numbers a storyteller may turn from the panel.</summary>
    private static readonly CVarDef<float>[] Variables =
    {
        WGPsionicsCVars.DrawSeconds,
        WGPsionicsCVars.DrawCeiling,
        WGPsionicsCVars.DrawSunk,
        WGPsionicsCVars.SlipSeconds,
        WGPsionicsCVars.SlipFloor,
        WGPsionicsCVars.DampenedSlipSeconds,
        WGPsionicsCVars.OverdrawBlackout,
        WGPsionicsCVars.OverdrawBrainChance,
        WGPsionicsCVars.OverdrawBrain,
        WGPsionicsCVars.OverdrawStamina,
        WGPsionicsCVars.FieldBandFalloff,
        WGPsionicsCVars.FieldAnchorFloor,
        WGPsionicsCVars.FieldFloor,
        WGPsionicsCVars.FieldAnomalyBonus,
        WGPsionicsCVars.FieldAnomalyRange,
        WGPsionicsCVars.DefconNoise,
        WGPsionicsCVars.ChromeFactor,
        WGPsionicsCVars.AttentionDecay,
        WGPsionicsCVars.AttentionPerHold,
        WGPsionicsCVars.AttentionPerDebt,
        WGPsionicsCVars.StillingMinutes,
        WGPsionicsCVars.SilenceSeconds,
        WGPsionicsCVars.BoostSeconds,
        WGPsionicsCVars.OfferCompany,
        WGPsionicsCVars.OfferChance,
        WGPsionicsCVars.RankExperience,
        WGPsionicsCVars.StillnessCap,
        WGPsionicsCVars.UseCap,
        WGPsionicsCVars.CompanyCap,
        WGPsionicsCVars.AffinityBonus,
        WGPsionicsCVars.PracticeRest,
        WGPsionicsCVars.ScanRest,
        WGPsionicsCVars.ScanAgain,
        WGPsionicsCVars.TremorSeconds,
        WGPsionicsCVars.TremorSlip,
        WGPsionicsCVars.RingingSeconds,
        WGPsionicsCVars.LastChance,
        WGPsionicsCVars.CoherencyCare,
        WGPsionicsCVars.CoherencyWork,
        WGPsionicsCVars.CoherencyCap,
        WGPsionicsCVars.CoherencyRest,
        WGPsionicsCVars.CoherencyBonus,
        WGPsionicsCVars.CoherencyRange,
        WGPsionicsCVars.ShrineAnomalyChance,
    };

    private static readonly CVarDef<int>[] WholeVariables =
    {
        WGPsionicsCVars.OverdrawMax,
        WGPsionicsCVars.OfferLimit,
        WGPsionicsCVars.PracticeUses,
        WGPsionicsCVars.PracticeBurn,
        WGPsionicsCVars.TradeLevel,
    };

    private static readonly (WGFieldResponseSwitch Switch, CVarDef<bool> CVar)[] Switches =
    {
        (WGFieldResponseSwitch.Enabled, WGPsionicsCVars.Enabled),
        (WGFieldResponseSwitch.Autonomy, WGPsionicsCVars.AutomaticResponses),
        (WGFieldResponseSwitch.ShipScale, WGPsionicsCVars.ShipScale),
        (WGFieldResponseSwitch.Undercurrent, WGPsionicsCVars.Undercurrent),
        (WGFieldResponseSwitch.Progression, WGPsionicsCVars.Progression),
        (WGFieldResponseSwitch.Offers, WGPsionicsCVars.AutomaticOffers),
    };

    /// <summary>Whether this session may use storyteller controls.</summary>
    public bool MayDirect(ICommonSession session)
    {
        return _admin.HasAdminFlag(session, AdminFlags.Fun) || _admin.HasAdminFlag(session, AdminFlags.Event);
    }

    private void UpdatePanels(TimeSpan now)
    {
        if (Panels.Count == 0 || now < _nextPanels)
            return;

        _nextPanels = now + PanelPeriod;
        foreach (var panel in Panels)
        {
            panel.StateDirty();
        }
    }

    /// <summary>Everything the panel shows, as it is now.</summary>
    public WGFieldResponseEuiState PanelState(string? status = null, bool error = false, ICommonSession? viewer = null)
    {
        var state = new WGFieldResponseEuiState { Status = status, Error = error, Anomaly = AnomalyLine(viewer) };
        foreach (var (which, cvar) in Switches)
        {
            state.Switches[which] = _cfg.GetCVar(cvar);
        }

        foreach (var cvar in Variables)
        {
            state.Variables.Add(new WGFieldResponseVariableEntry(cvar.Name, _cfg.GetCVar(cvar), cvar.DefaultValue));
        }

        foreach (var cvar in WholeVariables)
        {
            state.Variables.Add(new WGFieldResponseVariableEntry(cvar.Name, _cfg.GetCVar(cvar), cvar.DefaultValue));
        }

        foreach (var discipline in _proto.EnumeratePrototypes<WGPsionicDisciplinePrototype>().OrderBy(d => d.Order))
        {
            state.Disciplines.Add(new WGFieldResponseNamedEntry(discipline.ID, Loc.GetString(discipline.Name), true));
        }

        foreach (var power in _proto.EnumeratePrototypes<WGPsionicPowerPrototype>().OrderBy(p => p.Order))
        {
            if (power.Page == WGPsionicPage.Keystone)
                state.Keystones.Add(new WGFieldResponseNamedEntry(power.ID, Loc.GetString(power.Name), KeystoneAllowed(power.ID)));
        }

        var now = _timing.CurTime;
        foreach (var session in _players.Sessions.OrderBy(s => s.Name))
        {
            if (session.AttachedEntity is not { } uid)
                continue;

            var psion = CompOrNull<WGPsionComponent>(uid);
            if (psion == null && !HasComp<MobStateComponent>(uid))
                continue;

            var entry = new WGFieldResponsePlayerEntry
            {
                Entity = GetNetEntity(uid),
                Name = Name(uid),
                Player = session.Name,
                Psion = psion != null,
                Company = CompOrNull<WGFieldExposureComponent>(uid)?.Company ?? 0f,
                Chrome = psion?.Chrome ?? _bodies.HasChrome(uid),
                Fits = Fits(uid),
            };
            if (psion != null)
            {
                entry.Rank = psion.Rank;
                entry.Primary = psion.Primary?.Id;
                entry.Secondary = psion.Secondary?.Id;
                entry.Holds = psion.Holds;
                entry.Capacity = _psionics.Capacity(psion);
                entry.Debt = psion.Debt;
                entry.Attention = psion.Attention;
                entry.Rung = psion.Rung;
                entry.BloodPaid = psion.BloodPaid;
                entry.Stilled = (float) Math.Max(0, (psion.StilledUntil - now).TotalSeconds);
                entry.Field = psion.Field;
                entry.Quiet = psion.Quiet;
                if (_cfg.GetCVar(WGPsionicsCVars.Enabled)
                    && TryComp<Content.Shared._WG.Psionics.Undertow.WGPsionicLookingComponent>(uid, out var look)
                    && look.SampleMap == Transform(uid).MapUid && look.SampleUntil > now)
                    entry.AmbientInterference = look.Background;
                entry.Experience = psion.Experience;
                entry.Needed = _progression.Needed(psion);
                entry.TrialReady = psion.TrialReady;
                entry.UndercurrentBarred = psion.UndercurrentBarred;
                entry.Astral = psion.Astral;
                entry.Keystones = psion.Keystones.Select(k => k.Id).ToList();
            }

            state.Players.Add(entry);
        }

        return state;
    }

    /// <summary>Does what a panel asked. Returns what to tell the storyteller, already localized, and whether it went wrong.</summary>
    public (string? Status, bool Error) HandlePanel(ICommonSession admin, EuiMessageBase msg)
    {
        var by = $"{admin:player}";
        switch (msg)
        {
            case WGFieldResponseSwitchMessage set:
                foreach (var (which, cvar) in Switches)
                {
                    if (which != set.Which)
                        continue;

                    _cfg.SetCVar(cvar, set.On);
                    _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{by} set the switch {set.Which} to {set.On}");
                    return (Loc.GetString("wg-response-panel-done"), false);
                }

                return (Loc.GetString("wg-response-panel-unknown"), true);

            case WGFieldResponseVariableMessage variable when float.IsFinite(variable.Value):
                foreach (var cvar in Variables)
                {
                    if (cvar.Name != variable.CVar)
                        continue;

                    _cfg.SetCVar(cvar, Math.Max(0f, variable.Value));
                    _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{by} set {cvar.Name} to {variable.Value}");
                    return (Loc.GetString("wg-response-panel-done"), false);
                }

                foreach (var cvar in WholeVariables)
                {
                    if (cvar.Name != variable.CVar)
                        continue;

                    _cfg.SetCVar(cvar, Math.Max(0, (int) MathF.Round(variable.Value)));
                    _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{by} set {cvar.Name} to {variable.Value}");
                    return (Loc.GetString("wg-response-panel-done"), false);
                }

                return (Loc.GetString("wg-response-panel-unknown"), true);

            case WGFieldResponseKeystoneMessage keystone:
                if (!_proto.TryIndex<WGPsionicPowerPrototype>(keystone.Keystone, out var power) || power.Page != WGPsionicPage.Keystone)
                    return (Loc.GetString("wg-response-panel-unknown"), true);

                SetKeystoneAllowed(power.ID, keystone.Allowed);
                _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{by} {(keystone.Allowed ? "released" : "held back")} the Keystone {power.ID}");
                return (Loc.GetString("wg-response-panel-done"), false);

            case WGFieldResponseAnnounceMessage announce:
                return Announce(announce.Mode, announce.Sender, announce.Title, announce.Body, announce.Chip, by) is { } error
                    ? (Loc.GetString(error), true)
                    : (Loc.GetString("wg-response-panel-sent"), false);

            case WGFieldResponsePresenceMessage presence:
                Presence(presence.Strength, presence.Line, by);
                return (Loc.GetString("wg-response-panel-sent"), false);

            case WGFieldResponseFloorMessage floor:
                if (admin.AttachedEntity is not { } actor || _floor.Nearest(actor, 14) is not { } near)
                    return (Loc.GetString("cmd-wg_floor-no-floor"), true);

                if (!_floor.Project(near.Grid, near.At, floor.Act))
                    return (Loc.GetString("cmd-wg_floor-no-room"), true);

                _adminLog.Add(LogType.WGPsionics, LogImpact.Medium,
                    $"{by} sent {floor.Act} to the sensor floor at {near.At} on {ToPrettyString(near.Grid.Owner)}");
                return (Loc.GetString("cmd-wg_floor-done"), false);

            case WGFieldResponseAnomalyMessage anomaly:
                return OrderAnomaly(admin, anomaly.Order, by);

            case WGFieldResponseActMessage act:
                return Act(act, by);
        }

        return (null, false);
    }

    /// <summary>Where a storyteller is, if they are on a map at all.</summary>
    private bool TryHere(ICommonSession? who, out MapCoordinates here)
    {
        here = default;
        if (who?.AttachedEntity is not { } body)
            return false;

        here = _transform.GetMapCoordinates(body);
        return here.MapId != MapId.Nullspace;
    }

    /// <summary>Where the anomaly is on the map a storyteller is on, in words.</summary>
    private string AnomalyLine(ICommonSession? viewer)
    {
        if (!TryHere(viewer, out var here))
            return Loc.GetString("wg-response-panel-anomaly-nowhere");

        if (_anomaly.Find(here.MapId) is not { } anomaly)
            return Loc.GetString("wg-response-panel-anomaly-none");

        var at = _transform.GetWorldPosition(anomaly);
        return Loc.GetString("wg-response-panel-anomaly-at",
            ("x", (int) at.X),
            ("y", (int) at.Y),
            ("distance", (int) (at - here.Position).Length()),
            ("held", CompOrNull<WGFieldAnomalyComponent>(anomaly)?.Held ?? false));
    }

    /// <summary>The anomaly, on the map the storyteller is on.</summary>
    private (string? Status, bool Error) OrderAnomaly(ICommonSession admin, WGFieldResponseAnomalyOrder order, string by)
    {
        if (!TryHere(admin, out var here))
            return (Loc.GetString("wg-response-panel-anomaly-nowhere"), true);

        switch (order)
        {
            case WGFieldResponseAnomalyOrder.Summon:
                _anomaly.Summon(here);
                _anomaly.SendTo(here.MapId, here.Position);
                break;
            case WGFieldResponseAnomalyOrder.Under:
                if (_shrines.NearestTo(here) is not { } shrine)
                    return (Loc.GetString("wg-response-panel-anomaly-no-shrine"), true);

                _anomaly.SendUnder(_transform.GetMapCoordinates(shrine));
                break;
            case WGFieldResponseAnomalyOrder.Release when _anomaly.Find(here.MapId) != null:
                _anomaly.Release(here.MapId);
                break;
            case WGFieldResponseAnomalyOrder.Dismiss when _anomaly.Find(here.MapId) != null:
                _anomaly.Dismiss(here.MapId);
                break;
            default:
                return (Loc.GetString("wg-response-panel-anomaly-none"), true);
        }

        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{by} gave the anomaly the order {order} on map {here.MapId} at {here.Position}");
        return (Loc.GetString("wg-response-panel-done"), false);
    }

    /// <summary>One thing done to one player.</summary>
    private (string? Status, bool Error) Act(WGFieldResponseActMessage msg, string by)
    {
        if (!TryGetEntity(msg.Target, out var target) || !Exists(target) || !float.IsFinite(msg.Number))
            return (Loc.GetString("wg-response-panel-gone"), true);

        var uid = target.Value;
        var done = (Loc.GetString("wg-response-panel-done"), false);
        var text = Clean(msg.Text, WGFieldResponseLimits.MaxLine, false);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{by} used {msg.Act} on {ToPrettyString(uid):player} ({msg.Number}, {text})");

        // What can be done to someone who is not a psion.
        switch (msg.Act)
        {
            case WGFieldResponseAct.SetRank:
                var existing = CompOrNull<WGPsionComponent>(uid);
                if (_psionics.MakePsion(uid, (int) msg.Number, existing?.Primary, existing?.Secondary) == null)
                    return (Loc.GetString("wg-response-panel-synthetic"), true);

                if (existing == null)
                    _chatHooks.Private(uid, Loc.GetString("wg-psionics-ways-woken"));

                return done;
            case WGFieldResponseAct.Offer:
                return Offer(uid, by) ? done : (Loc.GetString("wg-response-panel-no-offer"), true);
            case WGFieldResponseAct.Headache:
                Headache(uid);
                return done;
            case WGFieldResponseAct.Nosebleed:
                Nosebleed(uid);
                return done;
            case WGFieldResponseAct.Whisper:
                Whisper(uid, text.Length > 0 ? text : null);
                return done;
            case WGFieldResponseAct.Eyes:
                Eyes(uid, text.Length > 0 ? text : null);
                return done;
            case WGFieldResponseAct.BeSilent:
                BeSilent(uid);
                return done;
        }

        if (!TryComp<WGPsionComponent>(uid, out var psion))
            return (Loc.GetString("wg-response-panel-not-psion"), true);

        var ent = new Entity<WGPsionComponent>(uid, psion);
        switch (msg.Act)
        {
            case WGFieldResponseAct.SetPrimary:
                _psionics.SetDisciplines(ent, Discipline(text), psion.Secondary);
                break;
            case WGFieldResponseAct.SetSecondary:
                _psionics.SetDisciplines(ent, psion.Primary, Discipline(text));
                break;
            case WGFieldResponseAct.Remove:
                _psionics.RemovePsion(uid);
                break;
            case WGFieldResponseAct.SetHolds:
                _psionics.SetHolds(ent, (int) msg.Number, psion.Debt);
                break;
            case WGFieldResponseAct.SetAttention:
                SetAttention(ent, msg.Number);
                break;
            case WGFieldResponseAct.GrantExperience:
                _progression.Grant(ent, msg.Number);
                break;
            case WGFieldResponseAct.GrantKeystone:
                if (!_psionics.GrantKeystone(ent, text))
                    return (Loc.GetString("wg-response-panel-unknown"), true);
                break;
            case WGFieldResponseAct.RevokeKeystone:
                if (!_psionics.RevokeKeystone(ent, text))
                    return (Loc.GetString("wg-response-panel-unknown"), true);
                break;
            case WGFieldResponseAct.BarUndercurrent:
                _psionics.SetUndercurrentBarred(ent, msg.Number > 0f);
                break;
            case WGFieldResponseAct.SetAstral:
                _psionics.SetAstral(ent, msg.Number > 0f);
                break;
            case WGFieldResponseAct.Still:
                Still(ent, TimeSpan.FromMinutes(Math.Clamp(msg.Number, 0.1f, 120f)));
                break;
            case WGFieldResponseAct.Release:
                Release(ent);
                break;
            case WGFieldResponseAct.Boost:
                Boost(ent);
                break;
            default:
                return (Loc.GetString("wg-response-panel-unknown"), true);
        }

        return done;
    }

    private static ProtoId<WGPsionicDisciplinePrototype>? Discipline(string id)
    {
        return id.Length > 0 ? new ProtoId<WGPsionicDisciplinePrototype>(id) : (ProtoId<WGPsionicDisciplinePrototype>?) null;
    }
}
