using System.Linq;
using Content.Server._WG.InnateOrgans;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Events;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Augments;

/// <summary>
/// Has the augmented organs of a dormant body do the work of the ones they replaced, so that lungs still breathe and a
/// heart still beats, but neither does it any better. They do their own again once they wake or are taken out.
/// </summary>
public sealed partial class WGDormantOrgansSystem : EntitySystem
{
    [Dependency] private InnateOrganSystem _innate = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MetabolizerSystem _metabolizer = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private WGDormantAugmentsSystem _dormant = default!;

    /// <summary>What stands in for an organ the species has none of, or one that metabolises nothing.</summary>
    private static readonly Dictionary<string, EntProtoId> Human = new()
    {
        ["heart"] = "OrganHumanHeart",
        ["liver"] = "OrganHumanLiver",
        ["lungs"] = "OrganHumanLungs",
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDormantAugmentsComponent, WGAugmentsDormantEvent>(OnDormant);
        SubscribeLocalEvent<MetabolizerComponent, OrganAddedToBodyEvent>(OnAdded);
        SubscribeLocalEvent<WGDormantOrganComponent, OrganRemovedFromBodyEvent>(OnRemoved);
    }

    private void OnDormant(Entity<WGDormantAugmentsComponent> ent, ref WGAugmentsDormantEvent args)
    {
        foreach (var (organ, comp) in _body.GetBodyOrgans(ent).ToList())
        {
            if (args.Dormant)
                Sleep(organ, comp, ent);
            else if (TryComp<WGDormantOrganComponent>(organ, out var before))
                Wake((organ, before));
        }
    }

    private void OnAdded(Entity<MetabolizerComponent> ent, ref OrganAddedToBodyEvent args)
    {
        if (_dormant.AreDormant(args.Body) && TryComp<OrganComponent>(ent, out var organ))
            Sleep(ent, organ, args.Body);
    }

    private void OnRemoved(Entity<WGDormantOrganComponent> ent, ref OrganRemovedFromBodyEvent args)
    {
        Wake(ent);
    }

    private void Sleep(EntityUid organ, OrganComponent comp, EntityUid body)
    {
        if (!_dormant.IsDormant(organ) || HasComp<WGDormantOrganComponent>(organ) || Plain(body, comp.SlotId) is not { } plain)
            return;

        var before = AddComp<WGDormantOrganComponent>(organ);
        if (TryComp<MetabolizerComponent>(organ, out var metabolizer))
        {
            plain.TryComp<MetabolizerComponent>(out var own, Factory);
            _metabolizer.WgSetPlain((organ, metabolizer), own, before);
        }

        if (!TryComp<WolfmedOrganComponent>(organ, out var health))
            return;

        plain.TryComp<WolfmedOrganComponent>(out var flesh, Factory);
        before.ClearanceFactor = health.ClearanceFactor;
        health.ClearanceFactor = MathF.Min(health.ClearanceFactor, flesh?.ClearanceFactor ?? 1f);
    }

    private void Wake(Entity<WGDormantOrganComponent> organ)
    {
        if (TerminatingOrDeleted(organ))
            return;

        if (TryComp<MetabolizerComponent>(organ, out var metabolizer))
            _metabolizer.WgSetAugmented((organ, metabolizer), organ.Comp);
        if (organ.Comp.ClearanceFactor is { } clearance && TryComp<WolfmedOrganComponent>(organ, out var health))
            health.ClearanceFactor = clearance;
        RemComp(organ, organ.Comp);
    }

    /// <summary>The organ whose work a dormant one does.</summary>
    private EntityPrototype? Plain(EntityUid body, string slot)
    {
        if (Own(body, slot) is { } own && _prototypes.TryIndex<EntityPrototype>(own, out var plain) && plain.HasComp<MetabolizerComponent>(Factory))
            return plain;

        return Human.TryGetValue(slot, out var human) ? _prototypes.Index(human) : null;
    }

    /// <summary>The organ a body would have in a slot: the one picked for the character, or the one its species is made with.</summary>
    private string? Own(EntityUid body, string slot)
    {
        foreach (var pick in _innate.GetPicks(body) ?? [])
        {
            if (_prototypes.TryIndex(pick.Option, out var option) && option.Slot == slot && option.Organ is { } organ)
                return organ;
        }

        return TryComp<BodyComponent>(body, out var comp) ? _innate.Native(comp, slot) : null;
    }
}
