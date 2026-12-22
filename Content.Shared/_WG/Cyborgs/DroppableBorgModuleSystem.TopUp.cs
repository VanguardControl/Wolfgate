using Content.Shared._NF.Interaction.Components;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Shared._NF.Silicons.Borgs;

public sealed partial class DroppableBorgModuleSystem
{
    /// <summary>
    /// Makes sure a module has something stowed for each of its hands. One is short when an item was destroyed while
    /// put away, or when the module was saved on a ship before it was given its newest hands.
    /// </summary>
    private void WgTopUp(Entity<DroppableBorgModuleComponent> ent, BaseContainer items)
    {
        if (items.ContainedEntities.Count >= ent.Comp.Items.Count)
            return;

        // A destroyed item leaves its empty hand waiting in the module.
        var placeholders = _container.EnsureContainer<Container>(ent, ent.Comp.PlaceholderContainerId);
        var waiting = new HashSet<EntityUid>(placeholders.ContainedEntities);
        foreach (var item in items.ContainedEntities)
        {
            if (TryComp<HandPlaceholderRemoveableComponent>(item, out var removeable))
                waiting.Remove(removeable.Placeholder);
        }

        foreach (var placeholder in waiting)
        {
            _container.Insert(placeholder, items, force: true);
        }

        // Any hand still missing was never filled. A placeholder names the hand it belongs to.
        var filled = new List<EntProtoId?>();
        foreach (var item in items.ContainedEntities)
        {
            var placeholder = CompOrNull<HandPlaceholderRemoveableComponent>(item)?.Placeholder ?? item;
            filled.Add(CompOrNull<HandPlaceholderComponent>(placeholder)?.Prototype);
        }

        foreach (var slot in ent.Comp.Items)
        {
            if (!filled.Remove(slot.Id) && TrySpawnInContainer(slot.Id, ent, ent.Comp.ContainerId, out var item))
                _placeholder.SpawnPlaceholder(placeholders, item.Value, slot.Id, slot.Whitelist);
        }
    }
}
