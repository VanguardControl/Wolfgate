using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Containers;

namespace Content.Shared._WG.Cyborgs;

/// <summary>
/// Stops a cyborg swinging mech equipment. Its gripper carries the two-handed gear in one hand, to fit it to a mech.
/// </summary>
public sealed partial class WGBorgMechGearSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MechEquipmentComponent, AttemptMeleeEvent>(OnAttemptMelee);
    }

    private void OnAttemptMelee(Entity<MechEquipmentComponent> ent, ref AttemptMeleeEvent args)
    {
        // The event doesn't name the attacker. Fitted equipment sits in the mech instead.
        if (!_container.TryGetContainingContainer((ent.Owner, null, null), out var container) ||
            !HasComp<BorgChassisComponent>(container.Owner))
            return;

        args.Cancelled = true;
        args.Message = Loc.GetString("wg-borg-mech-gear-no-melee");
    }
}
