using Content.Client.Rotation;
using Content.Shared._WG.Cathedral.People;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Cathedral.People;

/// <summary>Turns a body that has been laid straight. It lay there before, so nothing else tells its sprite to.</summary>
public sealed partial class WGLaidStraightVisualsSystem : EntitySystem
{
    private const float Takes = 0.1f;

    [Dependency] private RotationVisualizerSystem _rotation = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLaidStraightComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnState(Entity<WGLaidStraightComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite))
            _rotation.AnimateSpriteRotation(ent, sprite, ent.Comp.Turned, Takes);
    }
}
