using System.Linq;
using Content.Server._WG.Psionics.Lab;
using Content.Server._WG.Psionics.Progression;
using Content.Server._WG.Psionics.Scout;
using Content.Server.Administration.Managers;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Null;
using Content.Shared._WG.Psionics.Scout;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Eui;
using Content.Shared.Mobs.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Null;

/// <summary>
/// The director's panel: every psion as Null sees them, her switches and numbers, and everything a storyteller can
/// have her do. The console command wg_psion does the same by hand.
/// </summary>
public sealed partial class WGNullSystem
{
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private WGPsionicScoutSystem _scout = default!;
    [Dependency] private WGPsionicShrineSystem _shrines = default!;
    [Dependency] private WGLivingFloorSystem _floor = default!;

    /// <summary>Panels that are open, kept up to date while they are.</summary>
    public readonly HashSet<WGNullEui> Panels = new();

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
        WGPsionicsCVars.FieldScoutBonus,
        WGPsionicsCVars.FieldScoutRange,
        WGPsionicsCVars.DefconNoise,
        WGPsionicsCVars.ChromeFactor,
        WGPsionicsCVars.AttentionDecay,
        WGPsionicsCVars.AttentionPerHold,
        WGPsionicsCVars.AttentionPerDebt,
        WGPsionicsCVars.StillingMinutes,
        WGPsionicsCVars.SilenceSeconds,
        WGPsionicsCVars.LookThroughSeconds,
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
        WGPsionicsCVars.ShrineScoutChance,
    };

    private static readonly CVarDef<int>[] WholeVariables =
    {
        WGPsionicsCVars.OverdrawMax,
        WGPsionicsCVars.OfferLimit,
        WGPsionicsCVars.PracticeUses,
        WGPsionicsCVars.PracticeBurn,
        WGPsionicsCVars.TradeLevel,
    };

    private static readonly (WGNullSwitch Switch, CVarDef<bool> CVar)[] Switches =
    {
        (WGNullSwitch.Enabled, WGPsionicsCVars.Enabled),
        (WGNullSwitch.Autonomy, WGPsionicsCVars.NullAutonomy),
        (WGNullSwitch.ShipScale, WGPsionicsCVars.ShipScale),
        (WGNullSwitch.Undercurrent, WGPsionicsCVars.Undercurrent),
        (WGNullSwitch.Progression, WGPsionicsCVars.Progression),
        (WGNullSwitch.Offers, WGPsionicsCVars.NullOffers),
    };

    /// <summary>Whether someone may direct Null: storytellers and event staff.</summary>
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
    public WGNullEuiState PanelState(string? status = null, bool error = false, ICommonSession? viewer = null)
    {
        var state = new WGNullEuiState { Status = status, Error = error, Scout = ScoutLine(viewer) };
        foreach (var (which, cvar) in Switches)
        {
            state.Switches[which] = _cfg.GetCVar(cvar);
        }

        foreach (var cvar in Variables)
        {
            state.Variables.Add(new WGNullVariableEntry(cvar.Name, _cfg.GetCVar(cvar), cvar.DefaultValue));
        }

        foreach (var cvar in WholeVariables)
        {
            state.Variables.Add(new WGNullVariableEntry(cvar.Name, _cfg.GetCVar(cvar), cvar.DefaultValue));
        }

        foreach (var discipline in _proto.EnumeratePrototypes<WGPsionicDisciplinePrototype>().OrderBy(d => d.Order))
        {
            state.Disciplines.Add(new WGNullNamedEntry(discipline.ID, Loc.GetString(discipline.Name), true));
        }

        foreach (var power in _proto.EnumeratePrototypes<WGPsionicPowerPrototype>().OrderBy(p => p.Order))
        {
            if (power.Page == WGPsionicPage.Keystone)
                state.Keystones.Add(new WGNullNamedEntry(power.ID, Loc.GetString(power.Name), KeystoneAllowed(power.ID)));
        }

        var now = _timing.CurTime;
        foreach (var session in _players.Sessions.OrderBy(s => s.Name))
        {
            if (session.AttachedEntity is not { } uid)
                continue;

            var psion = CompOrNull<WGPsionComponent>(uid);
            if (psion == null && !HasComp<MobStateComponent>(uid))
                continue;

            var entry = new WGNullPlayerEntry
            {
                Entity = GetNetEntity(uid),
                Name = Name(uid),
                Player = session.Name,
                Psion = psion != null,
                Company = CompOrNull<WGNullRegardComponent>(uid)?.Company ?? 0f,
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
            case WGNullSwitchMessage set:
                foreach (var (which, cvar) in Switches)
                {
                    if (which != set.Which)
                        continue;

                    _cfg.SetCVar(cvar, set.On);
                    _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{by} set Null's switch {set.Which} to {set.On}");
                    return (Loc.GetString("wg-null-panel-done"), false);
                }

                return (Loc.GetString("wg-null-panel-unknown"), true);

            case WGNullVariableMessage variable when float.IsFinite(variable.Value):
                foreach (var cvar in Variables)
                {
                    if (cvar.Name != variable.CVar)
                        continue;

                    _cfg.SetCVar(cvar, Math.Max(0f, variable.Value));
                    _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{by} set {cvar.Name} to {variable.Value}");
                    return (Loc.GetString("wg-null-panel-done"), false);
                }

                foreach (var cvar in WholeVariables)
                {
                    if (cvar.Name != variable.CVar)
                        continue;

                    _cfg.SetCVar(cvar, Math.Max(0, (int) MathF.Round(variable.Value)));
                    _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{by} set {cvar.Name} to {variable.Value}");
                    return (Loc.GetString("wg-null-panel-done"), false);
                }

                return (Loc.GetString("wg-null-panel-unknown"), true);

            case WGNullKeystoneMessage keystone:
                if (!_proto.TryIndex<WGPsionicPowerPrototype>(keystone.Keystone, out var power) || power.Page != WGPsionicPage.Keystone)
                    return (Loc.GetString("wg-null-panel-unknown"), true);

                SetKeystoneAllowed(power.ID, keystone.Allowed);
                _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{by} {(keystone.Allowed ? "released" : "held back")} the Keystone {power.ID}");
                return (Loc.GetString("wg-null-panel-done"), false);

            case WGNullAnnounceMessage announce:
                return Announce(announce.Mode, announce.Sender, announce.Title, announce.Body, announce.Chip, by) is { } error
                    ? (Loc.GetString(error), true)
                    : (Loc.GetString("wg-null-panel-sent"), false);

            case WGNullPresenceMessage presence:
                Presence(presence.Strength, presence.Line, by);
                return (Loc.GetString("wg-null-panel-sent"), false);

            case WGNullFloorMessage floor:
                if (admin.AttachedEntity is not { } actor || _floor.Nearest(actor, 14) is not { } near)
                    return (Loc.GetString("cmd-wg_floor-no-floor"), true);

                if (!_floor.Project(near.Grid, near.At, floor.Act))
                    return (Loc.GetString("cmd-wg_floor-no-room"), true);

                _adminLog.Add(LogType.WGPsionics, LogImpact.Medium,
                    $"{by} sent {floor.Act} to the sensor floor at {near.At} on {ToPrettyString(near.Grid.Owner)}");
                return (Loc.GetString("cmd-wg_floor-done"), false);

            case WGNullScoutMessage scout:
                return OrderScout(admin, scout.Order, by);

            case WGNullActMessage act:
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

    /// <summary>Where the fleet's scout is on the map a storyteller is on, in words.</summary>
    private string ScoutLine(ICommonSession? viewer)
    {
        if (!TryHere(viewer, out var here))
            return Loc.GetString("wg-null-panel-scout-nowhere");

        if (_scout.Scout(here.MapId) is not { } scout)
            return Loc.GetString("wg-null-panel-scout-none");

        var at = _transform.GetWorldPosition(scout);
        return Loc.GetString("wg-null-panel-scout-at",
            ("x", (int) at.X),
            ("y", (int) at.Y),
            ("distance", (int) (at - here.Position).Length()),
            ("held", CompOrNull<WGPsionicScoutComponent>(scout)?.Held ?? false));
    }

    /// <summary>The fleet's scout, on the map the storyteller is on.</summary>
    private (string? Status, bool Error) OrderScout(ICommonSession admin, WGNullScoutOrder order, string by)
    {
        if (!TryHere(admin, out var here))
            return (Loc.GetString("wg-null-panel-scout-nowhere"), true);

        switch (order)
        {
            case WGNullScoutOrder.Summon:
                _scout.Summon(here);
                _scout.SendTo(here.MapId, here.Position);
                break;
            case WGNullScoutOrder.Under:
                if (_shrines.NearestTo(here) is not { } shrine)
                    return (Loc.GetString("wg-null-panel-scout-no-shrine"), true);

                _scout.SendUnder(_transform.GetMapCoordinates(shrine));
                break;
            case WGNullScoutOrder.Release when _scout.Scout(here.MapId) != null:
                _scout.Release(here.MapId);
                break;
            case WGNullScoutOrder.Dismiss when _scout.Scout(here.MapId) != null:
                _scout.Dismiss(here.MapId);
                break;
            default:
                return (Loc.GetString("wg-null-panel-scout-none"), true);
        }

        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{by} gave the fleet's scout the order {order} on map {here.MapId} at {here.Position}");
        return (Loc.GetString("wg-null-panel-done"), false);
    }

    /// <summary>One thing done to one player.</summary>
    private (string? Status, bool Error) Act(WGNullActMessage msg, string by)
    {
        if (!TryGetEntity(msg.Target, out var target) || !Exists(target) || !float.IsFinite(msg.Number))
            return (Loc.GetString("wg-null-panel-gone"), true);

        var uid = target.Value;
        var done = (Loc.GetString("wg-null-panel-done"), false);
        var text = Clean(msg.Text, WGNullLimits.MaxLine, false);
        _adminLog.Add(LogType.WGPsionics, LogImpact.Medium, $"{by} had Null {msg.Act} {ToPrettyString(uid):player} ({msg.Number}, {text})");

        // What can be done to someone who is not a psion.
        switch (msg.Act)
        {
            case WGNullAct.SetRank:
                var existing = CompOrNull<WGPsionComponent>(uid);
                if (_psionics.MakePsion(uid, (int) msg.Number, existing?.Primary, existing?.Secondary) == null)
                    return (Loc.GetString("wg-null-panel-synthetic"), true);

                if (existing == null)
                    _chatHooks.Private(uid, Loc.GetString("wg-psionics-ways-woken"));

                return done;
            case WGNullAct.Offer:
                return Offer(uid, by) ? done : (Loc.GetString("wg-null-panel-no-offer"), true);
            case WGNullAct.Headache:
                Headache(uid);
                return done;
            case WGNullAct.Nosebleed:
                Nosebleed(uid);
                return done;
            case WGNullAct.Whisper:
                Whisper(uid, text.Length > 0 ? text : null);
                return done;
            case WGNullAct.Eyes:
                Eyes(uid, text.Length > 0 ? text : null);
                return done;
            case WGNullAct.BeSilent:
                BeSilent(uid);
                return done;
        }

        if (!TryComp<WGPsionComponent>(uid, out var psion))
            return (Loc.GetString("wg-null-panel-not-psion"), true);

        var ent = new Entity<WGPsionComponent>(uid, psion);
        switch (msg.Act)
        {
            case WGNullAct.SetPrimary:
                _psionics.SetDisciplines(ent, Discipline(text), psion.Secondary);
                break;
            case WGNullAct.SetSecondary:
                _psionics.SetDisciplines(ent, psion.Primary, Discipline(text));
                break;
            case WGNullAct.Remove:
                _psionics.RemovePsion(uid);
                break;
            case WGNullAct.SetHolds:
                _psionics.SetHolds(ent, (int) msg.Number, psion.Debt);
                break;
            case WGNullAct.SetAttention:
                SetAttention(ent, msg.Number);
                break;
            case WGNullAct.GrantExperience:
                _progression.Grant(ent, msg.Number);
                break;
            case WGNullAct.GrantKeystone:
                if (!_psionics.GrantKeystone(ent, text))
                    return (Loc.GetString("wg-null-panel-unknown"), true);
                break;
            case WGNullAct.RevokeKeystone:
                if (!_psionics.RevokeKeystone(ent, text))
                    return (Loc.GetString("wg-null-panel-unknown"), true);
                break;
            case WGNullAct.BarUndercurrent:
                _psionics.SetUndercurrentBarred(ent, msg.Number > 0f);
                break;
            case WGNullAct.SetAstral:
                _psionics.SetAstral(ent, msg.Number > 0f);
                break;
            case WGNullAct.Still:
                Still(ent, TimeSpan.FromMinutes(Math.Clamp(msg.Number, 0.1f, 120f)));
                break;
            case WGNullAct.Release:
                Release(ent);
                break;
            case WGNullAct.LookThrough:
                LookThrough(ent);
                break;
            default:
                return (Loc.GetString("wg-null-panel-unknown"), true);
        }

        return done;
    }

    private static ProtoId<WGPsionicDisciplinePrototype>? Discipline(string id)
    {
        return id.Length > 0 ? new ProtoId<WGPsionicDisciplinePrototype>(id) : (ProtoId<WGPsionicDisciplinePrototype>?) null;
    }
}
