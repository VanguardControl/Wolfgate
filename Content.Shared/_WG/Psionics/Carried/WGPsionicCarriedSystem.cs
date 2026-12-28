using Content.Shared.Humanoid;
using Content.Shared.Item;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Robust.Shared.Containers;

namespace Content.Shared._WG.Psionics.Carried;

/// <summary>
/// Whether somebody is being carried: in a bag, on a shoulder, in somebody's arms or inside a body. No power answers an
/// Esper there, so of all the players stacked on one body only the one at the bottom can use any. It asks where they are
/// and never what they are, so a new species or a new way to be carried needs nothing here.
/// </summary>
public sealed partial class WGPsionicCarriedSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;

    /// <summary>Whether anything between somebody and the ground is a bag they are in, or a body they are in or on.</summary>
    public bool IsCarried(EntityUid uid)
    {
        for (var at = uid; Transform(at).ParentUid is { Valid: true } holder; at = holder)
        {
            if (_containers.IsEntityInContainer(at) ? IsBag(holder) || HasComp<MobStateComponent>(holder) : IsPerson(holder))
                return true;
        }

        return false;
    }

    /// <summary>Anything a hand could pick up. Lockers, chambers and mechs are not.</summary>
    private bool IsBag(EntityUid uid)
    {
        return HasComp<ItemComponent>(uid);
    }

    /// <summary>Somebody to ride on, and not a robot that only has a seat.</summary>
    private bool IsPerson(EntityUid uid)
    {
        return HasComp<HumanoidAppearanceComponent>(uid) || TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind;
    }
}
