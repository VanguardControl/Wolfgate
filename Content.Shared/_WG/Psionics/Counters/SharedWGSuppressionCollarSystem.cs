using Content.Shared.Inventory.Events;

namespace Content.Shared._WG.Psionics.Counters;

/// <summary>The part of the suppression collar both sides need: its wearer can't slip a locked one off.</summary>
public abstract partial class SharedWGSuppressionCollarSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSuppressionCollarComponent, BeingUnequippedAttemptEvent>(OnUnequipAttempt);
    }

    private void OnUnequipAttempt(Entity<WGSuppressionCollarComponent> ent, ref BeingUnequippedAttemptEvent args)
    {
        if (!ent.Comp.Locked || args.Unequipee != args.UnEquipTarget)
            return;

        args.Reason = "wg-collar-locked-self";
        args.Cancel();
    }
}
