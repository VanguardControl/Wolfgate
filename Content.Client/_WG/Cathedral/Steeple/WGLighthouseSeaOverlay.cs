using System.Numerics;
using Content.Client._WG.Cathedral.Sight;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Cathedral.Steeple;

/// <summary>As it is sung the steeple is a lighthouse. The sea is a long way below its windows, further the higher you are, and its light goes over it.</summary>
public sealed partial class WGLighthouseSeaOverlay : Overlay
{
    /// <summary>The highest deck, which is smaller than the others, and tiles from its middle to the outside of its walls.</summary>
    private const int Top = 4;
    private const float TopWalls = 7.5f;

    /// <summary>Waves to a tile and tiles to where they break, from the lowest deck and from the top.</summary>
    private const float Large = 2.1f, Small = 3f, Widest = 12.4f, Narrowest = 10.6f;

    private static readonly ProtoId<ShaderPrototype> Shader = "WGCathedralLighthouseSea";
    private static readonly ResPath Picture = new("/Textures/_WG/Cathedral/Sung/evening_sea.png");

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceCache _cache = default!;

    private readonly WGQuads _quads = new();
    private readonly ShaderInstance _sea;
    private Texture? _water;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

    public WGLighthouseSeaOverlay()
    {
        IoCManager.InjectDependencies(this);
        _sea = _prototypes.Index(Shader).InstanceUnique();
        // Over the sky.
        ZIndex = 5;
    }

    /// <inheritdoc/>
    protected override void DisposeBehavior()
    {
        base.DisposeBehavior();
        _sea.Dispose();
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        // The levels below are drawn first, each by itself, and yours over them.
        return _player.LocalEntity is { } me && _entities.TryGetComponent<TransformComponent>(me, out var xform) && xform.MapUid == args.MapUid
               && _entities.System<WGSteepleSightSystem>().Outside > 0f;
    }

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!_entities.TryGetComponent<WGCathedralLayerComponent>(args.MapUid, out var layer))
            return;

        _water ??= _cache.GetResource<TextureResource>(Picture).Texture;
        var deck = Math.Clamp(_entities.TryGetComponent<CEZMapComponent>(args.MapUid, out var level) ? level.Depth : 1, 1, Top);
        var up = (deck - 1f) / (Top - 1f);
        var seconds = (float) _timing.RealTime.TotalSeconds;
        _sea.SetParameter("time", seconds);
        _sea.SetParameter("frame", (float) WGEveningSea.Frame(seconds));
        _sea.SetParameter("waves", MathHelper.Lerp(Large, Small, up));
        _sea.SetParameter("grain", args.WorldBounds.Box.Width / args.Viewport.Size.X);
        _sea.SetParameter("deck", deck == Top ? TopWalls : WGSteepleSightSystem.Walls);
        _sea.SetParameter("rocks", MathHelper.Lerp(Widest, Narrowest, up));
        // The shadow that goes over the land is the beam of it.
        _sea.SetParameter("beam", new Angle(WGCathedralBreath.Hand(_timing.CurTime, layer.Bearings, layer.Keeps(WGCathedralChapelKind.Belfry))).ToVec());
        _sea.SetParameter("amount", _entities.System<WGSteepleSightSystem>().Outside);

        args.WorldHandle.UseShader(_sea);
        var (view, white) = (args.WorldAABB, Color.White);
        _quads.Add(args.WorldHandle, _water, view, view.Translated(-layer.Centre - WGSteepleSightSystem.Middle), white, white, white, white);
        _quads.Flush(args.WorldHandle, _water);
        args.WorldHandle.UseShader(null);
    }
}
