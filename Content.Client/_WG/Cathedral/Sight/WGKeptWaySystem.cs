using System.Numerics;
using Content.Client._WG.Cathedral.Laws;
using Content.Client._WG.Cathedral.Strange;
using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.Sight;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cathedral.Sight;

/// <summary>As it is sung, the lights on the way to the place that is kept for you burn white: the lamps by the road, and in the nave those along the pews.</summary>
public sealed partial class WGKeptWaySystem : EntitySystem
{
    /// <summary>Seconds a light takes to turn, and between two looks at what has come into view.</summary>
    private const float Turns = 0.6f, Every = 0.25f;

    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;
    [Dependency] private WGShardLightSystem _lights = default!;

    private readonly Dictionary<EntityUid, Way> _white = new();
    private readonly List<EntityUid> _done = new();
    private TimeSpan _next, _carried;

    /// <summary>A light that is white, or turning.</summary>
    private sealed class Way
    {
        public float At;
        public bool On;
    }

    /// <summary>How many lights show the way now.</summary>
    public int Showing => _white.Count;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(WGLongRoadSightSystem));
    }

    /// <summary>The Long Road has put somebody back: the lights that they see there are white already.</summary>
    public void Carry()
    {
        _carried = _timing.RealTime + TimeSpan.FromSeconds(WGTwofoldSystem.Comes);
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var carried = _timing.RealTime < _carried;
        if (_timing.RealTime >= _next || carried)
        {
            _next = _timing.RealTime + TimeSpan.FromSeconds(Every);
            LookAround();
        }

        foreach (var (uid, way) in _white)
        {
            if (!TryComp<PointLightComponent>(uid, out var light))
            {
                _done.Add(uid);
                continue;
            }

            var goal = way.On ? _sight.Amount : 0f;
            var step = carried ? 1f : frameTime / Turns;
            way.At += Math.Clamp(goal - way.At, -step, step);
            _lights.SetWhite((uid, light), way.At);
            if (way is { On: false, At: <= 0f })
                _done.Add(uid);
        }

        foreach (var uid in _done)
        {
            _white.Remove(uid);
        }

        _done.Clear();
    }

    private void LookAround()
    {
        foreach (var way in _white.Values)
        {
            way.On = false;
        }

        if (_sight.Amount <= 0f || _player.LocalEntity is not { } me || CompOrNull<WGShutEyesComponent>(me)?.Place is not { } place
            || Transform(me).MapUid is not { } map || !TryComp<WGCathedralLayerComponent>(map, out var layer) || !layer.Ground
            || _eyes.CurrentEye.Position.MapId != Transform(me).MapID)
            return;

        var from = _transform.GetWorldPosition(me);
        if (WGCathedralNave.Contains(from - layer.Centre))
            Mark<WGFeastLightComponent>(map, from, place);
        else
            Mark<WGHandLampComponent>(map, from, place);
    }

    private void Mark<T>(EntityUid map, Vector2 from, Vector2 to) where T : IComponent
    {
        var lights = EntityQueryEnumerator<T, PointLightComponent, TransformComponent>();
        while (lights.MoveNext(out var uid, out var kind, out _, out var xform))
        {
            if (xform.MapUid != map || kind is WGFeastLightComponent { Window: true } || !WGCathedralSight.OnTheWay(from, to, _transform.GetWorldPosition(xform)))
                continue;

            if (!_white.TryGetValue(uid, out var way))
                _white[uid] = way = new Way();
            way.On = true;
        }
    }
}
