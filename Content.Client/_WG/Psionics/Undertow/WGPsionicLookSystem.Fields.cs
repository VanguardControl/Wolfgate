using System.Numerics;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Perception;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Content.Shared.CCVar;

namespace Content.Client._WG.Psionics.Undertow;

public sealed partial class WGPsionicLookSystem
{
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private IEyeManager _fieldEye = default!;

    private WGFieldSample? _sample;
    private TimeSpan _sampleUntil;

    internal WGFieldBand Band = WGFieldBand.All;
    internal NetEntity? Trace;
    internal bool Reduced => _cfg.GetCVar(CCVars.ReducedMotion);
    internal float Clock => (float)_timing.RealTime.TotalSeconds;
    private float _pulse = -10f;
    private float _glint = -10f;
    private int _pings;
    internal float Age => Clock - _pulse;
    internal float Glint => Clock - _glint;
    internal Color Signature => _player.LocalEntity is { } player && TryComp<WGPsionComponent>(player, out var psion)
        ? Color.InterpolateBetween(psion.Colour, Color.White, 0.14f) : Color.FromHex("#70F3D8");

    internal void Pulse()
    {
        if (!Looking || Age < 0.45f)
            return;
        _pulse = Clock;
        if (Band == WGFieldBand.All && ++_pings % 5 == 2)
            _glint = Clock + 0.6f;
    }

    internal string ContactName(WGFieldContact contact)
        => GetEntity(contact.Target) is { Valid: true } uid && TryComp(uid, out MetaDataComponent? meta)
            ? meta.EntityName : string.Empty;

    /// <summary>Reject a sample from another body, map or expired Look session.</summary>
    internal WGFieldSample? Sample
    {
        get
        {
            if (!Looking || !_cfg.GetCVar(WGPsionicsCVars.Enabled) || _sample == null
                || _timing.RealTime >= _sampleUntil || _player.LocalEntity is not { } owner
                || GetEntity(_sample.Owner) != owner || !TryComp(owner, out TransformComponent? xform)
                || xform.MapUid != GetEntity(_sample.Map))
                return null;

            return _sample;
        }
    }

    /// <summary>Use live transforms so a ship can turn under the marks.</summary>
    internal bool Locate(WGFieldContact contact, out Vector2 world, out Vector2 relative, bool filtered = true)
    {
        world = relative = default;
        if ((filtered && (contact.Bands & Band) == 0) || _player.LocalEntity is not { } user
            || GetEntity(contact.Target) is not { Valid: true } uid
            || !TryComp(uid, out TransformComponent? xform)
            || !xform.Anchored || xform.MapID != Transform(user).MapID)
            return false;

        world = _xform.GetWorldPosition(xform);
        relative = world - _xform.GetWorldPosition(Transform(user));
        return relative.LengthSquared() <= WGPerception.Radius * WGPerception.Radius;
    }

    internal static Color Tint(WGFieldBand band)
    {
        if ((band & WGFieldBand.Critical) != 0)
            return Color.FromHex("#FF687C");
        if ((band & WGFieldBand.Damage) != 0)
            return Color.FromHex("#FFCC65");
        if ((band & WGFieldBand.Heat) != 0)
            return Color.FromHex("#FF9868");
        if ((band & WGFieldBand.Magnetic) != 0)
            return Color.FromHex("#8FE5A1");
        return (band & WGFieldBand.Vibration) != 0 ? Color.FromHex("#C299FF") : Color.FromHex("#74C8FF");
    }

    private readonly WGLoadGlyph _loadGlyph = new();

    private void DrawFields(DrawingHandleWorld handle, Box2Rotated bounds, MapId map)
    {
        if (Sample is not { } sample || _player.LocalEntity is not { } user || Transform(user).MapID != map)
            return;

        var north = _fieldEye.WorldToScreen(Vector2.UnitY) - _fieldEye.WorldToScreen(Vector2.Zero);
        var up = north.LengthSquared() > .000001f ? -Vector2.Normalize(north) : Vector2.UnitY;
        var right = new Vector2(up.Y, -up.X);
        foreach (var mark in sample.Contacts)
        {
            if (!Locate(mark, out var point, out var relative))
                continue;
            var band = mark.Bands & (Band | WGFieldBand.Critical);
            var colour = Tint(band);
            var selected = Trace == mark.Target;
            var phase = Reduced ? 0.5f : Clock * 0.48f % 1f;
            handle.DrawCircle(point, .39f + phase * .21f, colour.WithAlpha((1f-phase)*.5f), false);
            handle.DrawCircle(point, .38f, colour.WithAlpha(.09f));
            handle.DrawCircle(point, .38f, colour.WithAlpha(.92f), false);
            if ((band & WGFieldBand.Critical) != 0)
                handle.DrawCircle(point, 0.29f, colour, false);
            if ((band & WGFieldBand.Power) != 0)
            {
                var blue = Tint(WGFieldBand.Power);
                handle.DrawCircle(point, 0.035f + 0.009f * mark.Strength, blue);
                _loadGlyph.Draw(handle, point, right * 0.27f, up * 0.27f, mark.Strength, blue, true);
            }
            var pin = point + up * .46f;
            handle.DrawCircle(pin, .14f, Color.FromHex("#151424"));
            handle.DrawCircle(pin, .135f, colour, false);
            WGFieldGlyph.Draw(handle, pin, new Vector2(.086f, -.086f), band, colour, right, up);
            if (selected && relative.LengthSquared() > .1f)
            {
                var normal = Vector2.Normalize(new Vector2(-relative.Y,relative.X));
                for (var sign = -1; sign <= 1; sign+=2)
                {
                    var prior = point-relative;
                    for(var i=1; i<=64; i++)
                    {
                        var f = i/64f;
                        var p = point-relative*(1-f)+sign*normal*.095f*MathF.Sin(f*MathF.PI)*MathF.Sin(f*30-(Reduced?0:Clock*3));
                        handle.DrawLine(prior,p,colour.WithAlpha(.8f));
                        prior=p;
                    }
                }
                handle.DrawCircle(point,.47f,Color.FromHex("#FFE2B0"),false);
            }
        }
    }
}

/// <summary>One bright edge per power step. Batch the lit and dim edges in at most two draws per contact.</summary>
internal sealed class WGLoadGlyph
{
    private const int Sides = WGFieldSignature.Steps;
    private static readonly Color Backing = Color.FromHex("#151424").WithAlpha(0.8f);
    private readonly Vector2[] _vertices = new Vector2[6 * Sides];
    private readonly Vector2[] _corners = new Vector2[Sides];

    public WGLoadGlyph()
    {
        for (var i = 0; i < Sides; i++)
        {
            var angle = (i + 1) * MathF.Tau / Sides;
            _corners[i] = new Vector2(MathF.Sin(angle), MathF.Cos(angle));
        }
    }

    /// <summary>Draws the six edges, on a dark backing where what is behind them may be as light as they are.</summary>
    public void Draw(DrawingHandleBase handle, Vector2 centre, Vector2 right, Vector2 up, byte strength, Color colour, bool backed = false)
    {
        if (backed)
        {
            Lay(centre, right, up, 0, 0.13f, 0.06f);
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _vertices, Backing);
        }

        Lay(centre, right, up, strength, 0.026f, 0.12f);
        var count = Math.Min(strength, WGFieldSignature.Steps) * 6;
        if (count > 0)
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _vertices.AsSpan(0, count), Color.InterpolateBetween(colour, Color.White, 0.52f));
        if (count < _vertices.Length)
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _vertices.AsSpan(count), colour.WithAlpha(backed ? 0.45f : 0.24f));
    }

    private void Lay(Vector2 centre, Vector2 right, Vector2 up, byte strength, float width, float gap)
    {
        var start = up;
        for (var i = 0; i < Sides; i++)
        {
            var end = up * _corners[i].Y + right * _corners[i].X;
            var inset = (end - start) * gap;
            var halfWidth = (end + start) * (i < strength ? 0.062f : width);
            var a = centre + start + inset;
            var b = centre + end - inset;
            var j = i * 6;
            _vertices[j] = _vertices[j + 3] = a + halfWidth;
            _vertices[j + 1] = a - halfWidth;
            _vertices[j + 2] = _vertices[j + 4] = b - halfWidth;
            _vertices[j + 5] = b + halfWidth;
            start = end;
        }
    }
}

/// <summary>Channel marks shared by the world and the plot.</summary>
internal static class WGFieldGlyph
{
    public static void Draw(DrawingHandleBase h, Vector2 p, Vector2 size, WGFieldBand b, Color color) =>
        Draw(h, p, size, b, color, Vector2.UnitX, Vector2.UnitY);

    public static void Draw(DrawingHandleBase h, Vector2 p, Vector2 size, WGFieldBand b, Color color, Vector2 xAxis, Vector2 yAxis)
    {
        Vector2 Point(float x, float y) => p + xAxis * (size.X * x) + yAxis * (size.Y * y);
        void Line(float x,float y,float u,float v) => h.DrawLine(Point(x,y), Point(u,v), color);
        if ((b & (WGFieldBand.Critical | WGFieldBand.Damage)) != 0)
        {
            Line(0,-1,-1,.85f); Line(0,-1,1,.85f); Line(-1,.85f,1,.85f); Line(0,-.45f,0,.15f); Line(0,.4f,0,.65f);
        }
        else if ((b & WGFieldBand.Heat) != 0)
        {
            Line(0,-1,-.8f,.25f); Line(-.8f,.25f,0,1); Line(0,1,.8f,.25f); Line(.8f,.25f,0,-1); Line(0,0,0,.6f);
        }
        else if ((b & WGFieldBand.Magnetic) != 0)
        {
            Line(-.7f,-.9f,-.7f,.5f); Line(.7f,-.9f,.7f,.5f); Line(-.7f,.5f,0,1); Line(0,1,.7f,.5f); Line(-.7f,-.4f,.7f,-.4f);
        }
        else if ((b & WGFieldBand.Vibration) != 0)
        {
            for (var i=-2;i<=2;i++) { var n=1-Math.Abs(i)*.33f; Line(i*.44f,-n,i*.44f,n); }
        }
        else
        {
            Line(.45f,-1,-.65f,.1f); Line(-.65f,.1f,.6f,-.1f); Line(.6f,-.1f,-.45f,1);
        }
    }
}
