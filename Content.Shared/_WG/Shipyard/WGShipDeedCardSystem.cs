using System.Diagnostics.CodeAnalysis;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.PDA;

namespace Content.Shared._WG.Shipyard;

/// <summary>Keeps ship deed cards out of PDAs, where an ID belongs, and finds the one someone holds.</summary>
public sealed partial class WGShipDeedCardSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShipDeedCardComponent, ItemSlotInsertAttemptEvent>(OnInsertAttempt);
    }

    private void OnInsertAttempt(Entity<WGShipDeedCardComponent> ent, ref ItemSlotInsertAttemptEvent args)
    {
        if (HasComp<PdaComponent>(args.SlotEntity))
            args.Cancelled = true;
    }

    /// <summary>The first deed card with a deed on it in someone's hands.</summary>
    public bool TryGetHeld(EntityUid user, [NotNullWhen(true)] out EntityUid? card)
    {
        foreach (var item in _hands.EnumerateHeld(user))
        {
            if (!HasComp<WGShipDeedCardComponent>(item) || !HasComp<ShuttleDeedComponent>(item))
                continue;

            card = item;
            return true;
        }

        card = null;
        return false;
    }
}
