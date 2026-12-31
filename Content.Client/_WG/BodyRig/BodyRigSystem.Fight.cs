using Content.Shared._WG.BodyRig;
using Content.Shared._WG.MeleeCombat;
using Content.Shared.CombatMode;
using Content.Shared.Hands.Components;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Client._WG.BodyRig;

// Blows with long weapons. Every client near is told of a windup and of a blow by the melee system, so nothing more is sent. A
// strike is drawn in place of what the body does otherwise, which goes on underneath, and never waits: one whose frames aren't all
// here isn't shown, and the game draws the blow as for any body. A body on its way to another pose finishes that first.
public sealed partial class BodyRigSystem
{
    [Dependency] private SharedCombatModeSystem _combatMode = default!;
    [Dependency] private WGMeleeCombatSystem _melee = default!;

    /// <summary>How long after a light blow the next is swung back, in seconds.</summary>
    private const float SwingsBackWithin = 3;

    /// <summary>How long a body stays wound up when that is over but the blow isn't here, in milliseconds: others hear of the two one by one.</summary>
    private const float WoundUp = 120;

    /// <summary>A strike that is shown.</summary>
    private sealed class Blow
    {
        /// <summary>Its number (<see cref="BodyRigData.StrikeOf"/>).</summary>
        public int Number;

        /// <summary>The frame it shows.</summary>
        public BodyRigPosed? Shows;

        /// <summary>How far into it the body is, in milliseconds, or how long ago the windup was over; less than 0 until it is first drawn.</summary>
        public double Time = -1;

        public bool IsWindup;
    }

    /// <summary>Whether a body shows a blow of its own now, for which the game needs no second weapon.</summary>
    public bool IsStriking(EntityUid uid)
    {
        return _worn.TryGetValue(uid, out var worn) && worn.Flow.Strikes is { IsWindup: false };
    }

    /// <summary>
    /// Has a body show a blow its wearer deals. False when it has nothing for that, or not yet, and the game draws it.
    /// </summary>
    public bool TryStrike(EntityUid uid, WGMeleeEffect effect, EntityUid? weapon)
    {
        if (!_worn.TryGetValue(uid, out var worn) || worn.Variant.Poses.Count == 0)
            return false;

        var flow = worn.Flow;
        if (effect == WGMeleeEffect.Feinted)
            flow.Strikes = null;

        var light = effect is WGMeleeEffect.LightStrike or WGMeleeEffect.RiposteStrike;
        if (!light && effect != WGMeleeEffect.HeavyReleased || weapon is not { } swung || !CanStrike(uid, flow) || !IsSwung(swung))
            return false;

        var back = light && !flow.SwungBack && (_timing.CurTime - flow.Swung).TotalSeconds < SwingsBackWithin;
        var blow = !light ? BodyRigBlow.Release : back ? BodyRigBlow.SwingBack : BodyRigBlow.Swing;
        if (light)
            (flow.Swung, flow.SwungBack) = (_timing.CurTime, back);

        // Whatever is shown still is over.
        flow.Strikes = null;
        if (worn.Variant.Rig.StrikeFor(flow.At.Pose, blow, AttackOf(uid, swung)) is not { } strike || !AreHere(worn.Variant, strike))
            return false;

        flow.Strikes = new Blow { Number = strike };
        return true;
    }

    /// <summary>The frame of the blow a body deals or winds up, or null when it does neither.</summary>
    private BodyRigPosed? Struck(EntityUid uid, Worn worn, float frameTime)
    {
        var flow = worn.Flow;
        if (!CanStrike(uid, flow))
        {
            flow.Strikes = null;
            return null;
        }

        if (TryComp<WGMeleeCombatantComponent>(uid, out var fighter)
            && fighter.WindupWeapon is { } weapon
            && IsSwung(weapon)
            && worn.Variant.Rig.StrikeFor(flow.At.Pose, BodyRigBlow.Windup, AttackOf(uid, weapon)) is { } windup)
        {
            if (flow.Strikes is not { IsWindup: true } winds || winds.Number != windup)
                flow.Strikes = winds = new Blow { Number = windup, IsWindup = true };

            var animation = worn.Variant.Rig.Animation(BodyRigTrigger.Strike, windup)!;
            var share = Math.Min(_melee.WindupShare(fighter) * animation.Length, animation.Length - 1);
            winds.Time = 0;
            return Show(winds, animation.FrameAt(share));
        }

        if (flow.Strikes is not { } blow)
            return null;

        blow.Time = blow.Time < 0 ? 0 : blow.Time + Math.Min(frameTime * 1000, MostGone);
        if (BodyRigData.PoseOfStrike(blow.Number) == flow.At.Pose)
        {
            if (blow.IsWindup && blow.Time < WoundUp)
                return blow.Shows;

            if (!blow.IsWindup && worn.Variant.Rig.Animation(BodyRigTrigger.Strike, blow.Number)?.FrameAt(blow.Time) is >= 0 and var frame)
                return Show(blow, frame);
        }

        flow.Strikes = null;
        return null;

        BodyRigPosed? Show(Blow shown, int index)
        {
            if (PosedOf(worn.Variant, BodyRigTrigger.Strike, shown.Number, index) is { } posed && BakePose(worn.Variant, posed))
                shown.Shows = posed;

            return shown.Shows;
        }
    }

    /// <summary>Whether a body is where its strikes begin: in a pose or standing, on its feet.</summary>
    private bool CanStrike(EntityUid uid, Flow flow)
    {
        return _animate && flow.Arrived && !_shown.ContainsKey(uid) && !_walked.ContainsKey(uid) && !_standing.IsDown(uid);
    }

    /// <summary>Whether all frames of a strike are made. Those that aren't are asked for.</summary>
    private bool AreHere(BodyRigVariant variant, int strike)
    {
        var here = true;
        foreach (var posed in FramesOf(variant, BodyRigTrigger.Strike, strike))
        {
            here &= BakePose(variant, posed, false);
        }

        return here;
    }

    /// <summary>Whether a weapon is swung as the strikes show it: large, and no gun.</summary>
    private bool IsSwung(EntityUid weapon)
    {
        return IsWeapon(weapon) && IsLong(weapon) && !HasComp<GunComponent>(weapon);
    }

    /// <summary>The long weapon somebody fights with, or null.</summary>
    private EntityUid? ArmedWith(EntityUid uid)
    {
        return _combatMode.IsInCombatMode(uid)
               && TryComp<HandsComponent>(uid, out var hands)
               && hands.ActiveHandEntity is { } held
               && IsSwung(held)
            ? held
            : null;
    }

    private BodyRigAttack AttackOf(EntityUid uid, EntityUid weapon)
    {
        return _melee.CurrentMode(uid, weapon).Mark switch
        {
            WGMeleeModeMark.Slash => BodyRigAttack.Slash,
            WGMeleeModeMark.Stab => BodyRigAttack.Stab,
            WGMeleeModeMark.Strike => BodyRigAttack.Blunt,
            WGMeleeModeMark.Sunder => BodyRigAttack.Sunder,
            _ => BodyRigAttack.Any,
        };
    }
}
