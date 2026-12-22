using System.Linq;
using Content.Shared._NF.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Containers;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Empties a module that has lost its gripper hands, such as a tool module saved on a ship before those moved to the
/// gripper module. The cyborg it is fitted to keeps a used ID card in place of its own unused one, and puts down the rest.
/// </summary>
public sealed partial class WGBorgOldModuleSystem : EntitySystem
{
    [Dependency] private DroppableBorgModuleSystem _droppable = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private WGBorgIdCardServerSystem _cards = default!;

    // The containers a module with gripper hands keeps, by DroppableBorgModuleComponent's defaults.
    public const string ItemsContainer = "nf-droppable-items";
    public const string PlaceholdersContainer = "nf-item-placeholders";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BorgModuleComponent, BorgModuleInstalledEvent>(OnInstalled);
    }

    private void OnInstalled(Entity<BorgModuleComponent> ent, ref BorgModuleInstalledEvent args)
    {
        if (HasComp<DroppableBorgModuleComponent>(ent) || !_container.TryGetContainer(ent, ItemsContainer, out var items))
            return;

        foreach (var item in items.ContainedEntities.ToArray())
        {
            if (_cards.TryTakeOver(args.ChassisEnt, item))
                break;
        }

        _droppable.WgRetireHands(ent, args.ChassisEnt, ItemsContainer, PlaceholdersContainer);
    }
}
