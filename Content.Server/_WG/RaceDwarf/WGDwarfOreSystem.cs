using System.Diagnostics.CodeAnalysis;
using Content.Server.Gatherable.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.RaceDwarf;
using Content.Shared.Mining;
using Content.Shared.Mining.Components;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDwarf;

/// <summary>Which rock is natural, and which ore a vein in it holds.</summary>
public sealed partial class WGDwarfOreSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;

    /// <summary>Rock that a pickaxe breaks and a scanner reads, and that isn't part of somebody's ship.</summary>
    public bool IsNaturalRock(EntityUid uid)
    {
        return HasComp<GatherableComponent>(uid)
               && HasComp<MiningScannerViewableComponent>(uid)
               && !HasComp<ShuttleDeedComponent>(Transform(uid).GridUid);
    }

    /// <summary>The ore still in a natural vein, the units one lump of it holds and how it rings; false for anything else.</summary>
    public bool TryGetVein(Entity<OreVeinComponent> vein,
        [NotNullWhen(true)] out OrePrototype? ore,
        [NotNullWhen(true)] out StackComponent? lump,
        [NotNullWhen(true)] out WGOreRingPrototype? ring)
    {
        ore = null;
        lump = null;
        ring = null;
        if (vein.Comp.PreventSpawning || vein.Comp.CurrentOre is not { } id || !IsNaturalRock(vein))
            return false;

        if (!_proto.TryIndex(id, out ore)
            || ore.OreEntity is not { } entity
            || !_proto.TryIndex(entity, out var item)
            || !item.TryComp<StackComponent>(out lump, Factory))
            return false;

        foreach (var candidate in _proto.EnumeratePrototypes<WGOreRingPrototype>())
        {
            foreach (var stack in candidate.Stacks)
            {
                if (stack.Id != lump.StackTypeId)
                    continue;

                ring = candidate;
                return true;
            }
        }

        return false;
    }
}
