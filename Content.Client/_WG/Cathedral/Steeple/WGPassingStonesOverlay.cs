using System.Numerics;
using System.Text;
using Content.Client._WG.Cathedral.Feasts;
using Content.Client._WG.Cathedral.Procession;
using Content.Client._WG.Cathedral.Sight;
using Content.Client.Stylesheets;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Cathedral.Steeple;

/// <summary>The headstones as they are seen from the berths: up past the glass while the world opens, and down again as it closes. One of them comes close.</summary>
public sealed partial class WGPassingStonesOverlay : Overlay
{
    /// <summary>The floor of the steeple that has glass all round.</summary>
    private const int Berths = 3;

    /// <summary>Seconds into the breath at which the first of a file goes up past it and the first comes down, between one and the next, and that each is seen.</summary>
    private const double Up = 6, Down = 41, Between = 2.2, Seen = 7;

    /// <summary>The same for the one that comes close.</summary>
    private const double CloseUp = 14, CloseDown = 49, CloseSeen = 9;

    /// <summary>How many there are in a file, and seconds that each file is behind the last.</summary>
    private const int Stones = 9;
    private const double Behind = 0.35;

    /// <summary>Tiles that they go up the screen to either side of where they pass.</summary>
    private const float Rise = 2.8f, CloseRise = 3.4f;

    /// <summary>Tiles outside the wall that they pass, the nearest and the furthest of them, and the close one.</summary>
    private const float Nearest = 1.3f, Furthest = 3f, Close = 1.6f;

    /// <summary>Tiles that there is glass to either side of the middle of a wall.</summary>
    private const float Glass = 4.2f;

    private const int Kinds = 5, Broad = 5;
    private const float CloseSize = 2.1f;

    /// <summary>In pixels of its picture: the face of the broad kind that is written on, where the name goes, and how wide and how high it may be.</summary>
    private static readonly UIBox2 Face = new(10f, 14f, 21f, 24f);
    private const float NameAt = 19f, NameWide = 12f, NameHigh = 4.4f, NamesHigh = 3.4f;

    private static readonly ResPath Pictures = new("/Textures/_WG/Cathedral/Land/headstone.rsi");
    private static readonly SpriteSpecifier.Rsi Lantern = new(new ResPath("/Textures/_WG/Cathedral/Sung/sky_lantern.rsi"), "lit");
    private static readonly ProtoId<ShaderPrototype> Unshaded = "unshaded";

    /// <summary>The backs of the others, the plain face of the close one, what is cut into it, and what is written on a lantern.</summary>
    private static readonly Color Back = Color.FromHex("#cbc8d2"), Plain = Color.FromHex("#9d97a8"), Cut = Color.FromHex("#2b2733"), Ink = Color.FromHex("#5a2c08"),
        Lit = Color.FromHex("#f4f2ff");

    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceCache _resources = default!;

    private readonly Font _font;
    private readonly Texture[] _stones = new Texture[Kinds];
    private ShaderInstance? _unshaded;

    /// <summary>Which of the close ones went by last, and where. Whoever walks on doesn't take it with them.</summary>
    private long _last = -1;
    private Vector2 _where;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

    public WGPassingStonesOverlay()
    {
        IoCManager.InjectDependencies(this);
        _font = _resources.NotoStack(variation: "Bold", size: 14);
        // Over the sea.
        ZIndex = 6;
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _player.LocalEntity is { } me && _entities.TryGetComponent<WGCathedralPlaceComponent>(me, out var place)
               && place is { Place: WGCathedralPlace.Steeple, Index: Berths } && _entities.GetComponent<TransformComponent>(me).MapUid == args.MapUid;
    }

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye || !_entities.TryGetComponent<WGCathedralLayerComponent>(args.MapUid, out var layer))
            return;

        // They stay in their graves where her hymn is sung and while nobody washes the dead. On the evening when every grave is open they are up already.
        var there = 1f - _entities.System<WGCathedralHymnSystem>().Amount;
        var feast = _entities.System<WGCathedralFeastSystem>().On;
        if (there <= 0f || !layer.Keeps(WGCathedralChapelKind.CharnelHouse) || feast?.StonesUp == true)
            return;

        var handle = args.WorldHandle;
        // By the light of the sky, and not by the deck's candles.
        _unshaded ??= _prototypes.Index(Unshaded).Instance();
        handle.UseShader(_unshaded);
        var sung = _entities.System<WGCathedralSightSystem>().Amount;
        var still = _config.GetCVar(CCVars.ReducedMotion);
        var up = (-eye.Rotation).RotateVec(Vector2.UnitY);
        var middle = layer.Centre + WGSteepleSightSystem.Middle;
        var t = WGCathedralBreath.At(_timing.CurTime);
        for (var file = 0; file < layer.Bearings.Count; file++)
        for (var i = 0; i < Stones; i++)
        {
            // The last to go up is the first to come down.
            if (Height(t - file * Behind, Up + i * Between, Down + (Stones - 1 - i) * Between, Seen) is not { } height)
                continue;

            var (a, b) = (WGCathedralSight.Share(file * 7 + 1, i), WGCathedralSight.Share(i, file * 5 + 2));
            var at = Outside(new Angle(layer.Bearings[file]).ToVec(), MathHelper.Lerp(Nearest, Furthest, a), (b - 0.5f) * 1.6f, up, Rise);
            var frame = Frame(middle + at + up * Rise * Go(height, still), eye.Rotation);
            Stone(handle, frame, (int) (a * 37f) % Kinds, still ? 1f : 0.85f + 0.35f * height, there * Shows(height), sung, Back);
        }

        if (Height(t, CloseUp, CloseDown, CloseSeen) is { } near)
        {
            var which = WGCathedralBreath.Count(_timing.CurTime) * 2 + (t > CloseDown ? 1 : 0);
            if (which != _last)
                (_last, _where) = (which, Outside(eye.Position.Position - middle, Close, 0f, up, CloseRise));

            var size = CloseSize * (still ? 1f : 0.95f + 0.1f * near);
            var closest = Frame(middle + _where + up * CloseRise * Go(near, still), eye.Rotation);
            Stone(handle, closest, Broad - 1, size, there * Shows(near), sung, Color.White);
            Name(handle, closest, size, there * Shows(near), sung, feast?.NamesLit == true);
        }

        handle.UseShader(null);
        handle.SetTransform(Matrix3x2.Identity);
    }

    /// <summary>How far one has come up past the glass, 0 to 1, or nothing while it isn't to be seen.</summary>
    private static float? Height(double t, double up, double down, double seen)
    {
        var (rises, sinks) = ((t - up) / seen, (t - down) / seen);
        return rises is > 0 and < 1 ? (float) rises : sinks is > 0 and < 1 ? 1f - (float) sinks : null;
    }

    private static float Shows(float height) => Math.Clamp(Math.Min(height, 1f - height) * 4f, 0f, 1f);

    private static float Go(float height, bool still) => still ? 0f : height * 2f - 1f;

    private static Matrix3x2 Frame(Vector2 at, Angle turn) => Matrix3x2.Multiply(Matrix3Helpers.CreateRotation(-turn), Matrix3Helpers.CreateTranslation(at));

    /// <summary>A place before the glass, from the middle of the deck: the nearest there is to some way from it, so many tiles outside and so many along. What comes up the screen toward the wall passes further out.</summary>
    private static Vector2 Outside(Vector2 way, float off, float along, Vector2 up, float rise)
    {
        if (way.LengthSquared() < 0.01f)
            way = Vector2.UnitX;

        var aside = MathF.Abs(way.X) >= MathF.Abs(way.Y);
        var faces = aside ? new Vector2(MathF.Sign(way.X), 0f) : new Vector2(0f, MathF.Sign(way.Y));
        var wall = way * (WGSteepleSightSystem.Walls / Math.Max(MathF.Abs(way.X), MathF.Abs(way.Y)));
        var beside = Math.Clamp((aside ? wall.Y : wall.X) + along, -Glass, Glass);
        var out_ = WGSteepleSightSystem.Walls + Math.Max(off, rise * MathF.Abs(Vector2.Dot(up, faces)) + off * 0.3f);
        return faces * out_ + (aside ? new Vector2(0f, beside) : new Vector2(beside, 0f));
    }

    /// <summary>One of them; as it is sung somebody has let a lantern go.</summary>
    private void Stone(DrawingHandleWorld handle, Matrix3x2 frame, int kind, float size, float alpha, float sung, Color tone)
    {
        var sprites = _entities.System<SpriteSystem>();
        handle.SetTransform(frame);
        var box = Box2.CenteredAround(Vector2.Zero, new Vector2(size));
        if (sung < 1f)
            handle.DrawTextureRect(_stones[kind] ??= sprites.Frame0(new SpriteSpecifier.Rsi(Pictures, $"stone{kind + 1}")), box, tone.WithAlpha(alpha * (1f - sung)));
        if (sung > 0f)
            handle.DrawTextureRect(sprites.GetFrame(Lantern, _timing.RealTime), box, Color.White.WithAlpha(alpha * sung));
    }

    /// <summary>The name that they gave you, on the face it turns to you. There is nothing on it for whoever has none.</summary>
    private void Name(DrawingHandleWorld handle, Matrix3x2 frame, float size, float alpha, float sung, bool alight)
    {
        var pixel = size / EyeManager.PixelsPerMeter;
        const float half = EyeManager.PixelsPerMeter / 2f;
        handle.DrawRect(new Box2((Face.Left - half) * pixel, (half - Face.Bottom) * pixel, (Face.Right - half) * pixel, (half - Face.Top) * pixel), Plain.WithAlpha(alpha * (1f - sung)));
        if (_player.LocalEntity is not { } me || !_entities.TryGetComponent<WGCathedralPlaceComponent>(me, out var place) || place.Kept.Length == 0)
            return;

        var lines = place.Kept.Split(' ', 2);
        var high = (lines.Length > 1 ? NamesHigh : NameHigh) * pixel;
        for (var line = 0; line < lines.Length; line++)
        {
            var spot = new Vector2(0f, (half - NameAt) * pixel + ((lines.Length - 1) * 0.5f - line) * high * 1.15f);
            Write(handle, frame, lines[line], spot, NameWide * pixel, high, (alight ? Lit : Cut).WithAlpha(alpha * (1f - sung)));
            Write(handle, frame, lines[line], spot, NameWide * pixel, high, Ink.WithAlpha(alpha * sung));
        }
    }

    /// <summary>Writes a line in the world, as large as there is room for.</summary>
    private void Write(DrawingHandleWorld handle, Matrix3x2 frame, string text, Vector2 middle, float wide, float high, Color color)
    {
        var length = 0f;
        foreach (var rune in text.EnumerateRunes())
        {
            length += Of(rune).Advance;
        }

        if (length <= 0f || color.A <= 0f)
            return;

        // Capitals are two thirds as high as the font says that its letters rise.
        var rises = _font.GetAscent(1f) * 0.67f;
        var size = Math.Min(high / rises, wide / length);
        handle.SetTransform(Matrix3Helpers.CreateScale(new Vector2(size)) * Matrix3Helpers.CreateTranslation(middle) * frame);
        var pen = new Vector2(length * -0.5f, rises * -0.5f);
        foreach (var rune in text.EnumerateRunes())
        {
            var letter = Of(rune);
            // The font counts downward from the line and the world upward.
            _font.DrawChar(handle, rune, pen + new Vector2(0f, 2f * letter.BearingY - letter.Height), 1f, color);
            pen.X += letter.Advance;
        }

        CharMetrics Of(Rune rune) => _font.GetCharMetrics(rune, 1f) ?? default;
    }
}
