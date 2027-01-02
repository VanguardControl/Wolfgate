using Content.Client._WG.Audio;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Cathedral.World;

/// <summary>Dips the light at each bell before the Shard rises, and reads what will be heard then. No lamp is touched: only what is seen of them.</summary>
public sealed partial class WGCathedralTollSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private WGAudioPreloadSystem _preload = default!;

    private WGCathedralTollOverlay _dip = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        _dip = new WGCathedralTollOverlay(_timing);
        SubscribeNetworkEvent<WGCathedralTollEvent>(OnToll);
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_dip);
    }

    private void OnToll(WGCathedralTollEvent args)
    {
        _dip.Depth = _cfg.GetCVar(CCVars.ReducedMotion) ? 0.2f : 0.45f;
        // The bell has a breath before it.
        _dip.From = _timing.RealTime + TimeSpan.FromSeconds(2);
        if (!_overlays.HasOverlay<WGCathedralTollOverlay>())
            _overlays.AddOverlay(_dip);

        _preload.Request(new ResPath(WGCathedralSounds.Arrives));
        _preload.Request(new ResPath(WGCathedralSounds.Leaves));
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_dip.Done && _overlays.HasOverlay<WGCathedralTollOverlay>())
            _overlays.RemoveOverlay(_dip);
    }
}

/// <summary>The world drawn darker for half a second, eased both ways, under the interface.</summary>
public sealed class WGCathedralTollOverlay : Overlay
{
    /// <summary>Seconds to darken, to stay dark and to come back.</summary>
    private const float In = 0.12f, Held = 0.5f, Out = 0.9f;

    private readonly IGameTiming _timing;

    public float Depth;
    public TimeSpan From;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public bool Done => (_timing.RealTime - From).TotalSeconds > In + Held + Out;

    public WGCathedralTollOverlay(IGameTiming timing)
    {
        _timing = timing;
        ZIndex = 90;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var t = (float) (_timing.RealTime - From).TotalSeconds;
        var dark = Ease(t / In) - Ease((t - In - Held) / Out);
        if (dark > 0f)
            args.WorldHandle.DrawRect(args.WorldBounds, Color.Black.WithAlpha(Depth * dark));
    }

    private static float Ease(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        return x * x * (3f - 2f * x);
    }
}
