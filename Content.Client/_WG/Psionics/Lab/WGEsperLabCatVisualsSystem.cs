using Content.Shared._WG.Psionics.Lab;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Lab;

/// <summary>While the lab's cat is in two places, one of her fades as the other comes in, and back again.</summary>
public sealed partial class WGEsperLabCatVisualsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const float Middle = 0.62f;
    private const float Swing = 0.28f;

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var wave = _cfg.GetCVar(CCVars.ReducedMotion) ? 0f : MathF.Sin((float) _timing.RealTime.TotalSeconds * 2.2f);
        var query = EntityQueryEnumerator<WGEsperLabCatComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var cat, out var sprite))
        {
            var alpha = cat.Other == null && !cat.Echo ? 1f : Middle + Swing * (cat.Echo ? -wave : wave);
            if (Math.Abs(sprite.Color.A - alpha) > 0.004f)
                _sprite.SetColor((uid, sprite), sprite.Color.WithAlpha(alpha));
        }
    }
}
