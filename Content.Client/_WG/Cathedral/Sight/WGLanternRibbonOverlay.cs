using System.Numerics;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Strange;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Timing;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.Cathedral.Sight;

/// <summary>Two ribbons on each lantern as it is sung. They lie out to where the hand is, whatever the wind does.</summary>
public sealed partial class WGLanternRibbonOverlay : Overlay
{
    private const float Pixel = 1f / EyeManager.PixelsPerMeter;

    /// <summary>How far they wave and hang at the end, in pixels, and how fast.</summary>
    private const float Waves = 2.2f, Hangs = 6f, Speed = 2.2f;

    /// <summary>Each with its colour, its length and the height it is tied at in pixels, how far it lies to one side, and where in its wave it begins.</summary>
    private static readonly (Color Colour, Color Fold, int Length, float Tied, float Aside, float Phase)[] Ribbons =
    {
        (Color.FromHex("#7c9aa8"), Color.FromHex("#617883"), 26, 20f, -0.16f, 1.7f),
        (Color.FromHex("#a85c42"), Color.FromHex("#834834"), 32, 23f, 0.16f, 0f),
    };

    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public WGLanternRibbonOverlay()
    {
        IoCManager.InjectDependencies(this);
        ZIndex = (int) DrawDepth.OverMobs;
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _entities.System<WGCathedralSightSystem>().Amount > 0f && _entities.HasComponent<WGCathedralLayerComponent>(args.MapUid);
    }

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!_entities.TryGetComponent<WGCathedralLayerComponent>(args.MapUid, out var layer) || layer.Bearings.Count == 0)
            return;

        var transform = _entities.System<SharedTransformSystem>();
        var twofold = _entities.System<WGTwofoldSystem>();
        var handle = args.WorldHandle;
        var now = _timing.CurTime;
        var turn = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        var hand = WGCathedralBreath.Hand(now, layer.Bearings, layer.Keeps(WGCathedralChapelKind.Belfry)) + (float) turn.Theta;
        var time = _config.GetCVar(CCVars.ReducedMotion) ? 0f : (float) (now.TotalSeconds % 1000) * Speed;
        var upright = Matrix3Helpers.CreateRotation(-turn);
        var view = args.WorldAABB.Enlarged(2f);
        var lamps = _entities.EntityQueryEnumerator<WGHandLampComponent, TransformComponent>();
        while (lamps.MoveNext(out var uid, out _, out var xform))
        {
            var at = transform.GetWorldPosition(xform);
            var alpha = twofold.TurnedBy(uid);
            if (xform.MapUid != args.MapUid || alpha <= 0f || !view.Contains(at))
                continue;

            var own = WGLongRoad.Source(at.Floored(), layer.Centre, layer.LongRoad).X;
            handle.SetTransform(Matrix3x2.Multiply(upright, Matrix3Helpers.CreateTranslation(at)));
            foreach (var (colour, fold, length, tied, aside, phase) in Ribbons)
            {
                var way = new Angle(hand + aside).ToVec();
                var side = new Vector2(-way.Y, way.X);
                for (var i = 0; i < length; i += 2)
                {
                    var along = i / (float) length;
                    var wave = phase + own + along * 5f - time;
                    var spot = way * i + side * (MathF.Sin(wave) * Waves * along) + new Vector2(0f, tied - Hangs * along * along);
                    var corner = new Vector2(MathF.Round(spot.X) - 1f, MathF.Round(spot.Y) - 1f) * Pixel;
                    handle.DrawRect(Box2.FromDimensions(corner, new Vector2(3f, 3f) * Pixel), (MathF.Cos(wave) > -0.2f ? colour : fold).WithAlpha(alpha));
                }
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
    }
}
