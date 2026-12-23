using Content.Shared._Shitmed.Cybernetics;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Cuffs.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory.VirtualItem;

namespace Content.Shared.Cuffs;

// Hands an EMP has switched off are still there to be cuffed.
public abstract partial class SharedCuffableSystem
{
    [Dependency] private SharedBodySystem _wgBody = default!;

    /// <summary>How many hands cuffs can close on: the ones in use and the ones an EMP has switched off.</summary>
    private int WgHandsToCuff(EntityUid uid, HandsComponent? hands)
    {
        return (hands?.Count ?? 0) + WgShortedHands(uid);
    }

    /// <summary>How many hands are off because an EMP shorted them or the arm they are on.</summary>
    private int WgShortedHands(EntityUid uid)
    {
        var count = 0;
        foreach (var (hand, _) in _wgBody.GetBodyChildrenOfType(uid, BodyPartType.Hand))
        {
            if (WgShorted(hand) || _wgBody.GetParentPartOrNull(hand) is { } arm && WgShorted(arm))
                count++;
        }

        return count;
    }

    private bool WgShorted(EntityUid part)
    {
        return TryComp<CyberneticsComponent>(part, out var cybernetics) && cybernetics.Disabled;
    }

    /// <summary>Binds hands that came back while their owner was cuffed.</summary>
    private void WgBindReturnedHands(Entity<CuffableComponent> ent)
    {
        if (ent.Comp.CuffedHandCount == 0 || !TryComp<HandsComponent>(ent, out var hands))
            return;

        var bound = 0;
        foreach (var hand in _hands.EnumerateHands(ent, hands))
        {
            if (TryComp<VirtualItemComponent>(hand.HeldEntity, out var item) && ent.Comp.Container.Contains(item.BlockingEntity))
                bound++;
        }

        var cuffs = ent.Comp.Container.ContainedEntities[^1];
        for (var most = Math.Min(hands.Count, WgBoundHands(ent, ent.Comp)); bound < most; bound++)
        {
            if (!_virtualItem.TrySpawnVirtualItemInHand(cuffs, ent, out var item))
                return;

            EnsureComp<UnremoveableComponent>(item.Value);
        }
    }
}
