using System.Numerics;
using Content.Shared._WG.RaceOni.ShoulderLoad;
using Robust.Client.GameObjects;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.RaceOni;

/// <summary>Draws a carried crate up on the shoulder, over its carrier, with the crate's own sprite.</summary>
public sealed partial class WGShoulderedVisualsSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>How far up and to the side a load sits, in tiles.</summary>
    private static readonly Vector2 Lift = new(0.2f, 0.5f);

    /// <summary>How each load was drawn before it was lifted.</summary>
    private readonly Dictionary<EntityUid, (Vector2 Offset, int Depth)> _before = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShoulderedComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGShoulderedComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(Entity<WGShoulderedComponent> ent, ref ComponentStartup args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite) || !_before.TryAdd(ent, (sprite.Offset, sprite.DrawDepth)))
            return;

        _sprite.SetOffset((ent.Owner, sprite), sprite.Offset + Lift);
        _sprite.SetDrawDepth((ent.Owner, sprite), (int) DrawDepth.OverMobs);
    }

    private void OnShutdown(Entity<WGShoulderedComponent> ent, ref ComponentShutdown args)
    {
        if (!_before.Remove(ent, out var before) || TerminatingOrDeleted(ent) || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        _sprite.SetOffset((ent.Owner, sprite), before.Offset);
        _sprite.SetDrawDepth((ent.Owner, sprite), before.Depth);
    }
}
