using Content.Client.Clothing;
using Content.Shared._WG.Psionics.Counters;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Clothing;
using Content.Shared.Inventory;

namespace Content.Client._WG.Psionics.Counters;

/// <summary>Lights the lamps on a worn collar to match its setting. The one on the floor is lit by its prototype.</summary>
public sealed partial class WGSuppressionCollarSystem : SharedWGSuppressionCollarSystem
{
    [Dependency] private ClientClothingSystem _clothing = default!;
    [Dependency] private InventorySystem _inventory = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSuppressionCollarComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGSuppressionCollarComponent, GetEquipmentVisualsEvent>(OnGetVisuals, after: [typeof(ClientClothingSystem)]);
    }

    private void OnState(Entity<WGSuppressionCollarComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        // Not ItemSystem.VisualsChanged: it does nothing for somebody who came into view already wearing the collar.
        if (_inventory.TryGetContainingEntity(ent.Owner, out var wearer) && TryComp<InventoryComponent>(wearer, out var inventory))
            _clothing.InitClothing(wearer.Value, inventory);
    }

    private void OnGetVisuals(Entity<WGSuppressionCollarComponent> ent, ref GetEquipmentVisualsEvent args)
    {
        if (ent.Comp.Level == WGEsperInterferenceLevel.Off || args.Layers.Count == 0)
            return;

        args.Layers.Add(($"{args.Slot}-wg-collar-light", new PrototypeLayerData
        {
            State = $"equipped-NECK-{WGEsperInterference.Key(ent.Comp.Level)}",
            Shader = "unshaded",
        }));
    }
}
