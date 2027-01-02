using System.Numerics;
using Content.Shared._WG.Psionics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Undertow;

/// <summary>
/// The Deep: once in a while something vast and slow passes below, a darker shape under the floor with a faint blue
/// line along its back. With reduced motion it rises and sinks in place instead.
/// </summary>
public sealed partial class WGPsionicDeepOverlay : Overlay
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;

    private const float PassSeconds = 20f;
    private const int Segments = 7;

    private TimeSpan _next;
    private TimeSpan _passStart;
    private bool _passing;
    private Vector2 _direction;
    private float _offset;
    private float _size;

    /// <summary>True with reduced motion.</summary>
    public bool Still;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    public WGPsionicDeepOverlay()
    {
        IoCManager.InjectDependencies(this);
        _next = _timing.RealTime + TimeSpan.FromSeconds(4);
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        var now = _timing.RealTime;
        if (!_passing && now >= _next)
        {
            _passing = true;
            _passStart = now;
            var angle = _random.NextFloat(0f, MathF.Tau);
            _direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            _offset = _random.NextFloat(-3f, 3f);
            _size = _random.NextFloat(4f, 7f);
        }

        if (_passing && (now - _passStart).TotalSeconds >= PassSeconds)
        {
            _passing = false;
            _next = now + TimeSpan.FromSeconds(_random.NextFloat(25f, 50f));
        }

        return _passing;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var t = (float) (_timing.RealTime - _passStart).TotalSeconds / PassSeconds;
        var fade = MathF.Sin(MathF.PI * Math.Clamp(t, 0f, 1f));
        var centre = args.WorldAABB.Center;
        var across = new Vector2(-_direction.Y, _direction.X);
        var span = Math.Max(args.WorldAABB.Width, args.WorldAABB.Height) + _size * Segments;
        var head = Still
            ? centre + across * _offset
            : centre + across * _offset + _direction * (t - 0.5f) * span;

        // A long body, widest a third of the way back, tapering to the tail.
        for (var i = 0; i < Segments; i++)
        {
            var along = i / (float) (Segments - 1);
            var width = _size * (0.55f + 0.45f * MathF.Sin(MathF.PI * Math.Min(1f, along * 1.5f))) * (1f - along * 0.6f);
            var sway = Still ? 0f : MathF.Sin(t * 6f + i * 0.7f) * 0.6f;
            var at = head - _direction * along * _size * 1.4f * Segments * 0.5f + across * sway;
            handle.DrawCircle(at, width, Color.Black.WithAlpha(0.35f * fade));
            handle.DrawCircle(at + across * width * 0.3f, width * 0.15f, WGPsionics.FieldBlueDim.WithAlpha(0.25f * fade));
        }
    }
}
