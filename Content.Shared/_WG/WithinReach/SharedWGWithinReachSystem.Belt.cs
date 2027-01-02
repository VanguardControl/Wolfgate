using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.WithinReach;

// What belongs in a belt.
public abstract partial class SharedWGWithinReachSystem
{
    /// <summary>
    /// Whether anything says what belongs in a belt: its whitelist, the things it shows when they hang on it, or a
    /// <see cref="WGBeltContentsPrototype"/>.
    /// </summary>
    public bool HasContentsOfItsOwn(EntityUid belt)
    {
        return TryComp<StorageComponent>(belt, out var storage) &&
               (storage.Whitelist != null || TryComp<ItemMapperComponent>(belt, out var shown) && shown.MapLayers.Count > 0 ||
                ContentsOf(belt) != WGItemKinds.None);
    }

    /// <summary>Whether an item belongs in a belt. If it has a whitelist, that is for the storage to say.</summary>
    public bool BelongsIn(EntityUid belt, EntityUid item)
    {
        if (!TryComp<StorageComponent>(belt, out var storage))
            return false;

        if (storage.Whitelist != null)
            return _whitelists.IsWhitelistPass(storage.Whitelist, item);

        if ((_itemKinds.KindsOf(item) & ContentsOf(belt)) != 0)
            return true;

        if (!TryComp<ItemMapperComponent>(belt, out var shown))
            return false;

        foreach (var layer in shown.MapLayers.Values)
        {
            if (_whitelists.IsWhitelistPass(layer.Whitelist, item))
                return true;
        }

        return false;
    }

    /// <summary>
    /// What of these items goes into a belt, in this order: one for each use that nothing in the belt has yet, and then the
    /// others, unless one of each will do for the belt. One that the player can't take doesn't stand for its use.
    /// </summary>
    protected List<EntityUid> PickForBelt(EntityUid user, EntityUid belt, List<EntityUid> items)
    {
        var missed = 0;
        var first = new List<EntityUid>();
        var more = new List<EntityUid>();
        var uses = new HashSet<string>();
        foreach (var worn in Comp<StorageComponent>(belt).Container.ContainedEntities)
        {
            uses.Add(_itemKinds.UseOf(worn));
        }

        foreach (var item in items)
        {
            if (TerminatingOrDeleted(item) || !BelongsIn(belt, item) || !Storage.CanInsert(belt, item, out _))
                continue;

            var use = _itemKinds.UseOf(item);
            if (uses.Contains(use))
            {
                more.Add(item);
                continue;
            }

            if (CanTake(user, item))
            {
                uses.Add(use);
                first.Add(item);
            }
            else if (++missed >= MaxLooks)
                break;
        }

        if (FillsUp(belt))
            first.AddRange(more);
        return first;
    }

    private bool FillsUp(EntityUid belt)
    {
        if (MetaData(belt).EntityPrototype is not { } prototype)
            return true;

        foreach (var contents in _prototypes.EnumeratePrototypes<WGBeltContentsPrototype>())
        {
            if (!contents.FillUp && IsOneOf(prototype.ID, contents.Belts))
                return false;
        }

        return true;
    }

    private WGItemKinds ContentsOf(EntityUid belt)
    {
        var kinds = WGItemKinds.None;
        if (MetaData(belt).EntityPrototype is not { } prototype)
            return kinds;

        foreach (var contents in _prototypes.EnumeratePrototypes<WGBeltContentsPrototype>())
        {
            if (IsOneOf(prototype.ID, contents.Belts))
                kinds |= contents.Kinds;
        }

        return kinds;
    }

    private bool IsOneOf(string id, HashSet<EntProtoId> belts)
    {
        if (belts.Contains(id))
            return true;

        foreach (var (parent, _) in _prototypes.EnumerateAllParents<EntityPrototype>(id))
        {
            if (belts.Contains(parent))
                return true;
        }

        return false;
    }
}
