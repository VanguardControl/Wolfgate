using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Strange;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cathedral.Strange;

/// <summary>Draws the flames of the candles: each lies toward its owner as the screen shows them, and all stand up on the stroke.</summary>
public sealed partial class WGLivingCandleSystem : EntitySystem
{
    /// <summary>Seconds in which a flame swings one of its ways round.</summary>
    private const float Swings = 0.07f;

    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    /// <summary>The way each flame is drawn, and whether violet.</summary>
    private readonly Dictionary<EntityUid, (byte Way, bool Violet)> _drawn = new();
    private float _since;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLivingCandleComponent, ComponentShutdown>((uid, _, _) => _drawn.Remove(uid));
        SubscribeLocalEvent<WGLivingCandleComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnState(Entity<WGLivingCandleComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (TryComp<SpriteComponent>(ent, out var sprite))
            _sprites.LayerSetRsiState((ent, sprite), WGLivingCandleLayers.Wax, $"wax{ent.Comp.Tall % 3}");
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _since += frameTime;
        if (_since < Swings)
            return;

        _since = 0f;
        var now = _timing.CurTime;
        // A flame is drawn as it lies on the screen, whichever way the ship under it has turned.
        var turned = (float) _eyes.CurrentEye.Rotation.Theta;
        var candles = EntityQueryEnumerator<WGLivingCandleComponent, SpriteComponent, TransformComponent>();
        while (candles.MoveNext(out var uid, out var candle, out var sprite, out var xform))
        {
            var way = candle.Way;
            if (way < WGCandleField.Ways)
            {
                way = CompOrNull<WGCathedralLayerComponent>(xform.MapUid)?.Held(now) == true
                    ? WGCandleField.Upright
                    : WGCandleField.Way(way * MathF.Tau / WGCandleField.Ways + turned);
            }

            var known = _drawn.TryGetValue(uid, out var drawn);
            var next = known ? WGCandleField.Step(drawn.Way, way) : way;
            if (known && drawn == (next, candle.Violet))
                continue;

            _drawn[uid] = (next, candle.Violet);
            var lit = next != WGCandleField.Unlit;
            _sprites.LayerSetVisible((uid, sprite), WGLivingCandleLayers.Flame, lit);
            if (lit)
                _sprites.LayerSetRsiState((uid, sprite), WGLivingCandleLayers.Flame, $"{(candle.Violet ? "v" : "f")}{(next == WGCandleField.Upright ? "up" : next)}");
        }
    }
}
