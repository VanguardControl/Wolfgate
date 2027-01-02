using System.Numerics;
using Content.Shared._FarHorizons.StarSystem;
using Content.Shared._FarHorizons.StarSystem.Helpers;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;
using Robust.Client.Graphics;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cathedral.World;

/// <summary>Feeds the Shard's planet shader from the clock and what the server sends.</summary>
public sealed partial class WGCathedralOrbitSystem : EntitySystem
{
    /// <summary>The shader this feeds, and how many times a body's own radius it draws it.</summary>
    public const string Shader = "WGCathedralWorld";
    public const float Size = 5f;

    /// <summary>How far from its middle its steeple and its ring reach, in radii. The shader draws nothing past that.</summary>
    private const float Reach = 2.5f;

    /// <summary>Seconds its lights take to turn, and a chapel's lamp to change.</summary>
    private const float AlarmFade = 4f, ChapelFade = 2f;

    [Dependency] private IGameTiming _timing = default!;

    /// <summary>What is on the disc now, on its way to what the server says.</summary>
    private readonly Dictionary<EntityUid, Shown> _shown = new();
    private readonly Shown _plain = new();

    private sealed class Shown
    {
        public readonly float[] Chapels = { 1f, 1f, 1f, 1f, 1f, 1f };
        public float Alarm;
        public float Villages = 1f;
        public float Lamps = 15f;
    }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralOrbitComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnShutdown(Entity<WGCathedralOrbitComponent> ent, ref ComponentShutdown args)
    {
        _shown.Remove(ent);
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var query = AllEntityQuery<WGCathedralOrbitComponent>();
        while (query.MoveNext(out var uid, out var sky))
        {
            // Seen for the first time, it is as it is.
            var step = frameTime;
            if (!_shown.TryGetValue(uid, out var shown))
            {
                _shown[uid] = shown = new Shown();
                step = float.PositiveInfinity;
            }

            shown.Alarm = Toward(shown.Alarm, sky.Alarm ? 1f : 0f, step / AlarmFade);
            shown.Villages = Toward(shown.Villages, sky.LampsOut ? 0f : 1f, step / AlarmFade);
            shown.Lamps = Toward(shown.Lamps, sky.Lamps, step * 4f);
            for (var road = 0; road < shown.Chapels.Length; road++)
            {
                var to = road < sky.Chapels.Count && road < sky.Parts.Count ? WGCathedralOrbit.Lamp(sky.Chapels[road], sky.Parts[road]) : 1f;
                shown.Chapels[road] = Toward(shown.Chapels[road], to, step / ChapelFade);
            }
        }
    }

    /// <summary>Draws the Shard in a map's sky, from however far off it is seen. False for any other planet, which is drawn as ever.</summary>
    public bool DrawSky(in OverlayDrawArgs args, Planet planet, ShaderInstance shader)
    {
        if (planet.Shader != Shader)
            return false;

        // Before it has come and after it has gone there is nothing of it to draw.
        if (CompOrNull<StarSystemMapComponent>(args.MapUid)?.StarSystem is not { } system || !TryComp<WGCathedralOrbitComponent>(args.MapUid, out var sky)
            || WGCathedralOrbit.Pose(_timing.CurTime, sky.Rose, sky.Goes).Tip <= 0f)
            return true;

        var view = args.WorldBounds.Box;
        var eye = args.Viewport.Eye?.Position.Position ?? args.WorldAABB.Center;
        var (at, radius) = WGCathedralOrbit.Seen(planet.Position - eye, view.Size / 2f, args.Viewport.Eye?.Rotation ?? Angle.Zero, planet.Radius * Size);
        var box = Box2.CenteredAround(eye + at, new Vector2(radius * Reach * 2f));
        if (!box.Intersects(args.WorldAABB))
            return true;

        // The shader places the body in its own units: it gets a frame round the body, with no parallax.
        Feed(planet, system.Star, shader, view.Width / args.Viewport.Size.X / radius);
        shader.SetParameter("planetPos", Vector2.Zero);
        shader.SetParameter("planetRadius", 1f);
        shader.SetParameter("planetaryRadiusFactor", 1f);
        shader.SetParameter("parallaxCenter", Vector2.Zero);
        shader.SetParameter("viewportMin", new Vector2(-Reach));
        shader.SetParameter("viewportSize", new Vector2(Reach * 2f));
        args.WorldHandle.UseShader(shader);
        args.WorldHandle.DrawRect(box, Color.White);
        return true;
    }

    /// <summary>Sets the Shard's shader parameters before a disc is drawn. Does nothing for other planets. Pixel is in radii of the disc.</summary>
    public void Feed(Planet planet, Star star, ShaderInstance shader, float pixel, Vector2? toStar = null, bool still = false)
    {
        if (planet.Shader != Shader)
            return;

        var now = _timing.CurTime;
        var shown = _plain;
        var left = 1f;
        var pose = WGCathedralOrbit.Pose(now, null, null);
        if (TryGetSky(planet.Position, out var sky))
        {
            shown = _shown.GetValueOrDefault(sky.Owner, _plain);
            left = WGCathedralClock.Left(now, sky.Comp.Since, sky.Comp.Until);
            if (!sky.Comp.Burns)
                left = 1f - left;
            pose = WGCathedralOrbit.Pose(now, sky.Comp.Rose, sky.Comp.Goes);
        }

        var breath = WGCathedralBreath.At(now);
        var held = still ? 1f : pose.Still;
        var open = (1f - held) * WGCathedralBreath.Open(breath);
        // Shut, they meet, and nothing is seen of the break.
        var up = 0.108f * open;
        var down = -0.037f * open;
        shader.SetParameter("wgPixel", pixel);
        shader.SetParameter("wgTime", (float) now.TotalSeconds);
        shader.SetParameter("wgBreath", (float) breath);
        shader.SetParameter("wgStill", held);
        shader.SetParameter("wgOpen", open);
        shader.SetParameter("wgUp", up);
        shader.SetParameter("wgDown", down);
        shader.SetParameter("wgMiddle", (up + down) / 2f);

        // The shadow keeps to the star's own bearing, so that turning a plot moves the light and not the ground.
        var turn = WGCathedralOrbit.Turn(now, WGCathedralOrbit.OnBody(WGCathedralOrbit.Sun(star.Position - planet.Position)));
        var sun = WGCathedralOrbit.Sun(toStar ?? star.Position - planet.Position);
        var body = WGCathedralOrbit.OnBody(sun);
        shader.SetParameter("wgTurn", turn);
        shader.SetParameter("wgSunView", sun);
        shader.SetParameter("wgSunBody", body);
        shader.SetParameter("wgSunGround", WGCathedralOrbit.OnGround(body, turn));

        // Its star lends it a hue, and no more: a dim one would leave the world black.
        var bright = MathF.Max(0.01f, MathF.Max(star.Color.R, MathF.Max(star.Color.G, star.Color.B)));
        var hue = Vector3.Lerp(Vector3.One, new Vector3(star.Color.R, star.Color.G, star.Color.B) / bright, 0.5f);
        shader.SetParameter("wgSun", new Vector3(1.18f, 1.10f, 1f) * hue);
        shader.SetParameter("wgHot", Vector3.Lerp(new Vector3(1f, 0.90f, 0.74f), new Vector3(1.25f, 0.13f, 0.07f), shown.Alarm));
        shader.SetParameter("wgAmber", Vector3.Lerp(new Vector3(1f, 0.55f, 0.22f), new Vector3(1.2f, 0.12f, 0.06f), shown.Alarm));
        shader.SetParameter("wgFlame", Vector3.Lerp(new Vector3(1f, 0.60f, 0.27f), new Vector3(1.2f, 0.14f, 0.07f), shown.Alarm));
        shader.SetParameter("wgVillages", shown.Villages);
        shader.SetParameter("wgChapelsA", new Vector3(shown.Chapels[0], shown.Chapels[1], shown.Chapels[2]));
        shader.SetParameter("wgChapelsB", new Vector3(shown.Chapels[3], shown.Chapels[4], shown.Chapels[5]));
        shader.SetParameter("wgPews", shown.Lamps / 60f);
        shader.SetParameter("wgLeft", left);
        shader.SetParameter("wgTip", pose.Tip);
        shader.SetParameter("wgDrop", pose.Drop);
        shader.SetParameter("wgLaid", pose.Laid);
        shader.SetParameter("wgRing", pose.Ring);
    }

    /// <summary>The state of the disc that hangs at a place, in whichever map's sky it does.</summary>
    private bool TryGetSky(Vector2 at, out Entity<WGCathedralOrbitComponent> found)
    {
        var query = AllEntityQuery<WGCathedralOrbitComponent>();
        while (query.MoveNext(out var uid, out var sky))
        {
            if ((sky.At - at).LengthSquared() > 1f)
                continue;

            found = (uid, sky);
            return true;
        }

        found = default;
        return false;
    }

    private static float Toward(float from, float to, float step)
    {
        return from < to ? MathF.Min(to, from + step) : MathF.Max(to, from - step);
    }
}
