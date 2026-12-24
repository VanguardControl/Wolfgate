using System.Linq;
using Content.Shared._NF.Silicons.Borgs;
using Robust.Shared.Prototypes;

namespace Content.Shared._NF.Silicons.Borgs;

public sealed partial class DroppableBorgModuleSystem
{
    /// <summary>The current item definitions of a droppable module.</summary>
    public List<DroppableBorgItem> WgGetItems(EntityUid module)
    {
        return TryComp<DroppableBorgModuleComponent>(module, out var comp)
            ? comp.Items.ToList()
            : new List<DroppableBorgItem>();
    }

    /// <summary>Replaces a droppable module's item definitions.</summary>
    public void WgSetItems(Entity<DroppableBorgModuleComponent> ent, List<DroppableBorgItem> items)
    {
        ent.Comp.Items = items;
        Dirty(ent, ent.Comp);
    }

    public string WgContainerId(Entity<DroppableBorgModuleComponent> ent)
    {
        return ent.Comp.ContainerId;
    }

    public string WgPlaceholderContainerId(Entity<DroppableBorgModuleComponent> ent)
    {
        return ent.Comp.PlaceholderContainerId;
    }

    public string WgModuleId(Entity<DroppableBorgModuleComponent> ent)
    {
        return ent.Comp.ModuleId;
    }

    /// <summary>Builds a droppable item definition with a non-null whitelist.</summary>
    public DroppableBorgItem WgMakeItem(EntProtoId id, Content.Shared.Whitelist.EntityWhitelist? whitelist)
    {
        return new DroppableBorgItem
        {
            Id = id,
            Whitelist = whitelist ?? new Content.Shared.Whitelist.EntityWhitelist(),
        };
    }
}
