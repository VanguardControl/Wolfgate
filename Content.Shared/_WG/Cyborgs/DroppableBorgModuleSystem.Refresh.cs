using System.Linq;
using Content.Shared._NF.Interaction.Components;
using Content.Shared.Hands.Components;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Shared._NF.Silicons.Borgs;

public sealed partial class DroppableBorgModuleSystem
{
    [Dependency] private SharedTransformSystem _wgTransform = default!;

    /// <summary>
    /// Brings a stowed module up to date with its prototype: its hands, something stowed for each, and what each takes.
    /// A module saved on a ship can be older than its prototype, and a stowed item can have been destroyed. An item in a
    /// hand the module no longer has is put down by the cyborg.
    /// </summary>
    public void WgRefresh(Entity<DroppableBorgModuleComponent> ent, EntityUid chassis)
    {
        if (!_container.TryGetContainer(ent, ent.Comp.ContainerId, out _))
            WgFill(ent);

        WgRetireHands(ent, chassis, ent.Comp.ContainerId, ent.Comp.PlaceholderContainerId, ent.Comp.Items);

        var items = _container.GetContainer(ent, ent.Comp.ContainerId);
        WgTopUp(ent, items);

        foreach (var item in items.ContainedEntities)
        {
            WgUpdateHand(ent, item);
        }

        foreach (var held in WgEquippedItems(ent.Owner))
        {
            WgUpdateHand(ent, held);
        }
    }

    private void WgUpdateHand(Entity<DroppableBorgModuleComponent> ent, EntityUid item)
    {
        var placeholder = WgPlaceholder(item);
        if (placeholder == item && !HasComp<HandPlaceholderComponent>(item) && !HasComp<HandPlaceholderRemoveableComponent>(item))
            return;

        var id = CompOrNull<HandPlaceholderComponent>(placeholder)?.Prototype;
        if (ent.Comp.Items.Find(slot => slot.Id == id) is { } hand)
            _placeholder.WgUpdate(placeholder, hand);
    }

    /// <summary>
    /// Puts down what is stowed in the module for hands that aren't listed, and removes those hands. With no list, that
    /// is everything: the module lost its gripper hands altogether.
    /// </summary>
    public void WgRetireHands(EntityUid module, EntityUid chassis, string itemsId, string placeholdersId, List<DroppableBorgItem>? hands = null)
    {
        if (!_container.TryGetContainer(module, itemsId, out var items))
            return;

        var known = hands == null ? new List<EntProtoId?>() : hands.Select(slot => (EntProtoId?) slot.Id).ToList();
        var unused = new List<EntProtoId?>(known);
        foreach (var item in items.ContainedEntities.ToArray())
        {
            var placeholder = WgPlaceholder(item);
            if (unused.Remove(CompOrNull<HandPlaceholderComponent>(placeholder)?.Prototype))
                continue;

            // An empty hand has nothing in it to put down.
            if (HasComp<HandPlaceholderComponent>(item))
            {
                Del(item);
                continue;
            }

            RemComp<HandPlaceholderRemoveableComponent>(item);
            _container.Remove(item, items, reparent: false, force: true);
            _wgTransform.DropNextTo(item, chassis);
            if (placeholder != item && Exists(placeholder))
                Del(placeholder);
        }

        if (!_container.TryGetContainer(module, placeholdersId, out var placeholders))
            return;

        // Left by an item that was destroyed.
        foreach (var placeholder in placeholders.ContainedEntities.ToArray())
        {
            if (!known.Contains(CompOrNull<HandPlaceholderComponent>(placeholder)?.Prototype))
                Del(placeholder);
        }
    }

    /// <summary>Stows an empty hand for each destroyed item, and a new item for each hand the module never had.</summary>
    private void WgTopUp(Entity<DroppableBorgModuleComponent> ent, BaseContainer items)
    {
        var equipped = WgEquippedItems(ent.Owner);
        if (items.ContainedEntities.Count + equipped.Count >= ent.Comp.Items.Count)
            return;

        // A destroyed item leaves its empty hand waiting in the module.
        var placeholders = _container.EnsureContainer<Container>(ent, ent.Comp.PlaceholderContainerId);
        var waiting = new HashSet<EntityUid>(placeholders.ContainedEntities);
        foreach (var item in items.ContainedEntities)
        {
            waiting.Remove(WgPlaceholder(item));
        }

        foreach (var item in equipped)
        {
            waiting.Remove(WgPlaceholder(item));
        }

        foreach (var placeholder in waiting)
        {
            _container.Insert(placeholder, items, force: true);
        }

        // Any hand still missing was never filled. A placeholder (or equipped item) names the hand it belongs to.
        var filled = new List<EntProtoId?>();
        foreach (var item in items.ContainedEntities)
        {
            filled.Add(CompOrNull<HandPlaceholderComponent>(WgPlaceholder(item))?.Prototype);
        }

        foreach (var item in equipped)
        {
            filled.Add(CompOrNull<HandPlaceholderComponent>(WgPlaceholder(item))?.Prototype);
        }

        foreach (var slot in ent.Comp.Items)
        {
            if (!filled.Remove(slot.Id) && TrySpawnInContainer(slot.Id, ent, ent.Comp.ContainerId, out var item))
                _placeholder.SpawnPlaceholder(placeholders, item.Value, slot.Id, slot.Whitelist);
        }
    }

    /// <summary>The module's items currently equipped in the hands of the chassis holding it.</summary>
    private List<EntityUid> WgEquippedItems(EntityUid module)
    {
        var result = new List<EntityUid>();
        if (!_container.TryGetContainingContainer(module, out var moduleContainer))
            return result;

        var chassis = moduleContainer.Owner;
        if (!TryComp<HandsComponent>(chassis, out var hands))
            return result;

        foreach (var hand in hands.Hands.Values)
        {
            if (hand.HeldEntity is not { } held || TerminatingOrDeleted(held))
                continue;

            if (_placeholder.WgGetPlaceholderSource(held) == module)
                result.Add(held);
        }

        return result;
    }

    /// <summary>The placeholder of a stowed item's hand, or the item itself when it is one: an empty hand.</summary>
    private EntityUid WgPlaceholder(EntityUid item)
    {
        return CompOrNull<HandPlaceholderRemoveableComponent>(item)?.Placeholder ?? item;
    }
}
