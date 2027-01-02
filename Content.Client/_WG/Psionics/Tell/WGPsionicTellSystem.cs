using Content.Client._WG.Noise;
using Content.Shared._WG.Psionics;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Tell;

/// <summary>
/// What everyone near a psion notices. The world goes faintly quieter round one who is drawing; a power landing cuts
/// a short hole in the sound, with a ripple at the edge of the view and a hex shimmer on what it touched.
/// </summary>
public sealed partial class WGPsionicTellSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGMasterGainSystem _gain = default!;

    private const string TellKey = "psionics-tell";
    private const string DrawKey = "psionics-draw";

    /// <summary>How much of the mix is left round a psion who is drawing.</summary>
    private const float DrawGain = 0.8f;

    /// <summary>Seconds for the sound to fall away and to come back.</summary>
    private const float Fall = 0.04f;
    private const float Rise = 0.18f;

    private WGPsionicTellOverlay _ripple = default!;
    private WGPsionicShimmerOverlay _shimmer = default!;
    private TimeSpan _holeStart;
    private float _holeSeconds;
    private float _holeFloor = 1f;
    private float _drawFactor = 1f;

    /// <summary>How much of the mix the silence of a power leaves right now: 1 when there is none.</summary>
    public float Left { get; private set; } = 1f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGPsionicTellEvent>(OnTell);
        SubscribeNetworkEvent<WGPsionicShimmerEvent>(OnShimmer);
        _ripple = new WGPsionicTellOverlay();
        _shimmer = new WGPsionicShimmerOverlay();
        _overlays.AddOverlay(_ripple);
        _overlays.AddOverlay(_shimmer);
        Subs.CVar(_cfg, CCVars.ReducedMotion, OnReducedMotion, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_ripple);
        _overlays.RemoveOverlay(_shimmer);
        _gain.Clear(TellKey);
        _gain.Clear(DrawKey);
    }

    private void OnReducedMotion(bool reduced)
    {
        _ripple.Still = reduced;
        _shimmer.Still = reduced;
    }

    private void OnTell(WGPsionicTellEvent ev)
    {
        Hole(ev.Seconds, ev.Kind switch
        {
            WGPsionicTellKind.Capstone => 0f,
            WGPsionicTellKind.Presence => 0.2f,
            _ => 0.1f,
        });

        if (_cfg.GetCVar(WGPsionicsCVars.TellVisual))
            _ripple.Start(ev.Seconds, ev.Colour, ev.Kind);
    }

    private void OnShimmer(WGPsionicShimmerEvent ev)
    {
        var coords = GetCoordinates(ev.At);
        if (coords.IsValid(EntityManager))
            _shimmer.Add(_transform.ToMapCoordinates(coords), ev.Colour, ev.Radius, ev.Seconds, ev.Shape);
    }

    /// <summary>Cuts a hole in everything this player hears: down to <paramref name="floor"/> of the mix for this long.</summary>
    public void Hole(float seconds, float floor)
    {
        var now = _timing.RealTime;
        var left = _holeSeconds - (float) (now - _holeStart).TotalSeconds;
        if (left > seconds && _holeFloor <= floor)
            return;

        _holeStart = now;
        _holeSeconds = seconds;
        _holeFloor = floor;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var t = (float) (_timing.RealTime - _holeStart).TotalSeconds;
        var hole = 1f;
        if (t >= 0f && t < _holeSeconds + Rise)
        {
            var down = Math.Clamp(t / Fall, 0f, 1f);
            var up = Math.Clamp((t - _holeSeconds) / Rise, 0f, 1f);
            hole = MathHelper.Lerp(MathHelper.Lerp(1f, _holeFloor, down), 1f, up);
        }

        Left = hole;
        _gain.Set(TellKey, hole);

        var target = DrawingNearby() ? DrawGain : 1f;
        var step = frameTime * 0.6f;
        _drawFactor = _drawFactor < target ? Math.Min(target, _drawFactor + step) : Math.Max(target, _drawFactor - step);
        _gain.Set(DrawKey, _drawFactor);
    }

    /// <summary>Whether a psion is drawing close enough for this player to feel the quiet.</summary>
    private bool DrawingNearby()
    {
        if (_player.LocalEntity is not { } local || !TryComp(local, out TransformComponent? xform))
            return false;

        var here = _transform.GetMapCoordinates(local, xform);
        var radius = _cfg.GetCVar(WGPsionicsCVars.TellDrawRadius);
        var query = EntityQueryEnumerator<WGPsionicDrawingComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var other))
        {
            var there = _transform.GetMapCoordinates(uid, other);
            if (there.MapId == here.MapId && (there.Position - here.Position).LengthSquared() <= radius * radius)
                return true;
        }

        return false;
    }
}
