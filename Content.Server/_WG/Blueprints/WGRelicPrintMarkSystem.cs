using Content.Server._WG.Remade.Gifts;
using Content.Shared._WG.Blueprints;
using Content.Shared.Lathe;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Research.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Blueprints;

/// <summary>Marks a lathe's product when its recipe came from a relic pattern; the same item from anywhere else isn't marked.</summary>
public sealed partial class WGRelicPrintMarkSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private WGRelicPrintSystem _prints = default!;

    private static readonly ProtoId<LatheRecipePackPrototype> RelicPack = "WGBlueprintPatterns";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TechnologyDatabaseComponent, WGLatheProducedEvent>(OnProduced);
    }

    private void OnProduced(Entity<TechnologyDatabaseComponent> ent, ref WGLatheProducedEvent args)
    {
        if (CompOrNull<LatheComponent>(ent)?.CurrentRecipe is { } recipe && _proto.Index(RelicPack).Recipes.Contains(recipe.ID))
            _prints.Mark(args.Product);
    }
}
