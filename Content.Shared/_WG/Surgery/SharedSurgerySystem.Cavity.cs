using System.Collections.Generic;
using Content.Shared._Shitmed.Medical.Surgery.Effects.Step;
using Content.Shared._Shitmed.Medical.Surgery.Steps;
using Content.Shared._WG.Surgery;
using Content.Shared._WG.Wolfmed.Autodoc;
using Content.Shared.Body.Part;
using Robust.Shared.GameObjects;

namespace Content.Shared._Shitmed.Medical.Surgery;

public abstract partial class SharedSurgerySystem
{
    /// <summary>Runs the cavity effect step against the operated part's own item slot.</summary>
    private void WolfmedCavityStep(Entity<SurgeryStepCavityEffectComponent> ent, ref SurgeryStepEvent args)
    {
        if (!TryComp<BodyPartComponent>(args.Part, out var partComp) || partComp.PartType != BodyPartType.Torso)
            return;

        if (!_itemSlotsSystem.TryGetSlot(args.Part, partComp.ContainerName, out var slot))
            return;

        if (ent.Comp.Action == "Remove")
        {
            if (_net.IsServer)
                WolfmedCavityRemove(args.Part, slot, args.User);
            return;
        }

        if (!_net.IsServer || ent.Comp.Action != "Insert" || slot.HasItem)
            return;

        if (WolfmedCavityCandidate(args.User, args.Tools) is not { } item)
            return;

        if (SurgicalCavityHelper.PrepareForCavity(EntityManager, args.User, item,
                _transform.GetMapCoordinates(args.Part)) is not { } insert)
            return;

        if (!_itemSlotsSystem.CanInsert(args.Part, insert, args.User, slot))
        {
            if (insert != item)
                QueueDel(insert);
            return;
        }

        if (insert == item && _hands.IsHolding(args.User, item) && !_hands.TryDrop(args.User, item))
            return;

        if (!_itemSlotsSystem.TryInsert(args.Part, slot, insert, args.User) && insert != item)
            QueueDel(insert);
    }

    /// <summary>Completes when an insert leaves the cavity full or a removal leaves it empty.</summary>
    private void WolfmedCavityCheck(Entity<SurgeryStepCavityEffectComponent> ent, ref SurgeryStepCompleteCheckEvent args)
    {
        if (!TryComp<BodyPartComponent>(args.Part, out var partComp) ||
            !_itemSlotsSystem.TryGetSlot(args.Part, partComp.ContainerName, out var slot) ||
            ent.Comp.Action == "Insert" && !slot.HasItem ||
            ent.Comp.Action == "Remove" && slot.HasItem)
        {
            args.Cancelled = true;
        }
    }

    private EntityUid? WolfmedCavityCandidate(EntityUid user, List<EntityUid> tools)
    {
        // An autodoc may only insert what its delivery tray holds, never one of its built-in instruments.
        if (HasComp<AutodocComponent>(user))
        {
            return _itemSlotsSystem.GetItemOrNull(user, AutodocComponent.TraySlotId) is { } tray &&
                   SurgicalCavityHelper.IsInsertable(EntityManager, user, tray)
                ? tray
                : null;
        }

        if (_hands.GetActiveItem(user) is { } active && tools.Contains(active) &&
            SurgicalCavityHelper.IsInsertable(EntityManager, user, active))
        {
            return active;
        }

        foreach (var tool in tools)
        {
            if (SurgicalCavityHelper.IsInsertable(EntityManager, user, tool))
                return tool;
        }

        return null;
    }

    private void WolfmedCavityRemove(EntityUid part, Content.Shared.Containers.ItemSlots.ItemSlot slot, EntityUid user)
    {
        if (slot.Item is { } item && HasComp<WGGhostCavityItemComponent>(item))
        {
            if (_itemSlotsSystem.TryEject(part, slot, null, out var ghost))
                QueueDel(ghost.Value);
            return;
        }

        _itemSlotsSystem.TryEjectToHands(part, slot, user);
    }
}
