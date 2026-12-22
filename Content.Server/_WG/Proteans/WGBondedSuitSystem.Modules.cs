using System.Linq;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Proteans;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Proteans;

/// <summary>
/// The saved module list follows the harness through the round, so no module is both out in the world and back in the suit
/// next round: one that comes out leaves the list at once, whoever took it, and a harness destroyed empties it. One put
/// away for good with its buyer's cryo body keeps the list, as its modules go with it.
/// </summary>
public sealed partial class WGBondedSuitSystem
{
    private void InitializeModules()
    {
        SubscribeLocalEvent<WGBondedSuitOwnerComponent, EntRemovedFromContainerMessage>(OnModuleRemoved);
        SubscribeLocalEvent<WGBondedSuitOwnerComponent, EntityTerminatingEvent>(OnTerminating);
    }

    private void OnModuleRemoved(Entity<WGBondedSuitOwnerComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (ent.Comp.Buyer is { } owner
            && !TerminatingOrDeleted(ent)
            && TryComp(ent, out ModSuitComponent? suit)
            && args.Container.ID == suit.ModulesContainerId)
            KeepOnly(owner, ModulesIn(ent));
    }

    private void OnTerminating(Entity<WGBondedSuitOwnerComponent> ent, ref EntityTerminatingEvent args)
    {
        // The server going down deletes everything, which destroys nothing; so does a round restart (ForgetHarnesses).
        if (EntityManager.ShuttingDown
            || ent.Comp.Buyer is not { } owner
            || Holder(ent) is { } holder && _cryoSleep.WgIsStored(holder))
            return;

        ent.Comp.Buyer = null;
        KeepOnly(owner, new List<EntProtoId>());
    }

    /// <summary>The removable modules in a harness, as a profile lists them.</summary>
    private List<EntProtoId> ModulesIn(EntityUid harness)
    {
        return _bonded.GetModules(harness)
            .Select(m => MetaData(m).EntityPrototype?.ID)
            .OfType<string>()
            .Select(m => new EntProtoId(m))
            .ToList();
    }

    /// <summary>Takes the modules that aren't in the harness any more off its buyer's list.</summary>
    private void KeepOnly(WGBondedSuitOwner owner, List<EntProtoId> inside)
    {
        _ = Write(owner,
            profile =>
            {
                var kept = WGBondedSuitRules.StillIn(profile.BondedSuit.Modules, inside);
                if (!profile.BondedSuit.Owned || kept.Count == profile.BondedSuit.Modules.Count)
                    return null;

                var suit = profile.BondedSuit.Clone();
                suit.Modules = kept;
                return profile.WithBondedSuit(suit);
            },
            null);
    }

    /// <summary>Lets go of every harness before the round's entities are cleared, which would read as destroying them.</summary>
    private void ForgetHarnesses()
    {
        var query = AllEntityQuery<WGBondedSuitOwnerComponent>();
        while (query.MoveNext(out var mark))
        {
            mark.Buyer = null;
        }
    }
}
