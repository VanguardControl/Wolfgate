using Content.Shared._WG.Psionics.Keystones;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Psionics.Keystones;

/// <summary>Gives a Keystone's storm or wave its Esper's colour.</summary>
public sealed partial class WGPsionicCelestialVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicCelestialComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnState(Entity<WGPsionicCelestialComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _sprite.LayerSetColor(ent.Owner, WGPsionicCelestialLayers.Tint, ent.Comp.Colour);
    }
}
