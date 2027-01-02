using Content.Shared._WG.Psionics.Pair;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Pair;

/// <summary>A thing in two places looks the same in both, and fades in one as it comes in in the other.</summary>
public sealed partial class WGPsionicPairedVisualsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const float Middle = 0.62f;
    private const float Swing = 0.28f;

    /// <summary>The thing may change while it is in two, so its look is taken again this often.</summary>
    private static readonly TimeSpan LookAgain = TimeSpan.FromSeconds(0.5);

    /// <summary>How solid the things themselves were before.</summary>
    private readonly Dictionary<EntityUid, float> _before = new();
    private TimeSpan _nextLook;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicPairedComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnShutdown(Entity<WGPsionicPairedComponent> ent, ref ComponentShutdown args)
    {
        if (_before.Remove(ent, out var alpha) && TryComp<SpriteComponent>(ent, out var sprite))
            _sprite.SetColor((ent.Owner, sprite), sprite.Color.WithAlpha(alpha));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var look = _timing.RealTime >= _nextLook;
        if (look)
            _nextLook = _timing.RealTime + LookAgain;

        var wave = _cfg.GetCVar(CCVars.ReducedMotion) ? 0f : MathF.Sin((float) _timing.RealTime.TotalSeconds * 2.2f);
        var query = EntityQueryEnumerator<WGPsionicPairedComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var pair, out var sprite))
        {
            if (!pair.Echo)
                _before.TryAdd(uid, sprite.Color.A);
            else if (look && pair.Other is { } other && TryComp<SpriteComponent>(other, out var source))
            {
                _sprite.CopySprite((other, source), (uid, sprite));
                // The hover outline of the thing itself comes along as a post-shader with no prototype.
                _sprite.ClearPostShaders(sprite);
                _sprite.SetVisible((uid, sprite), true);
            }

            _sprite.SetColor((uid, sprite), sprite.Color.WithAlpha(Middle + Swing * (pair.Echo ? -wave : wave)));
        }
    }
}
