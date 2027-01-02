using Content.Server._WG.Synthetics;
using Content.Server._WG.Wolfmed.Gore;
using Content.Server._WG.Wolfmed.Life;
using Content.Server._WG.Wolfmed.Wounds;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._Onyx.Body.Systems;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.Psionics.Carried;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.PAI;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Psionics.Hooks;

/// <summary>
/// Seam: everything psionics asks of a body it doesn't own. What a body is (synthetic, chromed, alive, which species)
/// and what the blood price does to it (nosebleed, brain, stamina).
/// </summary>
public sealed partial class WGPsionicBodyHooks : EntitySystem
{
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private StaminaSystem _stamina = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private WolfmedLifeSystem _life = default!;
    [Dependency] private OrganHealthSystem _organHealth = default!;
    [Dependency] private WGLowPowerSystem _synthetics = default!;
    [Dependency] private PuddleSystem _puddle = default!;
    [Dependency] private WolfmedGoreSystem _gore = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGPsionicCarriedSystem _carried = default!;
    [Dependency] private SharedWGBiotypeSystem _biotypes = default!;
    [Dependency] private TagSystem _tags = default!;

    [Dependency] private WolfmedElectricalBurnSystem _electrical = default!;
    [Dependency] private WGDormantAugmentsSystem _dormant = default!;

    /// <summary>Tempest leaves the limbs free until its final beat.</summary>
    public void StormHit(EntityUid body, DamageSpecifier damage, EntityUid? origin)
    {
        _electrical.ApplyWithoutSpasm(body, damage, origin);
    }

    private static readonly ProtoId<TagPrototype> Bot = "Bot";

    /// <summary>Blood a nosebleed puts on the floor.</summary>
    private const float NosebleedDrip = 1.5f;

    /// <summary>A borg or a synthetic body: too loud for the field to grip.</summary>
    public bool IsSynthetic(EntityUid uid)
    {
        return HasComp<BorgChassisComponent>(uid) || _synthetics.IsSynthetic(uid);
    }

    /// <summary>
    /// Whether a body was built rather than born, so that nothing makes it a psion. The body decides and not the species: an
    /// IPC or a Synth whose player chose Organic isn't a machine, and anyone else whose player chose Synthetic is.
    /// </summary>
    public bool IsMachine(EntityUid uid)
    {
        return IsSynthetic(uid)
               || _biotypes.GetBiotype(uid) == WGBiotype.Synthetic
               || HasComp<BorgBrainComponent>(uid)
               || HasComp<PAIComponent>(uid)
               || _tags.HasTag(uid, Bot);
    }

    /// <summary>Whether a body carries augments that work. A plain prosthetic isn't one, and a psion's are all dormant.</summary>
    public bool HasChrome(EntityUid uid)
    {
        return !_dormant.AreDormant(uid) && _dormant.HasAugments(uid);
    }

    /// <summary>The brain a body has now, whatever its species calls it.</summary>
    public EntityUid? Brain(EntityUid uid)
    {
        if (!TryComp<BodyComponent>(uid, out var body))
            return null;

        foreach (var (organ, _) in _body.GetBodyOrgans(uid, body))
        {
            if (HasComp<BrainComponent>(organ))
                return organ;
        }

        return null;
    }

    /// <summary>A living creature, awake or not: something with a mind for the field to find.</summary>
    public bool IsLivingMind(EntityUid uid)
    {
        return TryComp<MobStateComponent>(uid, out var state) && !_mobState.IsDead(uid, state);
    }

    public bool IsDead(EntityUid uid)
    {
        return _mobState.IsDead(uid);
    }

    public bool IsIncapacitated(EntityUid uid)
    {
        return _mobState.IsIncapacitated(uid);
    }

    /// <summary>Off their feet for any reason: lying down, knocked down, collapsed or dead.</summary>
    public bool IsLying(EntityUid uid)
    {
        return _standing.IsDown(uid) || _mobState.IsIncapacitated(uid);
    }

    /// <summary>In a bag, on a shoulder, in somebody's arms or inside a body, where no power answers.</summary>
    public bool IsCarried(EntityUid uid)
    {
        return _carried.IsCarried(uid);
    }

    /// <summary>Stunned, knocked out or carried: in no state to hold a thought still.</summary>
    public bool CannotAct(EntityUid uid)
    {
        return _mobState.IsIncapacitated(uid) || HasComp<StunnedComponent>(uid) || IsCarried(uid);
    }

    public bool IsSpecies(EntityUid uid, ProtoId<SpeciesPrototype> species)
    {
        return TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) && humanoid.Species == species;
    }

    /// <summary>A nosebleed: a little blood on the floor, and a small bleed where the body can have one.</summary>
    public void Nosebleed(EntityUid uid, float amount = 0.3f)
    {
        if (!TryComp<BloodstreamComponent>(uid, out var blood))
            return;

        _bloodstream.TryModifyBleedAmount(uid, amount, blood);
        var drop = new Solution(blood.BloodReagent, FixedPoint2.New(NosebleedDrip), _bloodstream.GetEntityBloodData(uid));
        _puddle.TrySpillAt(uid, drop, out _, false);
        _bloodstream.TryModifyBloodLevel(uid, -FixedPoint2.New(NosebleedDrip), blood);
    }

    /// <summary>The colour this body bleeds, the one picked for the character if there is one, or null when it has no blood.</summary>
    public Color? BloodColour(EntityUid uid)
    {
        return _gore.GetBloodColor(uid);
    }

    /// <summary>Hurts the brain itself, where the body has one Wolfmed knows.</summary>
    public void BrainDamage(EntityUid uid, float amount)
    {
        if (amount > 0f && _life.GetBrainOrgan(uid) is { } brain)
            _organHealth.ChangeHealth(brain, -FixedPoint2.New(amount));
    }

    public void StaminaDamage(EntityUid uid, float amount)
    {
        if (amount > 0f)
            _stamina.TakeStaminaDamage(uid, amount, visual: false);
    }
}
