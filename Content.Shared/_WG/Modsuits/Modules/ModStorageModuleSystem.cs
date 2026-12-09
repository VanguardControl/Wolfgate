using System.Linq;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;

namespace Content.Shared._WG.Modsuits.Modules;

public sealed partial class ModStorageModuleSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ModStorageModuleComponent, ModModuleActivatedEvent>(OnActivated);
        SubscribeLocalEvent<ModStorageModuleComponent, ModModuleDeactivatedEvent>(OnDeactivated);
    }

    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    private void OnActivated(Entity<ModStorageModuleComponent> ent, ref ModModuleActivatedEvent args)
    {
        if (TryComp<StorageComponent>(args.Suit, out var own))
        {
            Enlarge(ent, (args.Suit, own));
            return;
        }

        EntityManager.AddComponents(args.Suit, ent.Comp.Components);
        ent.Comp.Granted = true;
    }

    /// <summary>A suit with storage of its own takes the module's grid while it is installed, if that is larger.</summary>
    private void Enlarge(Entity<ModStorageModuleComponent> ent, Entity<StorageComponent> suit)
    {
        if (!TryComp<ModSuitComponent>(suit, out var modSuit)
            || modSuit.BodyPower == null
            || !ent.Comp.Components.TryGetValue("Storage", out var entry)
            || entry.Component is not StorageComponent larger
            || Area(larger) <= Area(suit.Comp))
            return;

        ent.Comp.Replaced = suit.Comp.Grid;
        suit.Comp.Grid = new List<Box2i>(larger.Grid);
        Dirty(suit);
    }

    /// <summary>Gives the suit its own grid back; whatever no longer fits falls out.</summary>
    private void Shrink(EntityUid suit, List<Box2i> grid)
    {
        if (!TryComp<StorageComponent>(suit, out var storage))
            return;

        var items = storage.Container.ContainedEntities.ToArray();
        _container.EmptyContainer(storage.Container, true, _transform.GetMoverCoordinates(suit));
        storage.Grid = grid;
        Dirty(suit, storage);
        foreach (var item in items)
        {
            _storage.Insert(suit, item, out _, storageComp: storage, playSound: false);
        }
    }

    private static int Area(StorageComponent storage)
    {
        return storage.Grid.Sum(box => (box.Width + 1) * (box.Height + 1));
    }

    private void OnDeactivated(Entity<ModStorageModuleComponent> ent, ref ModModuleDeactivatedEvent args)
    {
        if (ent.Comp.Replaced is { } grid)
        {
            ent.Comp.Replaced = null;
            Shrink(args.Suit, grid);
            return;
        }

        if (!ent.Comp.Granted || !TryComp<StorageComponent>(args.Suit, out var storage))
            return;

        ent.Comp.Granted = false;

        var coords = _transform.GetMoverCoordinates(args.Suit);
        _container.EmptyContainer(storage.Container, true, coords);
        RemComp(args.Suit, storage);
    }
}
