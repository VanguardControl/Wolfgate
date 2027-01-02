using System.Numerics;
using Content.Client._WG.Cathedral.People;
using Content.Client._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.Steeple;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Cathedral.Steeple;

/// <summary>What is seen from the ninth seat: a harbour in the evening, the ships that were lost at its quay, others coming in, and people who wait.</summary>
public sealed partial class WGHarbourOverlay : Overlay
{
    /// <summary>In tiles up from the middle of the screen: the quay's edge, where the quay begins to go, and where it is gone.</summary>
    public const float Edge = 2.5f, Going = 1.2f, Gone = -0.3f;

    /// <summary>Tiles from one berth to the next.</summary>
    public const float Berth = 2.3f;

    /// <summary>Tiles that are drawn to either side of the middle and up from it, for the widest of screens.</summary>
    private const int Wide = 18, High = 10;

    /// <summary>How much darker the sea is for each tile that it is further off.</summary>
    private const float Dusk = 0.035f;

    /// <summary>Seconds a ship takes to come in, and how many are doing so.</summary>
    private const float ComesIn = 120f;

    /// <summary>Rings and sides that a light is drawn with.</summary>
    private const int Rings = 3, Sides = 24;

    private static readonly Color Stone = Color.FromHex("#b28e70"), Side = Color.FromHex("#4a3832"), Lip = Color.FromHex("#debe96"),
        Moored = Color.FromHex("#bea08e"), Far = Color.FromHex("#9a8e92"), Lit = Color.FromHex("#e6d2bc"), Flame = Color.FromHex("#ffbe6e");

    /// <summary>Where each of the ships that come in begins, and how far across it gets.</summary>
    private static readonly (float From, float Across)[] Coming = { (-8.5f, 3f), (3.6f, -2.6f), (9.2f, -2.4f) };

    /// <summary>Who stands there: their number among the folk, and how far along the quay. The first is beside the free berth.</summary>
    private static readonly (int Who, float At)[] Waiting = { (7, -1.15f), (18, -6.1f), (31, -5.35f), (12, 3.45f), (25, 7.7f), (40, 8.45f) };

    /// <summary>When the one beside the free berth looks round, and the others.</summary>
    private static readonly TimeSpan First = TimeSpan.FromSeconds(9), Others = TimeSpan.FromSeconds(15);

    private static readonly ProtoId<WGFolkSetPrototype> Folk = "WGFolkShard";
    private static readonly SpriteSpecifier.Rsi Boat = new(new ResPath("_WG/Cathedral/Ship/dinghy.rsi"), "dinghy"),
        Lamp = new(new ResPath("_WG/DecorImport/Structures/Lighting/lamppost_sidewalk.rsi"), "civ");

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IResourceCache _cache = default!;

    private readonly DrawVertexUV2DColor[] _ring = new DrawVertexUV2DColor[(Sides + 1) * 2];
    private readonly WGQuads _quads = new();
    private WGEveningSea? _sea;
    private Texture? _stone;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public WGHarbourOverlay()
    {
        IoCManager.InjectDependencies(this);
        // It is seen whatever your eyes are doing, so over their lids.
        ZIndex = 7;
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _entities.System<WGSteepleSightSystem>().Harbour > 0f && args.MapId == _eyes.CurrentEye.Position.MapId;
    }

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        _sea ??= new WGEveningSea(_cache);
        _stone ??= _cache.GetResource<TextureResource>("/Textures/Tiles/Planet/Concrete/concrete.png").Texture;
        var sight = _entities.System<WGSteepleSightSystem>();
        var handle = args.WorldHandle;
        var now = _timing.RealTime;
        // First the room goes dark, and then the lamps come up.
        var alpha = Math.Min(1f, sight.Harbour / 0.2f);
        var light = Math.Clamp((sight.Harbour - 0.2f) / 0.8f, 0f, 1f);
        // It hangs before your own eye, and not before that of whatever else looks there.
        var frame = WGEyeFrame.Of(_eyes.CurrentEye);

        handle.SetTransform(frame);
        _sea.Draw(handle, new Box2i(-Wide, (int) Edge, Wide, High), now, alpha, light, Dusk);
        ComeIn(handle, now, alpha, light);
        Quay(handle, alpha, light);
        Moor(handle, sight.Ships.Count, now, alpha, light);
        var lamp = _entities.System<SpriteSystem>().Frame0(Lamp);
        for (var i = -8; i <= 8; i += 2)
        {
            handle.DrawTextureRect(lamp, Box2.FromDimensions(LampAt(i) - 1.5f, Edge - 1f, 3f, 5f), Tone(Color.White, alpha, light));
        }

        Wait(handle, frame, _eyes.CurrentEye.Rotation, sight.Sat, alpha, light);
        handle.SetTransform(frame);
        for (var i = -8; i <= 8; i += 2)
        {
            Glow(handle, new Vector2(LampAt(i), Edge + 0.85f), 2.6f, 0.2f * alpha * light);
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    private static float LampAt(int gap) => (gap + 0.5f) * Berth;

    private static Color Tone(Color color, float alpha, float light) => new(color.R * light, color.G * light, color.B * light, alpha);

    /// <summary>Those that are still out there, each with a lamp at the bow.</summary>
    private void ComeIn(DrawingHandleWorld handle, TimeSpan now, float alpha, float light)
    {
        var boat = _entities.System<SpriteSystem>().RsiStateLike(Boat);
        for (var i = 0; i < Coming.Length; i++)
        {
            var (from, across) = Coming[i];
            var way = (float) ((now.TotalSeconds / ComesIn + (double) i / Coming.Length) % 1.0);
            var there = Math.Min(1f, Math.Min(way, 1f - way) / 0.12f);
            var size = MathHelper.Lerp(0.6f, 1.05f, way);
            var at = new Vector2(from + across * way, MathHelper.Lerp(7.6f, 4.2f, way) + 0.03f * MathF.Sin((float) now.TotalSeconds * 0.9f + i * 2f));
            var texture = boat.TextureFor(across > 0f ? Direction.East : Direction.West);
            var bow = at + new Vector2(0.4f * MathF.Sign(across), 0.05f) * size;
            Glow(handle, bow, 1.1f * size, 0.22f * alpha * light * there);
            handle.DrawTextureRect(texture, Box2.CenteredAround(at, new Vector2(1.125f, 1f) * size), Tone(Far, alpha * there, light));
            Glow(handle, bow, 0.24f * size, alpha * light * there);
        }
    }

    /// <summary>Its stones, which go towards you.</summary>
    private void Quay(DrawingHandleWorld handle, float alpha, float light)
    {
        var tone = Tone(Stone, alpha, light);
        for (var top = Edge; top > Gone; top--)
        {
            var (near, far) = (tone.WithAlpha(alpha * Left(top - 1f)), tone.WithAlpha(alpha * Left(top)));
            for (var x = -Wide; x < Wide; x++)
            {
                var stone = (int) (WGCathedralSight.Share(x, (int) (top * 2f)) * 4f);
                _quads.Add(handle, _stone!, Box2.FromDimensions(x, top - 1f, 1f, 1f), new Box2(stone * 0.25f + 0.001f, 0.002f, stone * 0.25f + 0.249f, 0.998f), near, near, far, far);
            }
        }

        _quads.Flush(handle, _stone!);
        handle.DrawRect(new Box2(-Wide, Edge, Wide, Edge + 0.14f), Tone(Side, alpha, light));
        handle.DrawRect(new Box2(-Wide, Edge - 0.04f, Wide, Edge), Tone(Lip, alpha, light));

        static float Left(float y)
        {
            var left = Math.Clamp((y - Gone) / (Going - Gone), 0f, 1f);
            return left * left * (3f - 2f * left);
        }
    }

    /// <summary>The lost, bows to the quay.</summary>
    private void Moor(DrawingHandleWorld handle, int ships, TimeSpan now, float alpha, float light)
    {
        var boat = _entities.System<SpriteSystem>().RsiStateLike(Boat).TextureFor(Direction.South);
        for (var i = 0; i < ships; i++)
        {
            var x = WGHarbourSightComponent.Berth(i) * Berth;
            var y = Edge - 0.18f + 0.035f * MathF.Sin((float) now.TotalSeconds * 1.1f + i * 1.7f);
            handle.DrawTextureRect(boat, Box2.FromDimensions(x - 0.73f, y, 1.46f, 1.3f), Tone(Moored, alpha, light));
        }
    }

    /// <summary>People in their best, with their backs to you. They look round in the end.</summary>
    private void Wait(DrawingHandleWorld handle, Matrix3x2 frame, Angle turn, TimeSpan sat, float alpha, float light)
    {
        var folk = _entities.System<WGFolkSystem>();
        var sprites = _entities.System<SpriteSystem>();
        for (var i = 0; i < Waiting.Length; i++)
        {
            var (number, x) = Waiting[i];
            if (folk.Dressed(Folk, number, WGFolkDress.Best) is not { } who)
                continue;

            var looks = sat >= (i == 0 ? First : Others + TimeSpan.FromSeconds(i * 0.4));
            sprites.SetColor(who.AsNullable(), Tone(Lit, alpha, light));
            sprites.RenderSprite(who, handle, turn, Angle.Zero, Vector2.Transform(new Vector2(x, 1.85f + i % 2 * 0.12f), frame), looks ? Direction.South : Direction.North);
        }
    }

    /// <summary>A light with no edge to it.</summary>
    private void Glow(DrawingHandleWorld handle, Vector2 at, float reach, float bright)
    {
        for (var ring = 0; ring < Rings; ring++)
        {
            var (inner, outer) = ((float) ring / Rings, (ring + 1f) / Rings);
            var (from, to) = (Flame.WithAlpha(bright * Falls(inner)), Flame.WithAlpha(bright * Falls(outer)));
            for (var i = 0; i <= Sides; i++)
            {
                var way = new Angle(MathF.Tau * i / Sides).ToVec() * reach;
                _ring[i * 2] = new DrawVertexUV2DColor(at + way * inner, from);
                _ring[i * 2 + 1] = new DrawVertexUV2DColor(at + way * outer, to);
            }

            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, Texture.White, _ring);
        }

        static float Falls(float off) => (1f - off) * (1f - off);
    }
}
