using System.Linq;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Wolfmed.Medical;
using Content.Server._WG.Wolfmed.Wounds;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Wolfmed.Examine;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Mend;

/// <summary>
/// Mend's two touches. Ease moves pain further away for a while, and Transference closes somebody's worst wound, which opens
/// on the psion at half the size.
/// </summary>
public sealed partial class WGPsionicMendSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private PainSystem _pain = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WolfmedReagentWoundMendSystem _mend = default!;
    [Dependency] private WolfmedVisualInspectionSystem _look = default!;
    [Dependency] private WoundFractureSystem _fractures = default!;
    [Dependency] private WoundSystem _wounds = default!;

    /// <summary>What Ease goes by among everything else that dulls a body's pain.</summary>
    private const string EaseId = "WGPsionicEase";

    /// <summary>Whether a psion is aiming at this part. Aiming at the torso, where everybody's aim starts, is no choice.</summary>
    public bool IsAimedAt(EntityUid psion, BodyPartComponent part)
    {
        if (CompOrNull<TargetingComponent>(psion)?.Target is not { } aim)
            return false;

        var (type, side) = _body.ConvertTargetBodyPart(aim);
        return type != BodyPartType.Torso && part.PartType == type && part.Symmetry == side;
    }

    /// <summary>
    /// Dulls somebody's pain, fading over the time given. Used again it is topped up, never doubled. False, with why, if
    /// nothing hurts.
    /// </summary>
    public bool Ease(EntityUid target, float amount, TimeSpan time, float recovery, out string? refusal)
    {
        refusal = null;
        if (_bodies.IsDead(target) || !TryComp<PainComponent>(target, out var pain) || _pain.GetPain((target, pain)) <= FixedPoint2.Zero)
        {
            refusal = Loc.GetString("wg-psionics-ease-nothing");
            return false;
        }

        pain.SuppressionModifiers.Remove(EaseId);
        if (!_pain.SuppressPain((target, pain), EaseId, amount, time, recovery))
            return false;

        _popup.PopupEntity(Loc.GetString("wg-psionics-ease-felt"), target, target, PopupType.Medium);
        return true;
    }

    /// <summary>
    /// Takes one wound off somebody, a broken bone as well: on the part the psion is aiming at, or else the worst there is.
    /// The psion has a share of it in the same place, up to <paramref name="most"/>. False, with why, if there is none to take.
    /// </summary>
    public bool Transfer(EntityUid psion, EntityUid target, float share, float most, out string? refusal)
    {
        refusal = null;
        if (psion == target || _bodies.IsDead(target) || Pick(psion, target) is not { } wound)
        {
            var pumps = psion != target && !_bodies.IsDead(target) && _body.GetBodyChildren(target).Any(limb => _wounds.GetWounds(limb.Id).Any(IsPumping));
            refusal = Loc.GetString(pumps ? "wg-psionics-transference-pumping" : "wg-psionics-transference-nothing");
            return false;
        }

        var part = wound.Comp.HoldingPart;
        var kind = wound.Comp.Prototype;
        var severity = wound.Comp.Severity.Float();
        var grade = CompOrNull<WoundFractureComponent>(wound)?.Grade;
        if (!(grade == null ? _mend.Close(target, wound) : _fractures.TryMend(wound.AsNullable())) || !TryComp<BodyPartComponent>(part, out var comp))
            return false;

        var name = _look.PartName(part, comp);
        _popup.PopupEntity(Loc.GetString("wg-psionics-transference-closed", ("part", name)), target, target, PopupType.Medium);

        // Whoever lacks the limb carries it in the chest.
        var own = _body.GetBodyChildrenOfType(psion, comp.PartType, symmetry: comp.Symmetry)
            .Concat(_body.GetBodyChildrenOfType(psion, BodyPartType.Torso)).FirstOrDefault();
        if (!own.Id.Valid)
            return true;

        // A bone breaks one grade less badly.
        if (grade == null)
            _wounds.CreateOrMergeWound(own.Id, kind, FixedPoint2.New(MathF.Min(severity * share, most)));
        else if (grade > FractureGrade.Hairline)
            _fractures.Break(own.Id, grade.Value - 1);

        _popup.PopupEntity(Loc.GetString("wg-psionics-transference-taken", ("part", _look.PartName(own.Id, own.Component))), psion, psion,
            PopupType.MediumCaution);
        return true;
    }

    /// <summary>The wound to take: the worst on the part they aim at, or the worst anywhere.</summary>
    private Entity<WoundComponent>? Pick(EntityUid psion, EntityUid target)
    {
        Entity<WoundComponent>? best = null;
        var bestAimed = false;
        foreach (var (part, comp) in _body.GetBodyChildren(target))
        {
            var aimed = IsAimedAt(psion, comp);
            foreach (var wound in _wounds.GetWounds(part))
            {
                if (!CanClose(wound) || best is { } found && (bestAimed && !aimed || bestAimed == aimed && wound.Comp.Severity <= found.Comp.Severity))
                    continue;

                best = wound;
                bestAimed = aimed;
            }
        }

        return best;
    }

    /// <summary>A cut artery, which nothing closes until something holds it: a tourniquet, a clamp or Staunch.</summary>
    private bool IsPumping(Entity<WoundComponent> wound)
    {
        return _proto.TryIndex(wound.Comp.Prototype, out var prototype)
            && prototype.TryGetBehavior(wound.Comp.Severity, out WolfmedArterialBleedBehavior behavior) && behavior.RequiresStoppedBleedToTreat
            && TryComp<WoundBleedingComponent>(wound, out var bleeding) && bleeding.CurrentRate > 0f;
    }

    /// <summary>
    /// Whether a wound is one flesh can close by itself. A lodged round, dead tissue, a cut tendon or a stump is a surgeon's.
    /// </summary>
    private bool CanClose(Entity<WoundComponent> wound)
    {
        if (wound.Comp.State is not (WoundState.Open or WoundState.Stabilized) || wound.Comp.Severity <= FixedPoint2.Zero)
            return false;

        if (TryComp<WoundFractureComponent>(wound, out var fracture))
            return fracture.Grade != FractureGrade.None && fracture.Treatment != FractureTreatment.Mended;

        if (!_proto.TryIndex(wound.Comp.Prototype, out var prototype) || prototype.HealingMultiplier <= 0f || prototype.DamageTypes.Count == 0)
            return false;

        var attempt = new WoundTreatmentAttemptEvent(wound.Comp.HoldingPart, wound.Owner, wound.Comp.Severity);
        RaiseLocalEvent(wound.Comp.HoldingPart, ref attempt);
        RaiseLocalEvent(wound.Owner, ref attempt);
        return !attempt.Cancelled;
    }
}
