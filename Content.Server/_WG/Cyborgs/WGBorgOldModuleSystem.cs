using Content.Shared._NF.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Empties a module that has lost its gripper hands, such as a tool module saved on a ship before those moved to the
/// gripper module. What was in them is put down by the cyborg the module is fitted to.
/// </summary>
public sealed partial class WGBorgOldModuleSystem : EntitySystem
{
    [Dependency] private DroppableBorgModuleSystem _droppable = default!;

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
        if (!HasComp<DroppableBorgModuleComponent>(ent))
            _droppable.WgRetireHands(ent, args.ChassisEnt, ItemsContainer, PlaceholdersContainer);
    }
}
