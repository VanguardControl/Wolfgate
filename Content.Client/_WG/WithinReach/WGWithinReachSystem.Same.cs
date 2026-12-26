using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Paper;
using Content.Shared.PowerCell;
using Content.Shared.Stacks;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;

namespace Content.Client._WG.WithinReach;

// Tells things apart, so only those that really are the same share a row.
public sealed partial class WGWithinReachSystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    /// <summary>How deep into an item's containers the comparison looks, such as the rounds in the magazine of a gun.</summary>
    private const int MaxDepth = 3;

    private WGReachKey KeyOf(EntityUid uid)
    {
        var meta = MetaData(uid);
        var name = meta.EntityName;
        if (TryComp<StackComponent>(uid, out var stack) && stack.Count > 1)
            name = Loc.GetString("wg-within-reach-stack", ("name", name), ("count", stack.Count));

        return new WGReachKey(meta.EntityPrototype?.ID ?? string.Empty, name, LooksOf(uid, 0));
    }

    /// <summary>A number for the state of an item: damage, charge, rounds, liquids and what is inside.</summary>
    private ulong LooksOf(EntityUid uid, int depth)
    {
        ulong looks = 17;
        if (TryComp<StackComponent>(uid, out var stack))
            looks = Mix(looks, 1, stack.Count);
        if (TryComp<DamageableComponent>(uid, out var damage))
            looks = Mix(looks, 2, damage.TotalDamage.Value);
        if (TryComp<BallisticAmmoProviderComponent>(uid, out var rounds))
            looks = Mix(looks, 3, rounds.Count);
        if (TryComp<HitscanBatteryAmmoProviderComponent>(uid, out var beams))
            looks = Mix(looks, 4, beams.Shots);
        if (TryComp<ProjectileBatteryAmmoProviderComponent>(uid, out var bolts))
            looks = Mix(looks, 5, bolts.Shots);
        if (TryComp<CartridgeAmmoComponent>(uid, out var cartridge))
            looks = Mix(looks, 6, cartridge.Spent ? 1 : 0);
        if (TryComp<AppearanceComponent>(uid, out var appearance) &&
            _appearance.TryGetData(uid, PowerCellVisuals.ChargeLevel, out object? charge, appearance))
            looks = Mix(looks, 7, charge.GetHashCode());
        if (TryComp<ItemToggleComponent>(uid, out var toggle))
            looks = Mix(looks, 8, toggle.Activated ? 1 : 0);
        if (TryComp<SmokableComponent>(uid, out var smoke))
            looks = Mix(looks, 9, (int) smoke.State);
        if (TryComp<PaperComponent>(uid, out var paper))
            looks = Mix(looks, 10, paper.Content.GetHashCode() ^ paper.StampedBy.Count);
        if (TryComp<SolutionContainerManagerComponent>(uid, out var solutions))
            looks = Mix(looks, 11, LiquidsOf((uid, solutions)));

        if (depth >= MaxDepth || !TryComp<ContainerManagerComponent>(uid, out var containers))
            return looks;

        // Added up, as the order in a bag says nothing.
        ulong inside = 0;
        foreach (var container in Containers.GetAllContainers(uid, containers))
        {
            foreach (var item in container.ContainedEntities)
            {
                if (!HasComp<SolutionComponent>(item))
                    inside += Mix(LooksOf(item, depth + 1), 12, MetaData(item).EntityPrototype?.ID.GetHashCode() ?? 0);
            }
        }

        return Mix(looks, 13, inside);
    }

    private ulong LiquidsOf(Entity<SolutionContainerManagerComponent> ent)
    {
        // Solutions that nobody has used yet are data and no entities. A full bottle is the same either way.
        ulong liquids = 0;
        foreach (var (name, solution) in _solutions.EnumerateSolutions(ent.Comp))
        {
            liquids += LiquidOf(name, solution);
        }

        foreach (var (name, solution) in _solutions.EnumerateSolutions((ent.Owner, ent.Comp), includeSelf: false, wgMake: false))
        {
            liquids += LiquidOf(name, solution.Comp.Solution);
        }

        return liquids;
    }

    private static ulong LiquidOf(string? name, Solution solution)
    {
        if (solution.Volume <= 0)
            return 0;

        ulong reagents = 0;
        foreach (var reagent in solution.Contents)
        {
            reagents += Mix(17, reagent.Reagent.Prototype?.GetHashCode() ?? 0, reagent.Quantity.Value);
        }

        return Mix(reagents, 14, name?.GetHashCode() ?? 0);
    }

    private static ulong Mix(ulong looks, int what, int value)
    {
        return Mix(looks, what, (ulong) (uint) value);
    }

    private static ulong Mix(ulong looks, int what, ulong value)
    {
        unchecked
        {
            looks = (looks ^ (uint) what) * 1099511628211UL;
            looks = (looks ^ value) * 1099511628211UL;
            return looks ^ (looks >> 29);
        }
    }
}
