using Content.Client._WG.Gags;
using Content.Client.Clothing;
using Content.Shared._WG.Psionics.Clothing;
using Content.Shared.Clothing;
using Content.Shared.Foldable;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;

namespace Content.Client._WG.Psionics.Clothing;

/// <summary>Select the cut on each wearer. Slot layers, dyes, body displacements and coverage stay native.</summary>
public sealed partial class WGEsperWetsuitVisualsSystem : EntitySystem
{
    [Dependency] private ClientClothingSystem _clothing = default!;
    [Dependency] private FoldableSystem _foldable = default!;
    [Dependency] private InventorySystem _inventory = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGEsperWetsuitComponent, GetEquipmentVisualsEvent>(OnGetVisuals,
            after: [typeof(ClientClothingSystem)], before: [typeof(WGGagsSystem)]);
        SubscribeLocalEvent<WGEsperWetsuitComponent, FoldedEvent>(OnFolded);
    }

    private void OnFolded(Entity<WGEsperWetsuitComponent> ent, ref FoldedEvent args)
    {
        // FoldableSystem raises this on local changes and when applying network state.
        // Use the same inventory refresh as WGRolledSleevesVisualsSystem for late observers.
        if (_inventory.TryGetContainingEntity(ent.Owner, out var wearer) &&
            TryComp(wearer, out InventoryComponent? inventory))
            _clothing.InitClothing(wearer.Value, inventory);
    }

    private void OnGetVisuals(EntityUid uid, WGEsperWetsuitComponent component, GetEquipmentVisualsEvent args)
    {
        if (args.Slot != ClientClothingSystem.Jumpsuit)
            return;

        var female = CompOrNull<HumanoidAppearanceComponent>(args.Equipee)?.Sex == Sex.Female;
        var prefix = (_foldable.IsFolded(uid), female) switch
        {
            (true, true) => "unzipped-female-",
            (true, false) => "unzipped-",
            (false, true) => "female-",
            _ => string.Empty,
        };

        if (prefix.Length == 0)
            return;

        // Never mutate data shared by other items. Prefix all three layers together and
        // preserve the final -c1 so WGGags can tint the panel and the unshaded strip.
        for (var i = 0; i < args.Layers.Count; i++)
        {
            var (key, layer) = args.Layers[i];
            if (layer.State is not ("equipped-INNERCLOTHING" or "equipped-INNERCLOTHING-1-c1" or "equipped-INNERCLOTHING-2-c1"))
                continue;

            args.Layers[i] = (key, new PrototypeLayerData
            {
                State = prefix + layer.State,
                RsiPath = layer.RsiPath,
                TexturePath = layer.TexturePath,
                Shader = layer.Shader,
                Scale = layer.Scale,
                Rotation = layer.Rotation,
                Offset = layer.Offset,
                Visible = layer.Visible,
                Color = layer.Color,
                MapKeys = layer.MapKeys,
                RenderingStrategy = layer.RenderingStrategy,
                CopyToShaderParameters = layer.CopyToShaderParameters,
                Cycle = layer.Cycle,
                Loop = layer.Loop,
            });
        }
    }
}
