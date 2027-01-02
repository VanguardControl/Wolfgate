using System.Numerics;
using Content.Client._WG.Psionics.Undertow;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared._WG.Psionics.Anomaly;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Progression;

/// <summary>One shrine as it is to whoever is looking at it.</summary>
public sealed class WGShrineView
{
    /// <summary>How far it has come into view, 0 to 1.</summary>
    public float Shown;

    /// <summary>How rough the sea is, 1 down to a mirror at 0.</summary>
    public float Rough = 1f;

    /// <summary>How brightly each lantern burns.</summary>
    public readonly float[] Lit = new float[WGPsionicRanks.Max];

    /// <summary>Which of the frames it shows: its tilt, and how high it rides.</summary>
    public int Tilt = WGPsionicShrineViewSystem.Tilts / 2;
    public int Rise = WGPsionicShrineViewSystem.Rises / 2;

    public required ShaderInstance Water;

    /// <summary>How far off the middle of the anomaly is, in tiles.</summary>
    public float AnomalyAway = float.MaxValue;

    /// <summary>How much of its shadow the water shows, 0 to 1.</summary>
    public float Shade => Math.Clamp((ShadowFrom - AnomalyAway) / (ShadowFrom - ShadowBy), 0f, 1f);

    /// <summary>It starts to show from this far off, and shows all it will from this near, before any of it is under the water.</summary>
    private const float ShadowFrom = 30f;
    private const float ShadowBy = 24f;

    /// <summary>What the lanterns throw on whoever stands there. It is this client's own, so nobody else is lit by it.</summary>
    public EntityUid Glow;
}

/// <summary>
/// The shrines, seen with Sense only: each rides a sea of its own that is calmer the further the Esper has come, with
/// six lanterns on it and as many lit as their power level. The next one flickers when a trial is waiting. When the
/// anomaly goes by underneath, its shadow shows through the water and the sea is not quite so calm.
/// </summary>
public sealed partial class WGPsionicShrineViewSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGPsionicLookSystem _look = default!;

    private static readonly ProtoId<ShaderPrototype> Water = "WGPsionicShrineWater";

    /// <summary>The frames each half of a shrine is drawn in, by Tools/_WG/Psionics/gen_shrine_afloat.py.</summary>
    public const int Tilts = 7;
    public const int Rises = 5;
    private const float TiltStep = 1.5f;

    private const float FadeSeconds = 0.9f;
    private const float SettleSeconds = 2.5f;
    private const float KindleSeconds = 1.2f;

    /// <summary>How far from the middle a lantern rides, in tiles, and how much the slant of the view flattens that.</summary>
    private const float SeatReach = 2.45f;
    public const float Slant = 0.62f;

    /// <summary>How rough the sea gets as the anomaly goes by underneath, however calm it was, and how near it comes for that, in tiles.</summary>
    private const float Stirred = 0.38f;
    private const float StirFrom = 20f;
    private const float StirBy = 6f;

    private const float GlowRadius = 6.5f;
    private static readonly Color GlowWhite = Color.FromHex("#E4EEF2");

    private static readonly string[] Halves = { "back", "front" };
    private static readonly float[] Seas = { 1f, 1f, 0.8f, 0.62f, 0.42f, 0.2f, 0f };

    /// <summary>Sixths of a turn: from the front to the back, left and right in turn.</summary>
    private static readonly int[] Turns = { 2, 1, 3, 0, 4, 5 };

    private readonly Dictionary<EntityUid, WGShrineView> _views = new();
    private WGPsionicShrineOverlay _overlay = default!;
    private bool _still;

    public IReadOnlyDictionary<EntityUid, WGShrineView> Views => _views;

    /// <summary>The anomaly while it is near a shrine in sight: it is drawn under the water, not over it.</summary>
    public EntityUid? Anomaly { get; private set; }

    /// <summary>The sea's own clock, which stands still with reduced motion.</summary>
    public float Clock => _still ? 0f : (float) (_timing.RealTime.TotalSeconds % 3600);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicShrineComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGPsionicShrineComponent, ComponentShutdown>(OnShutdown);
        Subs.CVar(_cfg, CCVars.ReducedMotion, still => _still = still, true);
        _overlay = new WGPsionicShrineOverlay(this);
        _overlays.AddOverlay(_overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
        foreach (var view in _views.Values)
        {
            Forget(view);
        }

        _views.Clear();
    }

    private void OnStartup(Entity<WGPsionicShrineComponent> ent, ref ComponentStartup args)
    {
        var glow = SpawnAttachedTo(null, new EntityCoordinates(ent, Vector2.Zero));
        var light = _light.EnsureLight(glow);
        _light.SetRadius(glow, GlowRadius, light);
        _light.SetCastShadows(glow, false, light);
        _light.SetEnabled(glow, false, light);
        _views[ent] = new WGShrineView { Water = _proto.Index(Water).InstanceUnique(), Glow = glow };
        foreach (var half in Halves)
        {
            _sprite.LayerSetAutoAnimated(ent.Owner, half, false);
        }
    }

    private void OnShutdown(Entity<WGPsionicShrineComponent> ent, ref ComponentShutdown args)
    {
        if (_views.Remove(ent, out var view))
            Forget(view);
    }

    private void Forget(WGShrineView view)
    {
        view.Water.Dispose();
        QueueDel(view.Glow);
    }

    /// <summary>Where a lantern rides, in tiles from the shrine across the screen, y up. The shader has the same places.</summary>
    public static Vector2 Seat(int lantern)
    {
        var angle = Turns[lantern] * MathF.Tau / 6f;
        return new Vector2(MathF.Cos(angle), -MathF.Sin(angle) * Slant) * SeatReach;
    }

    /// <summary>How high a lantern rides now, in whole game pixels.</summary>
    public int Bob(int lantern, WGShrineView view)
    {
        return (int) MathF.Round(Ride(view, 0.4f) * 1.6f * MathF.Sin(Clock * 1.7f + lantern * 2.1f));
    }

    /// <summary>How hard the sea rocks what floats on it. It never quite stops, however calm it is.</summary>
    private static float Ride(WGShrineView view, float least)
    {
        return MathHelper.Lerp(least, 1f, view.Rough);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        FindAnomaly();
        if (_views.Count == 0)
            return;

        frameTime = Math.Min(frameTime, 0.1f);
        var psion = CompOrNull<WGPsionComponent>(_player.LocalEntity);
        var seen = _look.Looking && psion != null;
        var level = Math.Clamp(psion?.Rank ?? 0, 0, WGPsionicRanks.Max);
        var waiting = psion != null && (psion.TrialReady
            || level >= WGPsionicRanks.PrimaryRank && psion.Primary == null
            || level >= WGPsionicRanks.SecondaryRank && psion.Secondary == null);
        var time = Clock;
        foreach (var (uid, view) in _views)
        {
            var hidden = view.Shown <= 0f;
            view.Shown = Math.Clamp(view.Shown + (seen ? frameTime : -frameTime) / FadeSeconds, 0f, 1f);
            if (hidden)
            {
                // It is as it should be from the start, and only changes while somebody watches.
                view.Rough = Seas[level];
                for (var i = 0; i < view.Lit.Length; i++)
                {
                    view.Lit[i] = i < level ? 1f : 0f;
                }
            }

            var sea = Math.Max(Seas[level], Stirred * Math.Clamp((StirFrom - view.AnomalyAway) / (StirFrom - StirBy), 0f, 1f));
            view.Rough += (sea - view.Rough) * Math.Min(1f, frameTime / SettleSeconds * 2f);
            for (var i = 0; i < view.Lit.Length; i++)
            {
                var target = i < level ? 1f : i == level && waiting ? 0.35f + 0.3f * MathF.Sin(time * 2.2f) : 0f;
                view.Lit[i] += Math.Clamp(target - view.Lit[i], -frameTime / KindleSeconds, frameTime / KindleSeconds);
            }

            _sprite.SetVisible(uid, view.Shown > 0f);
            Glow(view, psion?.Colour ?? WGPsionics.FieldBlue);
            if (view.Shown <= 0f)
                continue;

            _sprite.SetColor(uid, Color.White.WithAlpha(view.Shown * view.Shown));
            var roll = Ride(view, 0.2f) * (3.2f * MathF.Sin(time * 1.15f) + 1.6f * MathF.Sin(time * 1.9f + 1.3f));
            var rise = Ride(view, 0.45f) * (1.5f * MathF.Sin(time * 1.45f + 0.6f) + 0.6f * MathF.Sin(time * 2.3f));
            var tilt = Math.Clamp((int) MathF.Round(roll / TiltStep) + Tilts / 2, 0, Tilts - 1);
            var high = Math.Clamp((int) MathF.Round(rise) + Rises / 2, 0, Rises - 1);
            if (tilt == view.Tilt && high == view.Rise && !hidden)
                continue;

            view.Tilt = tilt;
            view.Rise = high;
            foreach (var half in Halves)
            {
                _sprite.LayerSetAnimationTime(uid, half, high * Tilts + tilt + 0.5f);
            }
        }
    }

    /// <summary>Works out how near the anomaly is to each shrine in sight, and who draws it.</summary>
    private void FindAnomaly()
    {
        EntityUid? found = null;
        foreach (var view in _views.Values)
        {
            view.AnomalyAway = float.MaxValue;
        }

        var anomalies = EntityQueryEnumerator<WGFieldAnomalyComponent, TransformComponent>();
        while (_views.Count > 0 && anomalies.MoveNext(out var uid, out _, out var xform))
        {
            foreach (var (shrine, view) in _views)
            {
                if (view.Shown <= 0f || Transform(shrine).MapID != xform.MapID)
                    continue;

                view.AnomalyAway = Math.Min(view.AnomalyAway, (_transform.GetWorldPosition(shrine) - _transform.GetWorldPosition(xform)).Length());
                if (view.Shade > 0f)
                    found = uid;
            }
        }

        if (found == Anomaly)
            return;

        if (Anomaly is { } before && Exists(before))
            _sprite.SetVisible(before, true);
        if (found is { } now)
            _sprite.SetVisible(now, false);
        Anomaly = found;
    }

    /// <summary>Where the anomaly is from a shrine and the way it is going, in tiles across the screen, y down.</summary>
    public Vector4 Under(EntityUid shrine, Angle eye)
    {
        if (Anomaly is not { } anomaly)
            return new Vector4(0f, 0f, 1f, 0f);

        // Its sprite faces south at no rotation.
        var (at, facing) = _transform.GetWorldPositionRotation(anomaly);
        var from = eye.RotateVec(at - _transform.GetWorldPosition(shrine));
        var way = eye.RotateVec((facing - Angle.FromDegrees(90)).ToVec());
        return new Vector4(from.X, -from.Y, way.X, -way.Y);
    }

    /// <summary>The light of the lanterns that burn, and a little of the shrine's own.</summary>
    private void Glow(WGShrineView view, Color own)
    {
        if (!_light.TryGetLight(view.Glow, out var light))
            return;

        _light.SetEnabled(view.Glow, view.Shown > 0f, light);
        if (view.Shown <= 0f)
            return;

        var burning = 0f;
        foreach (var lit in view.Lit)
        {
            burning += Math.Clamp(lit, 0f, 1f);
        }

        _light.SetColor(view.Glow, Color.InterpolateBetween(GlowWhite, own, 0.35f), light);
        _light.SetEnergy(view.Glow, view.Shown * (0.8f + 0.12f * burning), light);
    }

    /// <summary>Draws the shrines in sight again for an Esper with their eyes shut, over the dark that covers the room.</summary>
    public void DrawInMind(DrawingHandleWorld handle, IEye eye, MapId map, in Box2Rotated bounds, float strength)
    {
        _overlay.DrawAll(handle, map, bounds, eye.Rotation, strength);
        foreach (var (uid, view) in _views)
        {
            if (view.Shown <= 0f || !TryComp(uid, out SpriteComponent? sprite) || Transform(uid).MapID != map)
                continue;

            var (at, facing) = _transform.GetWorldPositionRotation(uid);
            _sprite.SetColor((uid, sprite), sprite.Color.WithAlpha(view.Shown * view.Shown * strength));
            _sprite.RenderSprite((uid, sprite), handle, eye.Rotation, facing, at);
        }

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
    }

    /// <summary>Everyone the water bears up, and how much each of them stirs it: the way they stand and the way they walk.</summary>
    public void Standing(EntityUid shrine, Angle eye, Vector2[] feet, float[] stir)
    {
        Array.Clear(stir);
        var found = 0;
        var middle = _transform.GetWorldPosition(shrine);
        var map = Transform(shrine).MapID;
        var afloat = EntityQueryEnumerator<WGPsionicAfloatComponent, TransformComponent, PhysicsComponent>();
        while (found < feet.Length && afloat.MoveNext(out _, out var xform, out var body))
        {
            if (xform.MapID != map)
                continue;

            var away = eye.RotateVec(_transform.GetWorldPosition(xform) - middle);
            if (away.LengthSquared() > 49f)
                continue;

            // The feet, not the middle of the body.
            away.Y -= 0.42f;
            feet[found] = new Vector2(away.X, -away.Y / Slant);
            stir[found++] = 0.45f + Math.Min(0.6f, body.LinearVelocity.Length() * 0.2f);
        }
    }
}
