using System.Numerics;
using Content.Shared._WG.Psionics.Keystones;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Map;

namespace Content.Client._WG.Psionics.Keystones;

/// <summary>Draws every Lance in sight, and lights the room along it.</summary>
public sealed partial class WGPsionicLanceVisualsSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>How far apart the lights along a beam are, in tiles, and how far each reaches.</summary>
    private const float Every = 2.5f;
    private const float Radius = 4.5f;

    private readonly Dictionary<EntityUid, List<EntityUid>> _lights = new();
    private readonly List<EntityUid> _over = new();
    private WGPsionicLanceOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new WGPsionicLanceOverlay();
        _overlays.AddOverlay(_overlay);
        Subs.CVar(_cfg, CCVars.ReducedMotion, reduced => _overlay.Still = reduced, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var query = EntityQueryEnumerator<WGPsionicLanceBeamComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var beam, out var xform))
        {
            if (xform.MapID != MapId.Nullspace)
                LightUp(uid, beam, xform);
        }

        if (_lights.Count == 0)
            return;

        foreach (var (uid, lights) in _lights)
        {
            if (HasComp<WGPsionicLanceBeamComponent>(uid))
                continue;

            _over.Add(uid);
            foreach (var light in lights)
            {
                Del(light);
            }
        }

        foreach (var uid in _over)
        {
            _lights.Remove(uid);
        }

        _over.Clear();
    }

    private void LightUp(EntityUid uid, WGPsionicLanceBeamComponent beam, TransformComponent xform)
    {
        if (!_lights.TryGetValue(uid, out var lights))
            _lights[uid] = lights = new List<EntityUid>();

        var from = _transform.GetWorldPosition(xform);
        var way = beam.End - from;
        var length = way.Length();
        var count = Math.Clamp((int) MathF.Ceiling(length / Every), 1, 8);
        for (var i = lights.Count; i < count; i++)
        {
            var made = Spawn(null, new MapCoordinates(from, xform.MapID));
            var fresh = _light.EnsureLight(made);
            _light.SetRadius(made, Radius, fresh);
            _light.SetCastShadows(made, false, fresh);
            lights.Add(made);
        }

        for (var i = 0; i < lights.Count; i++)
        {
            if (!_light.TryGetLight(lights[i], out var light))
                continue;

            // The last stands a little short of what stopped the beam, or the wall would swallow it.
            var along = MathF.Max(0f, MathF.Min(length - 0.35f, (i + 1f) / count * length));
            _light.SetEnabled(lights[i], i < count, light);
            _light.SetColor(lights[i], Color.InterpolateBetween(beam.Colour, Color.White, 0.25f), light);
            _light.SetEnergy(lights[i], i == count - 1 ? 3.2f : 2f, light);
            _transform.SetMapCoordinates(lights[i], new MapCoordinates(from + (length > 0f ? way / length * along : Vector2.Zero), xform.MapID));
        }
    }
}
