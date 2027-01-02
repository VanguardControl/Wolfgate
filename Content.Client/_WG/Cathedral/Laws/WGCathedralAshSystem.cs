using System.Numerics;
using Content.Client._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cathedral.Laws;

/// <summary>Ash rises where there is a sound. Sounds from off screen show at the edge they come from; on the screen it is a wisp underfoot.</summary>
public sealed partial class WGCathedralAshSystem : EntitySystem
{
    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>The ash that is up.</summary>
    public readonly WGAshPuffs Ash = new();

    /// <summary>When all the ash in the air last began to drop.</summary>
    public TimeSpan Fell { get; private set; } = TimeSpan.FromHours(-1);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGAshJumpEvent>(OnJump);
        _overlays.AddOverlay(new WGCathedralAshOverlay());
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<WGCathedralAshOverlay>();
    }

    private void OnJump(WGAshJumpEvent args)
    {
        if (args.How == WGAshJump.Falls)
            Fell = _timing.RealTime;

        var at = GetCoordinates(args.At);
        if (at.IsValid(EntityManager))
            Jump(_transform.ToMapCoordinates(at), args.How == WGAshJump.Tap ? 1f : 2f);
    }

    /// <summary>Has the ash come up somewhere.</summary>
    public void Jump(MapCoordinates at, float size, bool low = false)
    {
        var eye = _eyes.CurrentEye;
        var half = _eyes.GetWorldViewbounds().Box.Size / 2f;
        Ash.Jump(at, size, low, _timing.RealTime, place => WGAshPuffs.Show(eye.Rotation.RotateVec(place.Position - eye.Position.Position), half, out _));
    }

    /// <summary>Takes the ash that is up along with somebody who is put down elsewhere.</summary>
    public void Carry(Vector2 by) => Ash.Carry(by);
}

/// <summary>Draws the ash as it comes up and settles.</summary>
public sealed partial class WGCathedralAshOverlay : Overlay
{
    /// <summary>How solid a puff is at its thickest, and tiles short of the edge of the screen at which it stands.</summary>
    private const float Thick = 0.36f, Inside = 0.9f;

    /// <summary>How much of a puff's size and thickness there is on the screen, where anybody sees for themselves what it was.</summary>
    private const float Wisp = 0.45f, Thin = 0.5f;

    /// <summary>The clouds a puff is made of, and the corners of each.</summary>
    private const int Clouds = 7, Corners = 14;

    /// <summary>Plain ash. Any warmer and it is taken for a lantern.</summary>
    private static readonly Color Ash = Color.FromHex("#9E9094"), Chaff = Color.FromHex("#e2cf96");

    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly DrawVertexUV2DColor[] _fan = new DrawVertexUV2DColor[Corners + 2];

    /// <summary>What is on the screen lies under everybody's feet, and what comes from past its edge over everything.</summary>
    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities | OverlaySpace.WorldSpace;

    public WGCathedralAshOverlay()
    {
        IoCManager.InjectDependencies(this);
        ZIndex = 4;
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return args.Viewport.Eye != null && _entities.System<WGCathedralAshSystem>().Ash.Up.Count > 0
               && _entities.HasComponent<WGCathedralLayerComponent>(args.MapUid);
    }

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye)
            return;

        var still = _config.GetCVar(CCVars.ReducedMotion);
        var colour = Color.InterpolateBetween(Ash, Chaff, _entities.System<WGCathedralSightSystem>().Amount);
        var turn = -eye.Rotation;
        var centre = eye.Position.Position;
        var half = args.WorldBounds.Box.Size / 2f - new Vector2(Inside, Inside);
        var now = _timing.RealTime;
        var under = args.Space == OverlaySpace.WorldSpaceBelowEntities;
        foreach (var puff in _entities.System<WGCathedralAshSystem>().Ash.Up)
        {
            var age = (float) (now - puff.Start).TotalSeconds / puff.Life;
            if (puff.At.MapId != args.MapId || age is < 0f or >= 1f)
                continue;

            var off = WGAshPuffs.Show(eye.Rotation.RotateVec(puff.At.Position - centre), half, out var past);
            if (past == under || !past && puff.Low)
                continue;

            var size = puff.Size * (past ? 1f : Wisp);
            var seed = (int) (puff.Start.TotalMilliseconds % 9973);
            for (var i = 0; i < Clouds; i++)
            {
                var a = Share(seed + i * 31);
                var b = Share(seed + i * 57 + 11);
                var wide = size * (0.7f + 0.6f * b);
                var side = (i / (Clouds - 1f) - 0.5f) * 4f * size + (a - 0.5f) * 0.6f;
                var rise = still || puff.Low ? 0f : MathF.Sqrt(age) * (0.35f + 0.65f * a) * size;
                var middle = Math.Abs(i / (Clouds - 1f) - 0.5f) * 2f;
                var alpha = Thick * (!past ? Thin : puff.Low ? 0.6f : 1f) * (1f - 0.55f * middle) * MathF.Min(1f, age * 8f) * (1f - age) * (1f - age * 0.3f);
                Cloud(args.WorldHandle, centre + turn.RotateVec(off + new Vector2(side, rise)), turn, new Vector2(wide, wide * 0.55f) * (0.7f + 0.5f * age), colour.WithAlpha(alpha));
            }
        }
    }

    private void Cloud(DrawingHandleWorld handle, Vector2 at, Angle turn, Vector2 size, Color colour)
    {
        _fan[0] = new DrawVertexUV2DColor(at, colour);
        for (var i = 0; i <= Corners; i++)
        {
            _fan[i + 1] = new DrawVertexUV2DColor(at + turn.RotateVec(new Angle(MathF.Tau * i / Corners).ToVec() * size), colour.WithAlpha(0f));
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, Texture.White, _fan);
    }

    private static float Share(int x)
    {
        unchecked
        {
            var hash = (uint) x * 2654435761u;
            hash ^= hash >> 15;
            return (hash & 0xffff) / 65536f;
        }
    }
}
