using Content.Shared._WG.Proteans;
using Content.Shared.Damage;
using Content.Shared.Mind.Components;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Server._WG.Proteans;

/// <summary>
/// Where a Protean's player is: in its own body, in its sludge pet or in the host it drives. Word of its own body goes
/// there, and so does word that something is hurting that body while they're away from it.
/// </summary>
public sealed partial class WGProteanSeatSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    /// <summary>Set while a driven host's damage is being shared with its Protean, which has felt that hit already.</summary>
    public bool Sharing;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanWearableComponent, DamageChangedEvent>(OnDamaged);
    }

    /// <summary>The body the player of this one is in, or comes back to.</summary>
    public EntityUid Seat(EntityUid body)
    {
        if (TryComp(body, out WGProteanWornComponent? worn)
            && TryComp(worn.Host, out WGProteanControlledComponent? driven) && driven.Protean == body && !driven.Ending)
            return worn.Host;

        return FocusedPet(body) ?? body;
    }

    /// <summary>This Protean's pet, while its player is focused on it.</summary>
    public EntityUid? FocusedPet(EntityUid protean)
    {
        return TryComp(protean, out WGProteanPetsComponent? pets) && pets.Pet is { } pet
               && TryComp(pet, out VisitingMindComponent? visiting) && visiting.MindId != null
            ? pet
            : null;
    }

    /// <summary>Tells a Protean's player something about their own body, wherever they are.</summary>
    public void Tell(EntityUid protean, string message, PopupType type = PopupType.Small)
    {
        var seat = Seat(protean);
        _popup.PopupEntity(message, seat, seat, type);
    }

    private void OnDamaged(Entity<WGProteanWearableComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || Sharing || _timing.CurTime < ent.Comp.NextAwayHurt || Seat(ent) == ent.Owner)
            return;

        ent.Comp.NextAwayHurt = _timing.CurTime + ent.Comp.AwayHurtInterval;
        Tell(ent, Loc.GetString("wg-protean-away-hurt"), PopupType.MediumCaution);
    }
}
