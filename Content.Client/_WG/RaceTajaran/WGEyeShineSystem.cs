using System.Numerics;
using Content.Shared._WG.RaceTajaran;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Map;

namespace Content.Client._WG.RaceTajaran;

/// <summary>Draws the shine: two bright points over the eyes, for whoever stands close enough in front of them.</summary>
public sealed partial class WGEyeShineSystem : SharedWGEyeShineSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <summary>Seconds between looks at the light, which is as fast as a passing torch needs.</summary>
    private const float Interval = 0.2f;

    /// <summary>How far to look for lights, in tiles.</summary>
    private const float LightReach = 10f;

    /// <summary>The light that sets the eyes off, which a flashlight gives nearly to the end of its beam.</summary>
    private const float LightNeeded = 0.15f;

    /// <summary>How far to the side of the eyes the shine still shows, and half the width of a masked light's beam.</summary>
    private const double FacingDegrees = 70;
    private const double BeamDegrees = 45;

    private float _wait;

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        _wait -= frameTime;
        if (_wait > 0f)
            return;

        _wait = Interval;
        var viewer = _eye.CurrentEye.Position;
        var query = EntityQueryEnumerator<WGEyeShineComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var eyes, out var sprite))
        {
            Show((uid, eyes, sprite), ShinesFor((uid, eyes), viewer, uid == _player.LocalEntity));
        }
    }

    /// <summary>
    /// Whether the eyes shine for someone at a spot. A player sees their own from anywhere, so they know they show.
    /// </summary>
    public bool ShinesFor(Entity<WGEyeShineComponent> ent, MapCoordinates viewer, bool own = false)
    {
        if (!EyesOpenAndBare(ent))
            return false;

        if (!own)
        {
            var here = _transform.GetMapCoordinates(ent.Owner);
            if (here.MapId != viewer.MapId)
                return false;

            var towards = viewer.Position - here.Position;
            if (towards.Length() > ent.Comp.Range
                || !Within(_transform.GetWorldRotation(ent), towards, FacingDegrees))
                return false;
        }

        return LitByAnother(ent);
    }

    /// <summary>Whether a light the body doesn't carry itself falls on it.</summary>
    private bool LitByAnother(EntityUid uid)
    {
        var here = _transform.GetMapCoordinates(uid);
        foreach (var light in _lookup.GetEntitiesInRange<PointLightComponent>(here, LightReach, LookupFlags.All))
        {
            var comp = light.Comp;
            if (!comp.Enabled || comp.ContainerOccluded || comp.Radius <= 0f
                || light.Owner == uid || _transform.ContainsEntity(uid, light.Owner))
                continue;

            var (position, rotation) = _transform.GetWorldPositionRotation(light.Owner);
            var towards = here.Position - (position + rotation.RotateVec(comp.Offset));
            var share = 1f - towards.LengthSquared() / (comp.Radius * comp.Radius);
            if (share <= 0f || comp.Energy * share * share < LightNeeded
                || comp.LightMask != null && !Within(SharedPointLightSystem.GetMaskWorldRotation(comp, rotation), towards, BeamDegrees)
                || !_examine.InRangeUnOccluded(light.Owner, uid, comp.Radius))
                continue;

            return true;
        }

        return false;
    }

    /// <summary>Whether a direction lies within some degrees of where something faces. Right on top always does.</summary>
    private static bool Within(Angle facing, Vector2 towards, double degrees)
    {
        return towards.LengthSquared() < 0.01f
               || Math.Abs(Angle.ShortestDistance(facing, Angle.FromWorldVec(towards)).Degrees) <= degrees;
    }

    private void Show(Entity<WGEyeShineComponent, SpriteComponent> ent, bool on)
    {
        var sprite = new Entity<SpriteComponent?>(ent, ent.Comp2);

        // The eyes may be gone, or hidden by a helmet or a custom body.
        on &= _sprite.TryGetLayer(sprite, HumanoidVisualLayers.Eyes, out var lids, false) && lids.Visible;
        if (!_sprite.LayerMapTryGet(sprite, WGEyeShineLayers.Shine, out var layer, false))
        {
            if (!on)
                return;

            layer = _sprite.AddLayer(sprite,
                new PrototypeLayerData { RsiPath = "Mobs/Customization/eyes.rsi", State = "eyes", Shader = "unshaded" },
                null);
            _sprite.LayerMapSet(sprite, WGEyeShineLayers.Shine, layer);
        }

        _sprite.LayerSetColor(sprite, layer, ent.Comp1.Color);
        _sprite.LayerSetVisible(sprite, layer, on);
    }

    private enum WGEyeShineLayers : byte
    {
        Shine,
    }
}