using Content.Shared._WG.Proteans;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Proteans;

/// <summary>Tints a sludge pet in its Protean's accent colour.</summary>
public sealed partial class WGProteanPetVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanPetComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGProteanPetComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnStartup(Entity<WGProteanPetComponent> ent, ref ComponentStartup args)
    {
        Tint(ent);
    }

    private void OnState(Entity<WGProteanPetComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Tint(ent);
    }

    private void Tint(Entity<WGProteanPetComponent> ent)
    {
        if (TryComp(ent, out SpriteComponent? sprite) && _sprite.LayerMapTryGet((ent, sprite), WGProteanPetLayers.Body, out var layer, false))
            _sprite.LayerSetColor((ent, sprite), layer, ent.Comp.Accent);
    }
}
