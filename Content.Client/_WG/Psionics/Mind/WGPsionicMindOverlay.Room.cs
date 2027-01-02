using System.Numerics;
using Content.Client._WG.Psionics.Undertow;
using Content.Shared._WG.Psionics.Echo;
using Content.Shared._WG.Psionics.Perception;
using Content.Shared._WG.Psionics.Undertow;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Graphics;
using Robust.Shared.Map;

namespace Content.Client._WG.Psionics.Mind;

public sealed partial class WGPsionicMindOverlay
{
    private int _shapes;
    private float _shapeFade;

    /// <summary>Lays the shape of everything felt over the room: what Sense found, and whoever the eyes had already seen.</summary>
    private void DrawFelt(DrawingHandleWorld handle, IEye eye, MapId map, float pixel, float room)
    {
        _shapes = 0;
        _shapeFade = WGMindState.Ease((room - 0.2f) / 0.4f);
        if (_look.Sample is { } sample)
        {
            foreach (var mark in sample.Contacts)
            {
                if (!_look.Locate(mark, out _, out _, false)
                    || _entMan.GetEntity(mark.Target) is not { Valid: true } uid
                    || !_entMan.TryGetComponent(uid, out SpriteComponent? sprite)
                    || !sprite.Visible)
                    continue;

                var strength = _system.Ringing(uid, mark.Bands) * room;
                var tone = (mark.Bands & WGFieldBand.Heat) != 0 ? Warm : Outside;
                Shape(handle, eye, (uid, sprite), tone, strength, 62f, false);
            }
        }

        foreach (var (uid, sprite, beat) in _system.People)
        {
            Shape(handle, eye, (uid, sprite), Life, beat * room, 84f, true);
        }

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
    }

    private void Shape(DrawingHandleWorld handle, IEye eye, Entity<SpriteComponent> sprite, Color tone, float strength, float ground, bool seen)
    {
        // A shader of its own for each, as they are all drawn together at the end.
        if (_shapes >= _felt.Count)
            _felt.Add(new[] { new SpriteComponent.PostShaderEntry("wg-mind-felt", _proto.Index(FeltShader).InstanceUnique()) });

        var entry = _felt[_shapes++];
        var shader = entry[0].Shader;
        shader.SetParameter("SCREEN_TEXTURE", ScreenTexture!);
        shader.SetParameter("tone", new Vector3(tone.R, tone.G, tone.B));
        shader.SetParameter("strength", strength);
        shader.SetParameter("ground", ground);
        shader.SetParameter("seen", seen);
        shader.SetParameter("fade", _shapeFade);
        var (at, facing) = _transform.GetWorldPositionRotation(sprite.Owner);
        _sprite.RenderSprite(sprite, handle, eye.Rotation, facing, at, entry);
    }

    /// <summary>What has no shape: other Espers, the minds Read finds through walls, and where something loud happened.</summary>
    private void DrawLights(MapId map, Matrix3x2 toMind, float room)
    {
        foreach (var spot in _system.Spots)
        {
            if (spot.Kind == WGMindSpotKind.Contact && spot.Strength > 0 &&
                _system.Hot is { } focus && focus.Same(spot))
            {
                // A small, steady reading below the shape, outside its silhouette.
                for (var i = 0; i < WGFieldSignature.Steps; i++)
                {
                    var x = spot.At.X + (i - (WGFieldSignature.Steps - 1) * 0.5f) * 4f;
                    _brush.Faint(x - 1f, spot.At.Y + 17f, _outside, room * (i < spot.Strength ? 1f : 0.28f), 2);
                }
            }

            if (spot.Kind is not (WGMindSpotKind.Esper or WGMindSpotKind.Mind))
                continue;

            var hot = _system.Hot is { } over && over.Same(spot) ? 1.3f : 1f;
            var beat = _calm ? 0.8f : 0.7f + 0.3f * MathF.Pow(0.5f + 0.5f * MathF.Sin(_time * spot.Beat * 3.1f), 5f);
            Faceless(spot.At, WGMindBrush.Ink(spot.Colour), beat * room * hot * (_system.Hears(WGMindListen.People) ? 1f : 0.35f), spot.Hollow);
            if (spot.Marked)
                Ring(spot.At, 21f, 21f, 30, _calm ? 0f : _time * 0.4f, _white, 0.7f * room, 5);
        }

        foreach (var (ripple, age) in _system.Echoes(map))
        {
            var at = Vector2.Transform(ripple.Position, toMind);
            var fade = Math.Clamp(1f - age / 120f, 0f, 1f) * room;
            if (ripple.Kind == WGUndertowRippleKind.Death)
            {
                // Somebody's outline, standing where they fell.
                for (var y = -17; y <= 14; y++)
                {
                    var wide = y < -8 ? MathF.Sqrt(Math.Max(0f, 25f - (y + 12.5f) * (y + 12.5f))) : 6.5f - Math.Abs(y - 1f) * 0.17f;
                    _brush.Dot(at.X - wide, at.Y + y, _white, 0.42f * fade);
                    _brush.Dot(at.X + wide, at.Y + y, _white, 0.42f * fade);
                }

                continue;
            }

            var size = (ripple.Kind == WGUndertowRippleKind.Blast ? 54f : 22f) * (0.6f + Math.Clamp(ripple.Strength, 0f, 3f) * 0.4f);
            for (var ring = 0; ring < 3; ring++)
            {
                var spread = _calm ? ring / 3f : (_time * 0.11f + ring / 3f) % 1f;
                Ring(at, size * (0.3f + spread), size * (0.3f + spread), 26, ring, _outside, (1f - spread) * 0.6f * fade);
            }
        }

        if (_look.Trace is { } traced && _entMan.GetEntity(traced) is { Valid: true } target && _entMan.TryGetComponent(target, out TransformComponent? xform) && xform.MapID == map)
            Thread(Vector2.Transform(_transform.GetWorldPosition(xform), toMind), _outside, 0.7f * room, 0);
    }

    /// <summary>A light with no face on it, in dots that thin out from the middle.</summary>
    private void Faceless(Vector2 at, Color colour, float strength, bool hollow)
    {
        const int reach = 19;
        var middle = new Vector2(MathF.Floor(at.X), MathF.Floor(at.Y));
        for (var y = -reach; y <= reach; y++)
        {
            for (var x = -reach / 2 - 3; x <= reach / 2 + 3; x++)
            {
                var far = MathF.Sqrt(x * x * 2.3f + y * y) / reach;
                if (far >= 1f || hollow && far < 0.5f)
                    continue;

                var light = (1f - far) * (1f - far) * strength * (hollow ? 3f : 1.5f);
                if (light < Grain((int) middle.X + x, (int) middle.Y + y))
                    continue;

                _brush.Dot(middle.X + x, middle.Y + y, far < 0.2f ? _white : colour, Math.Min(0.95f, 0.35f + light));
            }
        }
    }

    /// <summary>An ordered grain between 0 and 1, so soft light can be made of whole pixels.</summary>
    private static float Grain(int x, int y)
    {
        static float Half(int x, int y)
        {
            var value = x * 0.5f + y * y * 0.75f;
            return value - MathF.Floor(value);
        }

        return Half(x >> 1, y >> 1) * 0.25f + Half(x, y);
    }
}
