using Content.Shared._WG.Psionics;
using Content.Shared.Database;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Psionics;

/// <summary>
/// The gate. Every power, from the wheel or the hotbar, comes through here: who may use it, on whom, what it costs,
/// the silence it makes and its effect on exposure.
/// </summary>
public sealed partial class WGPsionicsSystem
{
    /// <summary>A power's target can be this far away and still count as in sight; the action sets the real reach.</summary>
    private const float SightRange = 40f;
    private const float SpendTellSeconds = 0.4f;
    private const float CapstoneTellSeconds = 1f;

    /// <summary>How long a burnout lasts, unless they rest somewhere closed.</summary>
    private const float BurnoutSeconds = 360f;

    private void InitializeCast()
    {
        SubscribeLocalEvent<WGPsionComponent, WGPsionicInstantActionEvent>(OnInstant);
        SubscribeLocalEvent<WGPsionComponent, WGPsionicEntityActionEvent>(OnEntity);
        SubscribeLocalEvent<WGPsionComponent, WGPsionicWorldActionEvent>(OnWorld);
        SubscribeLocalEvent<WGPsionComponent, WGPsionicEntityWorldActionEvent>(OnEntityWorld);
    }

    private void OnInstant(Entity<WGPsionComponent> ent, ref WGPsionicInstantActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TryCast(ent, args.Power, null, null);
    }

    private void OnEntity(Entity<WGPsionComponent> ent, ref WGPsionicEntityActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TryCast(ent, args.Power, args.Target, null);
    }

    private void OnWorld(Entity<WGPsionComponent> ent, ref WGPsionicWorldActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TryCast(ent, args.Power, null, args.Target);
    }

    private void OnEntityWorld(Entity<WGPsionComponent> ent, ref WGPsionicEntityWorldActionEvent args)
    {
        // A click on bare floor names nobody, and not null.
        if (!args.Handled)
            args.Handled = TryCast(ent, args.Power, args.Entity is { Valid: true } entity ? entity : null, args.Coords);
    }

    /// <summary>
    /// Uses a power. Checks everything that could refuse it, takes its Holds, runs its effects and makes its silence.
    /// False, with a word to the psion, if it didn't happen; nothing is spent then.
    /// </summary>
    public bool TryCast(Entity<WGPsionComponent> ent, ProtoId<WGPsionicPowerPrototype> id, EntityUid? target, EntityCoordinates? coords)
    {
        var psion = ent.Comp;
        var user = ent.Owner;
        if (!_proto.TryIndex(id, out var power) || !psion.Powers.Contains(id))
            return false;

        if (!_cfg.GetCVar(WGPsionicsCVars.Enabled))
            return Refuse(user, "wg-psionics-refuse-off");

        if (psion.BurnoutRemaining > 0f && (power.Cost > 0 || power.SpendsAll || power.SpendsAllOnSpot
            || id == WGPsionics.Overdraw || id == WGPsionics.BeStill))
            return Refuse(user, "wg-psionics-burnout");

        if (power.Effects.Count == 0)
            return Refuse(user, "wg-psionics-refuse-unready");

        // A shrine can't be marked, held or swapped with. What can be aimed at a spot lands where it stands.
        if (target is { } thing && _intangible.IsBodiless(thing))
        {
            if (coords == null)
                return Refuse(user, "wg-psionics-nothing-to-hold");

            target = null;
        }

        if (_bodies.IsCarried(user))
            return Refuse(user, "wg-psionics-refuse-carried");

        if (_bodies.CannotAct(user))
            return false;

        var attempt = new WGPsionicCastAttemptEvent(user, power, target);
        RaiseLocalEvent(user, ref attempt, true);
        if (attempt.Cancelled)
            return Refuse(user, attempt.Reason ?? "wg-psionics-nothing-to-hold");

        target = attempt.Target;
        var scale = 1f;
        if (target is { } aimed && aimed != user)
        {
            if (power.NeedsSight && !_examine.InRangeUnOccluded(user, aimed, SightRange))
                return Refuse(user, "wg-psionics-refuse-sight");

            // Every refusal that would tell a psion something about the other player reads the same.
            if (power.NeedsMind && !_bodies.IsLivingMind(aimed)
                || power.Consent is { } consent && !_consent.HasConsent(aimed, consent))
                return Refuse(user, "wg-psionics-nothing-to-hold");

            if (power.SyntheticImmune && _bodies.IsSynthetic(aimed))
                return Refuse(user, "wg-psionics-refuse-synthetic");

            if (power.ChromeResists && _bodies.HasChrome(aimed))
                scale = _cfg.GetCVar(WGPsionicsCVars.ChromeFactor);

            if (_coherency.Supports(user, power, aimed))
                scale *= _coherency.Factor(user, aimed);
        }
        else if (coords is { } spot && power.NeedsSight && !_examine.InRangeUnOccluded(user, spot, SightRange))
        {
            return Refuse(user, "wg-psionics-refuse-sight");
        }

        var all = power.SpendsAll || power.SpendsAllOnSpot && target == null;
        var price = attempt.Price ?? power.Cost;
        var extra = price > 0 ? attempt.ExtraCost : 0;
        var cost = all && price > 0 ? Math.Max(price + extra, psion.Holds) : price + extra;
        var holds = psion.Holds;
        var debt = psion.Debt;
        var maxDebt = _cfg.GetCVar(WGPsionicsCVars.OverdrawMax);
        if (!WGPsionicHolds.TrySpend(ref holds, ref debt, cost, psion.OverdrawArmed && !attempt.NoBorrow,
                maxDebt, out var borrowed))
            return Refuse(user, "wg-psionics-refuse-holds", ("cost", cost), ("holds", psion.Holds));

        var cast = new WGPsionicCastArgs(EntityManager, user, psion, power)
        {
            Target = target,
            Coords = coords ?? Transform(target ?? user).Coordinates,
            Spent = cost - extra,
            Scale = scale,
        };

        for (var i = 0; i < power.Effects.Count; i++)
        {
            if (!power.Effects[i].Cast(cast) && i == 0)
                return RefuseText(user, cast.Refusal ?? Loc.GetString("wg-psionics-nothing-to-hold"));
        }

        psion.Holds = holds;
        psion.Debt = debt;
        if (cost > 0)
        {
            psion.Slip = 0f;
            psion.OverdrawArmed = false;
            EndStill(ent, false);
        }

        if (borrowed > 0)
            PayInBlood(ent, borrowed, debt >= maxDebt);

        Tell(user, power, cast.Coords, psion.Colour);
        _responses.Notice(ent, power, cost, borrowed);
        if (power.Hostile || target != null && target != user)
        {
            _adminLog.Add(LogType.WGPsionics,
                power.Hostile ? LogImpact.Medium : LogImpact.Low,
                $"{ToPrettyString(user):player} used {power.ID} on {(target is { } t ? ToPrettyString(t) : "a spot")} at {_transform.GetMapCoordinates(user)} for {cost} Holds, {borrowed} of them borrowed");
        }

        var used = new WGPsionicPowerUsedEvent(user, power, target, cast.Coords, cost, borrowed);
        RaiseLocalEvent(user, ref used, true);
        UpdateAlert(ent);
        Dirty(ent);
        return true;
    }

    /// <summary>The blood price of a borrowed Hold: a nosebleed, stamina and, by chance, the brain. The last one that can be borrowed blacks them out.</summary>
    private void PayInBlood(Entity<WGPsionComponent> ent, int borrowed, bool last)
    {
        _bodies.Nosebleed(ent, 0.3f * borrowed);
        // A first borrow always gives a warning. Only borrowing again while strained risks an injury.
        var psion = ent.Comp;
        var risk = Math.Clamp(_cfg.GetCVar(WGPsionicsCVars.OverdrawBrainChance), 0f, 1f) * psion.Strain / 3f;
        var hurt = risk > 0f && _random.Prob(risk);
        Burn(ent, borrowed);
        if (hurt)
            _bodies.BrainDamage(ent, _cfg.GetCVar(WGPsionicsCVars.OverdrawBrain) * borrowed);
        _bodies.StaminaDamage(ent, _cfg.GetCVar(WGPsionicsCVars.OverdrawStamina) * borrowed);
        Breach(ent);
        var message = "wg-psionics-overdraw";
        if (last)
        {
            _stun.TryParalyze(ent, TimeSpan.FromSeconds(_cfg.GetCVar(WGPsionicsCVars.OverdrawBlackout)), true);
            var blackout = new WGPsionicBlackoutEvent(ent);
            RaiseLocalEvent(ref blackout);
            var now = _timing.CurTime;
            if (now < psion.BlackoutWindow)
            {
                BurnOut(ent);
                message = "wg-psionics-burnout";
            }
            else
            {
                psion.BlackoutWindow = now + TimeSpan.FromMinutes(10);
                message = "wg-psionics-overdraw-blackout";
            }
        }

        _popup.PopupEntity(Loc.GetString(message), ent, ent, PopupType.LargeCaution);
        if (hurt)
            _popup.PopupEntity(Loc.GetString("wg-psionics-overdraw-brain"), ent, ent, PopupType.LargeCaution);
    }

    /// <summary>Shows an Esper their own view breaking, the first time they are burnt this badly.</summary>
    private void Breach(Entity<WGPsionComponent> ent)
    {
        if (ent.Comp.Strain < WGPsionComponent.MaxStrain || ent.Comp.SawBreach || !TryComp<ActorComponent>(ent, out var actor))
            return;

        ent.Comp.SawBreach = true;
        RaiseNetworkEvent(new WGPsionicBreachEvent(), actor.PlayerSession);
    }

    /// <summary>
    /// Burns an Esper out for a full interval, starting now. The body recovers on its own. Neither their power level nor a
    /// storyteller's Stilling is touched.
    /// </summary>
    public void BurnOut(Entity<WGPsionComponent> ent)
    {
        var psion = ent.Comp;
        psion.BlackoutWindow = TimeSpan.Zero;
        psion.BurnoutRemaining = BurnoutSeconds;
        psion.Holds = 0;
        psion.Progress = 0f;
        EndStill(ent, false);
        UpdateAlert(ent);
        Dirty(ent);
    }

    /// <summary>
    /// The price of going past what anybody can do. The worst burn there is, all at once. For somebody who had it already,
    /// or was burnt out, a whole new burnout.
    /// </summary>
    public void Overreach(Entity<WGPsionComponent> ent)
    {
        _bodies.Nosebleed(ent, 0.6f);
        _bodies.StaminaDamage(ent, _cfg.GetCVar(WGPsionicsCVars.OverdrawStamina));
        if (ent.Comp.Strain >= WGPsionComponent.MaxStrain || ent.Comp.BurnoutRemaining > 0f)
        {
            BurnOut(ent);
            _popup.PopupEntity(Loc.GetString("wg-psionics-burnout"), ent, ent, PopupType.LargeCaution);
            return;
        }

        Burn(ent, WGPsionComponent.MaxStrain);
        Breach(ent);
        _popup.PopupEntity(Loc.GetString("wg-psionics-overreach"), ent, ent, PopupType.LargeCaution);
    }

    /// <summary>The silence a power makes as it lands, for everyone near, and a shimmer in the psion's colour where it touched.</summary>
    public void Tell(EntityUid user, WGPsionicPowerPrototype power, EntityCoordinates at, Color colour)
    {
        if (power.Tell == WGPsionicTell.None)
            return;

        var capstone = power.Tell == WGPsionicTell.Capstone;
        var radius = _cfg.GetCVar(capstone ? WGPsionicsCVars.TellCapstoneRadius : WGPsionicsCVars.TellRadius);
        Tell(_transform.GetMapCoordinates(user), radius, capstone ? CapstoneTellSeconds : SpendTellSeconds, colour,
            capstone ? WGPsionicTellKind.Capstone : WGPsionicTellKind.Spend);
        if (power.Shimmer && at.IsValid(EntityManager))
            Shimmer(at, colour, capstone ? 2f : 0.8f, shape: ShimmerShape(power));
    }

    /// <summary>Modes and safe substitutes inherit the same mark as the rest of their discipline.</summary>
    public static WGShimmerShape ShimmerShape(WGPsionicPowerPrototype power)
    {
        return power.Discipline?.Id switch
        {
            "WGPsionicHush" => WGShimmerShape.Hush,
            "WGPsionicNull" => WGShimmerShape.Null,
            "WGPsionicStasis" => WGShimmerShape.Stasis,
            "WGPsionicFold" => WGShimmerShape.Fold,
            "WGPsionicEcho" => WGShimmerShape.Echo,
            "WGPsionicMend" => WGShimmerShape.Mend,
            _ => WGShimmerShape.Hex,
        };
    }

    /// <summary>A hole in the sound of this size and length, for everyone within it.</summary>
    public void Tell(MapCoordinates at, float radius, float seconds, Color colour, WGPsionicTellKind kind)
    {
        if (at.MapId == MapId.Nullspace || radius <= 0f)
            return;

        var ev = new WGPsionicTellEvent(GetNetCoordinates(_transform.ToCoordinates(at)), radius, seconds, colour, kind);
        RaiseNetworkEvent(ev, Filter.Empty().AddInRange(at, radius));
    }

    /// <summary>The hex shimmer on whatever a power touched, for everyone who can see the place.</summary>
    public void Shimmer(EntityCoordinates at, Color colour, float radius = 0.8f, float seconds = 0.6f,
        WGShimmerShape shape = WGShimmerShape.Hex)
    {
        var ev = new WGPsionicShimmerEvent(GetNetCoordinates(at), colour, radius, seconds, shape);
        RaiseNetworkEvent(ev, Filter.Pvs(at, entityMan: EntityManager));
    }

    /// <summary>How loud it is for a psion, after anything in the module that makes a quiet or a din round them.</summary>
    public WGPsionicListenEvent Listen(EntityUid uid)
    {
        var ambient = _fields.Isolated(uid) ? 0f : _noise.LoudnessFor(uid);
        var ev = new WGPsionicListenEvent(uid, ambient + DefconNoise());
        RaiseLocalEvent(uid, ref ev, true);
        return ev;
    }
}

/// <summary>
/// Raised on a psion, and broadcast, before a power is used. Anything in the module that forbids it cancels here, and a
/// power that already has hold of somebody can put them in <see cref="Target"/>.
/// </summary>
[ByRefEvent]
public record struct WGPsionicCastAttemptEvent(EntityUid Psion, WGPsionicPowerPrototype Power, EntityUid? Target)
{
    public bool Cancelled;

    /// <summary>The Fluent line the psion is shown, if not the usual one.</summary>
    public string? Reason;

    /// <summary>Holds it costs on top of its own price, which buy nothing. Free powers stay free.</summary>
    public int ExtraCost;

    /// <summary>What this use costs in place of the power's own price, when part of it has been paid already.</summary>
    public int? Price;

    /// <summary>Overdraw can't pay for this one.</summary>
    public bool NoBorrow;

    public void Cancel(string reason)
    {
        Cancelled = true;
        Reason = reason;
    }
}

/// <summary>Raised on a psion, and broadcast, after a power went through.</summary>
[ByRefEvent]
public readonly record struct WGPsionicPowerUsedEvent(
    EntityUid Psion,
    WGPsionicPowerPrototype Power,
    EntityUid? Target,
    EntityCoordinates Coords,
    int Cost,
    int Borrowed);

/// <summary>Broadcast when a psion borrowed the last Hold they could and blacked out.</summary>
[ByRefEvent]
public readonly record struct WGPsionicBlackoutEvent(EntityUid Psion);

/// <summary>
/// Raised on a psion, and broadcast, to ask how loud it is for them. A part of the module that makes them a quiet
/// (sunk, inside a silence) lowers <see cref="Loudness"/> and raises <see cref="Multiplier"/>; a dampener sets
/// <see cref="Dampened"/>.
/// </summary>
[ByRefEvent]
public record struct WGPsionicListenEvent(EntityUid Psion, float Loudness)
{
    /// <summary>How much faster than usual they draw.</summary>
    public float Multiplier = 1f;

    /// <summary>Nothing can be drawn and Holds go fast.</summary>
    public bool Dampened;
}
