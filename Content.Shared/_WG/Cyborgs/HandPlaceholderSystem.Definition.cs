using Content.Shared._NF.Interaction.Components;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Shared._NF.Interaction.Systems;

public sealed partial class HandPlaceholderSystem
{
    /// <summary>Changes the item an existing placeholder stands for and picks up.</summary>
    public void WgSetPlaceholderDefinition(EntityUid placeholder, EntProtoId id, EntityWhitelist? whitelist)
    {
        if (!TryComp<HandPlaceholderComponent>(placeholder, out var comp))
            return;

        var changed = false;
        if (comp.Prototype != id)
        {
            comp.Prototype = id;
            _metadata.SetEntityName(placeholder, _proto.Index(id).Name);
            changed = true;
        }

        var nextWhitelist = whitelist ?? new EntityWhitelist();
        if (comp.Whitelist != nextWhitelist)
        {
            comp.Whitelist = nextWhitelist;
            changed = true;
        }

        if (changed)
            Dirty(placeholder, comp);
    }
}
