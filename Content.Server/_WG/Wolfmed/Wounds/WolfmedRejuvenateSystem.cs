using System.Linq;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._Onyx.Body.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Medical.Surgery.Steps.Parts;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.Surgery;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Emp;
using Content.Shared.Projectiles;

namespace Content.Server._WG.Wolfmed.Wounds;

/// <summary>
/// What a full heal has to undo that is not a wound. <c>WoundSystem.ClearWounds</c> deletes every wound
/// entity, but sepsis lives on the body, dead tissue, tourniquets and part infections live on the parts and organ
/// damage on the organs, so without this an <c>aheal</c> left the patient septic forever off a necrotic limb that the
/// analyzer no longer showed, with a failing heart or liver.
/// </summary>
/// <remarks>
/// Answers <see cref="WolfmedRejuvenateEvent"/>, the broadcast the two Onyx rejuvenate handlers raise,
/// because both <c>RejuvenateEvent</c> pairs on a body and a part are already owned.
/// </remarks>
public sealed partial class WolfmedRejuvenateSystem : EntitySystem
{
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private OrganHealthSystem _organs = default!;
    [Dependency] private Damage.WolfmedDegradationVisualsSystem _degradation = default!;
    [Dependency] private RespiratorSystem _respirator = default!;
    [Dependency] private SharedProjectileSystem _projectiles = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private WolfmedBodyPartSystem _parts = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WolfmedRejuvenateEvent>(OnRejuvenate);
    }

    private void OnRejuvenate(ref WolfmedRejuvenateEvent args)
    {
        var target = args.Target;
        if (TerminatingOrDeleted(target))
            return;

        // Only a body carries sepsis, but the call costs nothing on a part.
        RemComp<WolfmedSepsisComponent>(target);
        // Shocks that failed before the heal, and blood the marrow still owed for the radiation it cured.
        RemComp<WolfmedDefibStreakComponent>(target);
        RemComp<WolfmedMarrowLossComponent>(target);

        // Lungs that had run dry keep suffocating the patient until the next breath.
        if (TryComp(target, out RespiratorComponent? respirator))
            _respirator.UpdateSaturation(target, respirator.MaxSaturation - respirator.Saturation, respirator);

        // An arrow or a thrown knife is an entity stuck in the body, not a wound, and may still be injecting.
        if (TryComp(target, out EmbeddedContainerComponent? embedded))
            _projectiles.DetachAllEmbedded((target, embedded));

        // A wound host walks its whole body; a limb healed on its own walks itself and whatever came off
        // still attached to it, which is the same set the degradation refresh below covers.
        var parts = HasComp<WoundHostComponent>(target)
            ? _body.GetBodyChildren(target)
            : HasComp<BodyPartComponent>(target)
                ? _body.GetBodyPartChildren(target)
                : [];

        foreach (var (part, _) in parts.ToArray())
        {
            if (TerminatingOrDeleted(part))
                continue;

            RemComp<WolfmedNecrosisComponent>(part);
            RemComp<WolfmedTourniquetComponent>(part);
            // INFECTION: a part's own infection is not a wound either, and a torso left infected restarts sepsis.
            RemComp<WolfmedPartInfectionComponent>(part);
            // Residue keeps burning until washed off.
            RemComp<WolfmedChemicalBurnComponent>(part);
            CloseSurgery(part);

            // Damage past the cap still counted towards losing the limb to the next hit.
            _parts.ClearOverflow(part);
            RemComp<EmpDisabledComponent>(part);

            // Only the brain was restored before; every other organ kept its damage and its impaired band.
            foreach (var (organ, _) in _body.GetPartOrgans(part).ToArray())
            {
                if (TryComp(organ, out WolfmedOrganComponent? health) && health.Health < health.MaxHealth)
                    _organs.SetHealth((organ, health), health.MaxHealth);

                RemComp<OrganReattachedComponent>(organ);
                RemComp<EmpDisabledComponent>(organ);

                // The heal empties the blood, but a swallowed poison waits in the stomach and comes back 20 seconds later.
                if (HasComp<StomachComponent>(organ)
                    && _solutions.TryGetSolution(organ, StomachSystem.DefaultSolutionName, out var contents))
                    _solutions.RemoveAllSolution(contents.Value);
            }
        }

        _degradation.Refresh(target);
    }

    /// <summary>
    /// Closes a surgery left half done. Its steps are markers on the part, which no wound removal reaches: the patient
    /// kept an open incision or a sawn rib cage that the next surgery, and an infection, still found.
    /// </summary>
    private void CloseSurgery(EntityUid part)
    {
        RemComp<IncisionOpenComponent>(part);
        RemComp<SkinRetractedComponent>(part);
        RemComp<BleedersClampedComponent>(part);
        RemComp<InternalBleedersClampedComponent>(part);
        RemComp<RibcageSawedComponent>(part);
        RemComp<RibcageOpenComponent>(part);
        RemComp<BodyPartSawedComponent>(part);
        RemComp<BodyPartReattachedComponent>(part);
        RemComp<WolfmedNecrosisExcisedComponent>(part);
        RemComp<WolfmedCoreHousingOpenComponent>(part);
        RemComp<WolfmedServicePanelOpenComponent>(part);
        RemComp<WolfmedSurgeryProgressComponent>(part);
    }
}
