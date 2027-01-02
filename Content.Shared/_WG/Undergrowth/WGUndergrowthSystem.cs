using Content.Shared.Parallax.Biomes;
using Content.Shared.Parallax.Biomes.Layers;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Undergrowth;

/// <summary>Knows which prototypes are <see cref="WGUndergrowthComponent"/>, and which biomes have any.</summary>
public sealed partial class WGUndergrowthSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly HashSet<string> _known = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnReloaded);
        Find();
    }

    private void OnReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>())
            Find();
    }

    private void Find()
    {
        _known.Clear();
        var name = Factory.GetComponentName<WGUndergrowthComponent>();
        foreach (var proto in _prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Components.ContainsKey(name))
                _known.Add(proto.ID);
        }
    }

    /// <summary>Whether a biome's entity is left to the clients.</summary>
    public bool IsUndergrowth(string proto) => _known.Contains(proto);

    /// <summary>Whether anything in these layers is left to the clients.</summary>
    public bool HasAny(List<IBiomeLayer> layers)
    {
        foreach (var layer in layers)
        {
            if (layer is BiomeMetaLayer meta && _prototypes.TryIndex<BiomeTemplatePrototype>(meta.Template, out var template) && HasAny(template.Layers))
                return true;

            if (layer is not BiomeEntityLayer entities)
                continue;

            foreach (var proto in entities.Entities)
            {
                if (_known.Contains(proto))
                    return true;
            }
        }

        return false;
    }
}
