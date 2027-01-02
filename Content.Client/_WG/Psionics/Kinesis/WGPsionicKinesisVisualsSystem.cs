using System.Numerics;
using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Kinesis;

/// <summary>
/// What Kinesis looks like: a gripped object tinted in its psion's colour, a lifted body hanging and swaying above
/// the floor, and the dark closing in on the screen of someone being crushed.
/// </summary>
public sealed partial class WGPsionicKinesisVisualsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private WGPsionicKinesisMomentSystem _moments = default!;

    private const float TintBlend = 0.45f;
    private const float RiseSeconds = 0.3f;
    private const float Height = 0.35f;
    private const float Sway = 0.04f;

    /// <summary>Seconds a lifted body takes to come down: let go of, or driven into the floor.</summary>
    private const float FallSeconds = 0.3f;
    private const float SlamSeconds = 0.1f;

    private readonly Dictionary<EntityUid, Color> _tinted = new();
    private readonly Dictionary<EntityUid, Vector2> _raised = new();
    private readonly List<EntityUid> _stale = new();
    private WGPsionicCrushOverlay _crush = default!;

    public override void Initialize()
    {
        base.Initialize();
        _crush = new WGPsionicCrushOverlay();
        _overlays.AddOverlay(_crush);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_crush);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        Tint();
        Raise(frameTime);
    }

    private void Tint()
    {
        var query = EntityQueryEnumerator<WGPsionicGrippedComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var gripped, out var sprite))
        {
            if (_tinted.ContainsKey(uid))
                continue;

            _tinted[uid] = sprite.Color;
            var tint = Color.InterpolateBetween(sprite.Color, gripped.Colour, TintBlend);
            _sprite.SetColor((uid, sprite), tint.WithAlpha(sprite.Color.A));
        }

        _stale.Clear();
        foreach (var uid in _tinted.Keys)
        {
            if (!HasComp<WGPsionicGrippedComponent>(uid))
                _stale.Add(uid);
        }

        foreach (var uid in _stale)
        {
            var colour = _tinted[uid];
            _tinted.Remove(uid);
            if (TryComp<SpriteComponent>(uid, out var sprite))
                _sprite.SetColor((uid, sprite), colour);
        }
    }

    /// <summary>Moves each lifted sprite by the change in its lift, so offsets set by anything else are kept.</summary>
    private void Raise(float frameTime)
    {
        var time = (float) _timing.RealTime.TotalSeconds;
        var sway = _cfg.GetCVar(CCVars.ReducedMotion) ? 0f : Sway;
        var query = EntityQueryEnumerator<WGPsionicLiftedComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var lifted, out var sprite))
        {
            var applied = _raised.GetValueOrDefault(uid);
            var rise = MathF.Min(lifted.Height, applied.Y + lifted.Height * frameTime / RiseSeconds);
            var goal = new Vector2(MathF.Sin(time * 2.1f + uid.Id) * sway, rise + MathF.Sin(time * 3.3f) * sway);
            _sprite.SetOffset((uid, sprite), sprite.Offset - applied + goal);
            _raised[uid] = goal;
        }

        _stale.Clear();
        foreach (var uid in _raised.Keys)
        {
            if (!HasComp<WGPsionicLiftedComponent>(uid))
                _stale.Add(uid);
        }

        foreach (var uid in _stale)
        {
            var applied = _raised[uid];
            if (!TryComp<SpriteComponent>(uid, out var sprite))
            {
                _raised.Remove(uid);
                continue;
            }

            var slammed = _moments.Playing.TryGetValue(uid, out var playing) && playing.Moment == WGPsionicKinesisMoment.Slam;
            var fall = Height * frameTime / (slammed ? SlamSeconds : FallSeconds);
            var goal = applied.Length() <= fall ? Vector2.Zero : applied - applied.Normalized() * fall;
            _sprite.SetOffset((uid, sprite), sprite.Offset - applied + goal);
            if (goal == Vector2.Zero)
                _raised.Remove(uid);
            else
                _raised[uid] = goal;
        }
    }
}
