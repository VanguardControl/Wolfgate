using System.Numerics;
using Content.Client._WG.Cathedral.Feasts;
using Content.Client._WG.Cathedral.Procession;
using Content.Client._WG.Cathedral.Sight;
using Content.Client._WG.Shuttles.UI;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Strange;
using Content.Shared.CCVar;
using Content.Shared.Maps;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Cathedral.Laws;

/// <summary>The stones along the roads, which lift out of their graves as the Shard opens and come home as it shuts.</summary>
public sealed partial class WGCathedralStoneOverlay : Overlay
{
    private static readonly ProtoId<ContentTileDefinition> Grave = "WGFloorCathedralGrave", YardGrave = "WGFloorCathedralYardGrave";
    private static readonly ResPath Stones = new("/Textures/_WG/Cathedral/Land/headstone.rsi");
    private static readonly SpriteSpecifier.Rsi Lantern = new(new ResPath("/Textures/_WG/Cathedral/Sung/sky_lantern.rsi"), "lit");

    private static readonly ResPath Candle = new("/Textures/_WG/Cathedral/Lighting/living_candle.rsi");
    private static readonly SpriteSpecifier.Rsi Wax = new(Candle, "wax1"), Flame = new(Candle, "fup");

    private static readonly SpriteSpecifier.Texture OpenGrave = new(new ResPath("/Textures/_WG/Cathedral/Tiles/grave_open.png"));

    /// <summary>The pit in that picture in pixels, and where it lies from the middle of a yard's grave.</summary>
    private static readonly UIBox2 Pit = new(7f, 3f, 25f, 30f);
    private static readonly Box2 AtFoot = new(-0.28f, -1.06f, 0.28f, -0.22f);

    /// <summary>A bed that somebody has made up.</summary>
    private static readonly SpriteSpecifier.Rsi[] MadeUp =
    [
        new(new ResPath("/Textures/Structures/Furniture/furniture.rsi"), "bed"),
        new(new ResPath("/Textures/_WG/Cathedral/Furniture/blanket.rsi"), "cloth"),
    ];

    private const int Kinds = 5, GlowSides = 24;

    /// <summary>Where each kind is written on, in pixels: the first line up from its middle, how wide and how many.</summary>
    private static readonly (int Top, int Wide, int Lines)[] Faces = [(-3, 6, 2), (-3, 6, 2), (7, 3, 4), (7, 3, 4), (2, 8, 3)];

    /// <summary>And where on a paper lantern.</summary>
    private static readonly (int Top, int Wide, int Lines) OnLantern = (2, 6, 2);

    /// <summary>One stone in this many has your name on it, on the evening when they are alight.</summary>
    private const int Yours = 61;

    private static readonly ProtoId<ShaderPrototype> Unshaded = "unshaded";
    private static readonly Color Amber = Color.FromHex("#e8962e"), White = Color.FromHex("#f4f2ff");

    /// <summary>Tiles a stone rises before it is gone, and what is left of its size there.</summary>
    private const float Rise = 2.5f, Shrunk = 0.85f;

    /// <summary>The hole on a grave's tile: its middle from the tile's own, and half its size.</summary>
    private static readonly Vector2 Hole = new(0f, -0.14f), HalfHole = new(0.28f, 0.33f);

    /// <summary>From where a stone meets the ground to the middle of its picture, less the little it stands in the hole.</summary>
    private const float FootToMiddle = 0.43f;

    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;

    private readonly DrawVertexUV2DColor[] _glow = new DrawVertexUV2DColor[GlowSides + 2];
    private Texture[]? _stones;
    private Texture? _open;
    private ShaderInstance? _unshaded;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    public WGCathedralStoneOverlay()
    {
        IoCManager.InjectDependencies(this);
        ZIndex = 2;
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _entities.TryGetComponent<WGCathedralLayerComponent>(args.MapUid, out var layer) && layer.Ground;
    }

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!_entities.TryGetComponent<WGCathedralLayerComponent>(args.MapUid, out var layer)
            || !_entities.TryGetComponent<MapGridComponent>(args.MapUid, out var grid))
            return;

        _stones ??= Load();
        var maps = _entities.System<SharedMapSystem>();
        var t = WGCathedralBreath.At(_timing.CurTime);
        // They are in their graves and stay there, once nobody washes the dead.
        var lies = !layer.Keeps(WGCathedralChapelKind.CharnelHouse);
        var still = _config.GetCVar(CCVars.ReducedMotion);
        var grave = _tiles[Grave].TileId;
        var yard = _tiles[YardGrave].TileId;
        var amount = _entities.System<WGCathedralSightSystem>().Amount;
        var lantern = amount > 0f ? _entities.System<SpriteSystem>().GetFrame(Lantern, _timing.RealTime) : null;
        var turn = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        var upright = Matrix3Helpers.CreateRotation(-turn);
        // At the far side of its hole, whichever side the world is seen from.
        var stands = turn.RotateVec(Hole) + new Vector2(0f,
            MathF.Abs((float) Math.Cos(turn)) * HalfHole.Y + MathF.Abs((float) Math.Sin(turn)) * HalfHole.X + FootToMiddle);
        var handle = args.WorldHandle;
        var feast = _entities.System<WGCathedralFeastSystem>().On;
        var mine = (_players.LocalEntity?.Id ?? 0) % Yours;
        var hymn = _entities.System<WGCathedralHymnSystem>();

        foreach (var tile in maps.GetTilesIntersecting(args.MapUid, grid, args.WorldAABB.Enlarged(Rise)))
        {
            var inYard = tile.Tile.TypeId == yard;
            if (tile.Tile.TypeId != grave && !(inYard && feast?.StonesUp == true))
                continue;

            var at = new Vector2(tile.X + 0.5f, tile.Y + 0.5f);
            var hash = Hash(WGLongRoad.Source(tile.GridIndices, layer.Centre, layer.LongRoad));
            if (inYard)
            {
                // A yard's stones are walls to whoever hides behind one, so they stand, and the grave opens at the foot.
                var here = 1f - WGCathedralSungOverlay.Turned(tile.GridIndices, layer, amount);
                _open ??= _entities.System<SpriteSystem>().Frame0(OpenGrave);
                handle.SetTransform(Matrix3x2.Multiply(upright, Matrix3Helpers.CreateTranslation(at)));
                handle.DrawTextureRectRegion(_open, AtFoot, Color.White.WithAlpha(here), Pit);
                Light(handle, upright, at + new Vector2(0f, -0.5f), hash, still, here);
                Bed(handle, upright, at + new Vector2(0f, -0.6f), 1f - here);
                continue;
            }

            var gone = feast?.StonesUp == true ? 1f : lies ? 0f : Out(tile.GridIndices, layer, t);
            if (feast?.StonesUp == true)
            {
                var turned = WGCathedralSungOverlay.Turned(tile.GridIndices, layer, amount);
                Light(handle, upright, at, hash, still, 1f - turned);
                Bed(handle, upright, at, turned);
            }

            // Where her hymn is sung they stay where they were put.
            gone *= 1f - hymn.At(args.MapId, at);
            var alpha = Math.Clamp((1f - gone) * 3f, 0f, 1f);
            if (alpha <= 0f)
                continue;

            var kind = (hash >> 10) % Kinds;
            var size = new Vector2(1f + (Shrunk - 1f) * gone);
            var middle = stands + new Vector2(0f, still ? 0f : Rise * gone);
            var sung = WGCathedralSungOverlay.Turned(tile.GridIndices, layer, amount);
            handle.SetTransform(Matrix3x2.Multiply(upright, Matrix3Helpers.CreateTranslation(at)));
            if (sung < 1f)
            {
                handle.DrawTextureRect(_stones[kind], Box2.CenteredAround(middle, size), Color.White.WithAlpha(alpha * (1f - sung)));
                if (feast?.NamesLit == true)
                    Name(handle, middle, Faces[kind], hash, alpha * (1f - sung), hash % Yours == mine);
            }

            // As it is sung somebody lets a lantern go there.
            if (sung > 0f && lantern != null)
            {
                handle.DrawTextureRect(lantern, Box2.CenteredAround(middle, size), Color.White.WithAlpha(alpha * sung));
                if (feast?.NamesLit == true)
                    Name(handle, middle, OnLantern, hash, alpha * sung, hash % Yours == mine);
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    /// <summary>A candle at the foot of an open grave, on the evening when all of them are.</summary>
    private void Light(DrawingHandleWorld handle, Matrix3x2 upright, Vector2 at, int hash, bool still, float alpha)
    {
        if (alpha <= 0f)
            return;

        var sprites = _entities.System<SpriteSystem>();
        var time = still ? TimeSpan.Zero : _timing.RealTime + TimeSpan.FromSeconds(hash & 63);
        var glow = Amber.WithAlpha(alpha * (0.3f + (still ? 0f : 0.04f * MathF.Sin((float) (time.TotalSeconds % 1000) * 3f))));
        _unshaded ??= _prototypes.Index(Unshaded).Instance();
        handle.SetTransform(Matrix3x2.Multiply(upright, Matrix3Helpers.CreateTranslation(at)));
        handle.UseShader(_unshaded);
        _glow[0] = new DrawVertexUV2DColor(Vector2.Zero, glow);
        for (var i = 0; i <= GlowSides; i++)
        {
            _glow[i + 1] = new DrawVertexUV2DColor(new Angle(MathF.Tau * i / GlowSides).ToVec() * 1.3f, glow.WithAlpha(0f));
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, Texture.White, _glow);
        handle.UseShader(null);
        var where = Box2.CenteredAround(new Vector2(0f, 0.12f), Vector2.One);
        handle.DrawTextureRect(sprites.Frame0(Wax), where, Color.White.WithAlpha(alpha));
        handle.UseShader(_unshaded);
        handle.DrawTextureRect(sprites.GetFrame(Flame, time), where, Color.White.WithAlpha(alpha));
        handle.UseShader(null);
    }

    /// <summary>As it is sung, on the evening when they are all open, there is a bed made up in each grave, with the sheet turned down.</summary>
    private void Bed(DrawingHandleWorld handle, Matrix3x2 upright, Vector2 at, float alpha)
    {
        if (alpha <= 0f)
            return;

        var sprites = _entities.System<SpriteSystem>();
        handle.SetTransform(Matrix3x2.Multiply(upright, Matrix3Helpers.CreateTranslation(at)));
        foreach (var part in MadeUp)
        {
            handle.DrawTextureRect(sprites.Frame0(part), Box2.CenteredAround(Vector2.Zero, Vector2.One), Color.White.WithAlpha(alpha));
        }
    }

    /// <summary>A name on a stone, alight: a few short lines of writing, and on one stone in so many a white one.</summary>
    private void Name(DrawingHandleWorld handle, Vector2 middle, (int Top, int Wide, int Lines) face, int hash, float alpha, bool yours)
    {
        _unshaded ??= _prototypes.Index(Unshaded).Instance();
        handle.UseShader(_unshaded);
        var colour = (yours ? White : Amber).WithAlpha(alpha * 0.9f);
        const float pixel = 1f / 32f;
        for (var row = 0; row < face.Lines; row++)
        {
            var bits = hash >> (row * 5 + 3);
            for (var i = 0; i < face.Wide; i++)
            {
                // Letters, as far as anybody can make them out: a stroke, or a gap between two words.
                if (i > 1 && i < face.Wide - 1 && (bits >> i & 3) == 0)
                    continue;

                var at = middle + new Vector2((i - face.Wide / 2f) * pixel, (face.Top - row * 3) * pixel);
                handle.DrawRect(Box2.FromDimensions(at, new Vector2(pixel, (bits >> i & 1) == 0 ? pixel : 2f * pixel)), colour);
            }
        }

        handle.UseShader(null);
    }

    private Texture[] Load()
    {
        var sprites = _entities.System<SpriteSystem>();
        var stones = new Texture[Kinds];
        for (var i = 0; i < Kinds; i++)
        {
            stones[i] = sprites.Frame0(new SpriteSpecifier.Rsi(Stones, $"stone{i + 1}"));
        }

        return stones;
    }

    /// <summary>How far the stone of a grave has gone from it at some moment of the breath, 0 to 1.</summary>
    public static float Out(Vector2i tile, WGCathedralLayerComponent layer, double t)
    {
        var middle = layer.Centre.Floored();
        var at = WGLongRoad.Clock(tile - middle, layer.LongRoad) + middle;
        var distance = (new Vector2(at.X + 0.5f, at.Y + 0.5f) - layer.Centre).Length();
        return WGCathedralBreath.Out(t, WGCathedralBreath.Rank(distance, layer.Radius), (Hash(WGLongRoad.Source(tile, layer.Centre, layer.LongRoad)) & 1023) / 1023f);
    }

    /// <summary>The same number for the same tile, every time.</summary>
    private static int Hash(Vector2i tile)
    {
        unchecked
        {
            var hash = (uint) tile.X * 374761393u + (uint) tile.Y * 668265263u;
            hash = (hash ^ (hash >> 13)) * 1274126177u;
            return (int) ((hash ^ (hash >> 16)) & 0x7fffffff);
        }
    }
}

/// <summary>The steeple's shadow, going round the Shard once in six breaths. It dims the sky's light and leaves lamps alone.</summary>
public sealed partial class WGCathedralHandOverlay : Overlay
{
    /// <summary>How dark it is, and half the width of its soft edge.</summary>
    private const float Dark = 0.6f, Soft = 0.75f;

    /// <summary>How bright it is as it is sung, where it is no shadow but a beam.</summary>
    private const float Bright = 0.4f;

    private static readonly Color Beam = Color.FromHex("#ffe2a8");

    /// <summary>Strips laid over each other to make the edge.</summary>
    private const int Strips = 6;

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly Vector2[] _strip = new Vector2[4];

    public override OverlaySpace Space => OverlaySpace.BeforeLighting;

    public WGCathedralHandOverlay()
    {
        IoCManager.InjectDependencies(this);
        ZIndex = Light.AfterLightTargetOverlay.ContentZIndex + 2;
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return args.Viewport.Eye != null
               && _entities.TryGetComponent<WGCathedralLayerComponent>(args.MapUid, out var layer)
               && layer.Ground
               && layer.Bearings.Count > 0;
    }

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye || !_entities.TryGetComponent<WGCathedralLayerComponent>(args.MapUid, out var layer))
            return;

        var viewport = args.Viewport;
        var handle = args.WorldHandle;
        var lightScale = viewport.LightRenderTarget.Size / (Vector2) viewport.Size;
        var scale = viewport.RenderScale / (Vector2.One / lightScale);
        var along = new Angle(WGCathedralBreath.Hand(_timing.CurTime, layer.Bearings, layer.Keeps(WGCathedralChapelKind.Belfry))).ToVec();
        var across = new Vector2(-along.Y, along.X);
        var centre = layer.Centre;
        var radius = layer.Radius;
        // Laid over each other they come to the full dark.
        var amount = _entities.System<WGCathedralSightSystem>().Amount;
        var strength = amount < 0.5f ? Dark * (1f - amount * 2f) : Bright * (amount * 2f - 1f);
        var colour = (amount < 0.5f ? Color.Black : Beam).WithAlpha(1f - MathF.Pow(1f - strength, 1f / Strips));

        handle.RenderInRenderTarget(viewport.LightRenderTarget,
            () =>
            {
                handle.SetTransform(viewport.LightRenderTarget.GetWorldToLocalMatrix(eye, scale));
                for (var i = 0; i < Strips; i++)
                {
                    var edge = Soft * (1f - 2f * i / (Strips - 1));
                    var near = across * (WGCathedralBreath.HandWidth(0f, radius) + edge);
                    var far = across * (WGCathedralBreath.HandWidth(radius, radius) + edge);
                    _strip[0] = centre + near;
                    _strip[1] = centre - near;
                    _strip[2] = centre + along * radius - far;
                    _strip[3] = centre + along * radius + far;
                    handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _strip, colour);
                }
            },
            null);
    }
}

/// <summary>The ash that closes in past the last trees, so nobody sees where the Shard goes over into its other side.</summary>
public sealed partial class WGCathedralEdgeOverlay : Overlay
{
    /// <summary>Tiles short of the world's edge the ash begins to close, and short of it where it is closest: where one goes over.</summary>
    public const float Begins = 20f, Closest = 8f;

    /// <summary>Tiles that can be seen as it begins, when it is still off the widest screen, and at its closest: no more than oneself.</summary>
    public const float Wide = 29f, Tight = 1.5f;

    /// <summary>Tiles of sight it gives back in a second at the most, so that the far side is there before it is seen.</summary>
    public const float Opens = 6f;

    private const int Segments = 48;
    private static readonly Color Ash = Color.FromHex("#26222c");

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IEyeManager _eyes = default!;

    private readonly DrawVertexUV2DColor[] _ring = new DrawVertexUV2DColor[(Segments + 1) * 2];
    private float _sight = Wide;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public WGCathedralEdgeOverlay()
    {
        IoCManager.InjectDependencies(this);
        ZIndex = 5;
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye || !_entities.TryGetComponent<WGCathedralLayerComponent>(args.MapUid, out var layer) || !layer.Ground)
            return false;

        _sight = ShuttleHullRoofOverlay.IsPilotPass(eye, _eyes.CurrentEye, primaryOnly: true)
            ? _entities.System<WGCathedralBreathSystem>().EdgeSight
            : Sight(Wide, layer.Radius - (eye.Position.Position - layer.Centre).Length(), 0f);
        return _sight < Wide;
    }

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye)
            return;

        var at = eye.Position.Position;
        Ring(args.WorldHandle, at, _sight * 0.6f, _sight, 0f, 1f);
        Ring(args.WorldHandle, at, _sight, 60f, 1f, 1f);
    }

    /// <summary>Tiles that can be seen this far short of the world's edge, by whoever could see so many a moment ago. It closes at once and opens slowly.</summary>
    public static float Sight(float before, float left, float seconds)
    {
        var how = Math.Clamp((Begins - left) / (Begins - Closest), 0f, 1f);
        return Math.Min(Wide + (Tight - Wide) * how, before + Opens * seconds);
    }

    private void Ring(DrawingHandleWorld handle, Vector2 at, float inner, float outer, float from, float to)
    {
        for (var i = 0; i <= Segments; i++)
        {
            var way = new Angle(MathF.Tau * i / Segments).ToVec();
            _ring[i * 2] = new DrawVertexUV2DColor(at + way * inner, Ash.WithAlpha(from));
            _ring[i * 2 + 1] = new DrawVertexUV2DColor(at + way * outer, Ash.WithAlpha(to));
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, Texture.White, _ring);
    }
}
