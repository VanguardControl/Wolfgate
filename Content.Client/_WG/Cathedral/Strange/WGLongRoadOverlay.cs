using System.Numerics;
using Content.Client._WG.Cathedral.People;
using Content.Client._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Strange;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cathedral.Strange;

/// <summary>Draws the people who run on the Long Road, in what they landed in.</summary>
public sealed partial class WGLongRoadOverlay : Overlay
{
    /// <summary>Tiles they get on and are brought back, seconds that takes, steps in a second and how high each is.</summary>
    private const float Gains = 0.35f, Takes = 3f, Steps = 2.4f, Hop = 0.09f;

    /// <summary>How far the middle of somebody is above where their feet are.</summary>
    private const float Feet = 0.35f;

    private static readonly ProtoId<WGFolkSetPrototype> Folk = "WGFolkShard";

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly List<(Vector2 At, float Up, Entity<SpriteComponent> Who, Direction Faces, float Alpha)> _run = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    public WGLongRoadOverlay()
    {
        IoCManager.InjectDependencies(this);
        // Over the ground as it is sung.
        ZIndex = 3;
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _entities.System<WGCathedralSightSystem>().Amount > 0f && _entities.TryGetComponent<WGCathedralLayerComponent>(args.MapUid, out var layer)
               && WGLongRoadSightSystem.Run(layer);
    }

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!_entities.TryGetComponent<WGCathedralLayerComponent>(args.MapUid, out var layer) || args.Viewport.Eye is not { } eye)
            return;

        var amount = _entities.System<WGCathedralSightSystem>().Amount;
        var folk = _entities.System<WGFolkSystem>();
        var seconds = (float) (_timing.RealTime.TotalSeconds % 3600.0);
        var box = args.WorldAABB.Enlarged(1f);
        var way = Vector2.Normalize(new Vector2(layer.LongRoad.X, layer.LongRoad.Y));
        _run.Clear();
        for (var third = 0; third < 3; third++)
        for (var i = 0; i < WGLongRoadSightSystem.Runners.Length; i++)
        {
            // The three thirds are the same, so whoever is put back by one of them sees nobody jump.
            var (number, along, off, back) = WGLongRoadSightSystem.Runners[i];
            var at = layer.Centre + WGLongRoad.At(layer.LongRoad, third + along, off);
            if (!box.Contains(at) || folk.Dressed(Folk, number, WGFolkDress.Work) is not { } who)
                continue;

            var alpha = WGCathedralSungOverlay.Turned(at.Floored(), layer, amount);
            if (alpha <= 0f)
                continue;

            var goes = back ? -way : way;
            var to = eye.Position.Position - at;
            var looks = i == WGLongRoadSightSystem.Smiles && to.Length() is > 0.1f and < WGLongRoadSightSystem.Near;
            var faces = ((looks ? to : goes).ToWorldAngle() + eye.Rotation).GetCardinalDir();
            at += goes * Gains * MathF.Sin(MathF.Tau * (seconds / Takes + i * 0.37f));
            _run.Add((at, Hop * MathF.Abs(MathF.Sin(MathF.PI * (seconds * Steps + i * 0.61f))), who, faces, alpha));
        }

        // What is nearer the bottom of the screen stands in front.
        var up = (-eye.Rotation).RotateVec(Vector2.UnitY);
        _run.Sort((a, b) => Vector2.Dot(b.At, up).CompareTo(Vector2.Dot(a.At, up)));
        var sprites = _entities.System<SpriteSystem>();
        foreach (var (at, hop, who, faces, alpha) in _run)
        {
            sprites.SetColor(who.AsNullable(), Color.White.WithAlpha(alpha));
            sprites.RenderSprite(who, args.WorldHandle, eye.Rotation, Angle.Zero, at + up * (Feet + hop), faces);
        }

        args.WorldHandle.SetTransform(Matrix3x2.Identity);
    }
}
