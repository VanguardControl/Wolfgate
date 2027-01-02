using System.Numerics;
using Content.Client._WG.Cathedral.People;
using Content.Client._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Cathedral.Strange;

/// <summary>Up the shaft of a well: its stones, the sky at the top, and whoever leans over the edge.</summary>
public sealed partial class WGWellOverlay : Overlay
{
    /// <summary>Tiles from the middle of the well's mouth to its edge, and how far up the screen it is.</summary>
    private const float Mouth = 2.6f, Up = 0.35f;

    /// <summary>Courses of stone that are seen, how much wider each is than the one above it, stones to a course, and sides to a stone.</summary>
    private const int Courses = 6, Stones = 10, Sides = 3;
    private const float Wider = 1.27f;

    /// <summary>How many times their own size somebody is who leans in.</summary>
    private const float Size = 3f;

    /// <summary>Who it is, by their number among the folk. It is the same person at every well.</summary>
    private const int Who = 38;

    private static readonly ProtoId<WGFolkSetPrototype> Folk = "WGFolkShard";
    private static readonly Color Sky = Color.FromHex("#ecc88a"), Low = Color.FromHex("#d8a462"), Against = Color.FromHex("#664a3a"), Sleeve = Color.FromHex("#5a463c"),
        Hand = Color.FromHex("#d6a07c"), Stone = Color.FromHex("#ffd2a0");
    private static readonly SpriteSpecifier.Rsi Arm = new(new ResPath("Mobs/Species/Human/parts.rsi"), "l_arm"), Palm = new(new ResPath("Mobs/Species/Human/parts.rsi"), "l_hand");

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IResourceCache _cache = default!;

    private readonly DrawVertexUV2DColor[] _disc = new DrawVertexUV2DColor[50];
    private readonly WGQuads _quads = new();
    private Texture? _wall;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public WGWellOverlay()
    {
        IoCManager.InjectDependencies(this);
        // It is seen whatever your eyes are doing, so over their lids.
        ZIndex = 7;
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _entities.System<WGWellSightSystem>().Amount > 0f && args.MapId == _eyes.CurrentEye.Position.MapId;
    }

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        _wall ??= _cache.GetResource<TextureResource>("/Textures/_WG/Cathedral/Tiles/rough.png").Texture;
        var sight = _entities.System<WGWellSightSystem>();
        var handle = args.WorldHandle;
        var eye = _eyes.CurrentEye;
        var frame = WGEyeFrame.Of(eye);
        var alpha = Math.Min(1f, sight.Amount * 3f);
        // While the world is shut there is hardly any light at the top of it, and under a lid none.
        var light = sight.Amount * sight.Open * (0.3f + 0.7f * WGCathedralBreath.Open(WGCathedralBreath.At(_timing.CurTime)));

        handle.SetTransform(frame);
        handle.DrawRect(new Box2(-24f, -16f, 24f, 16f), Color.Black.WithAlpha(alpha));
        Disc(handle, alpha, light);
        Lean(handle, frame, eye.Rotation, alpha, light);
        handle.SetTransform(frame);
        Shaft(handle, alpha, light);
        handle.SetTransform(Matrix3x2.Identity);
    }

    private void Disc(DrawingHandleWorld handle, float alpha, float light)
    {
        var sides = _disc.Length - 2;
        _disc[0] = new DrawVertexUV2DColor(new Vector2(0f, Up), Tone(Sky, light, alpha));
        for (var i = 0; i <= sides; i++)
        {
            var way = new Angle(MathF.Tau * i / sides).ToVec();
            var color = Color.InterpolateBetween(Low, Sky, 0.5f + 0.5f * way.Y);
            _disc[i + 1] = new DrawVertexUV2DColor(new Vector2(0f, Up) + way * (Mouth + 0.1f), Tone(color, light * 0.85f, alpha));
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, Texture.White, _disc);
    }

    /// <summary>Their head and shoulders, dark against the sky, and an arm that comes down to you.</summary>
    private void Lean(DrawingHandleWorld handle, Matrix3x2 frame, Angle turn, float alpha, float light)
    {
        if (_entities.System<WGFolkSystem>().Dressed(Folk, Who, WGFolkDress.Best) is not { } who)
            return;

        var sprites = _entities.System<SpriteSystem>();
        var seconds = (float) (_timing.RealTime.TotalSeconds % 3600.0);
        var at = new Vector2(0.55f, Up + Mouth - 0.35f + 0.04f * MathF.Sin(seconds * 0.7f));

        // The same picture of them is drawn elsewhere as they are, so it is given back that way.
        var (scale, rotation) = (who.Comp.Scale, who.Comp.Rotation);
        sprites.SetScale(who.AsNullable(), scale * Size);
        sprites.SetRotation(who.AsNullable(), Angle.FromDegrees(180));
        sprites.SetColor(who.AsNullable(), Tone(Against, light, alpha));
        sprites.RenderSprite(who, handle, turn, Angle.Zero, Vector2.Transform(at, frame), Direction.South);
        sprites.SetScale(who.AsNullable(), scale);
        sprites.SetRotation(who.AsNullable(), rotation);

        // From the shoulder down and a little in, as far as it goes.
        var reach = Matrix3Helpers.CreateTransform(at + new Vector2(-0.62f, -0.55f), Angle.FromDegrees(-24f + 3f * MathF.Sin(seconds * 0.9f)));
        handle.SetTransform(reach * frame);
        // In the picture the arm hangs from its shoulder, 6 pixels to the right of the middle and 5 above it.
        var part = Box2.FromDimensions(new Vector2(-22f / 32f, -21f / 32f) * Size, new Vector2(Size, Size));
        handle.DrawTextureRect(sprites.Frame0(Arm), part, Tone(Sleeve, light, alpha));
        handle.DrawTextureRect(sprites.Frame0(Palm), part, Tone(Hand, light, alpha));
    }

    /// <summary>The well's wall, course by course, down to where no light comes.</summary>
    private void Shaft(DrawingHandleWorld handle, float alpha, float light)
    {
        var middle = new Vector2(0f, Up);
        var inner = Mouth;
        for (var course = 0; course < Courses; course++)
        {
            var outer = inner * Wider;
            var (near, far) = (Tone(Stone, light * Lit(course), alpha), Tone(Stone, light * Lit(course + 1), alpha));
            for (var i = 0; i < Stones * Sides; i++)
            {
                var (from, to) = (Way(i, course), Way(i + 1, course));
                var part = new Box2(i % Sides / (float) Sides + 0.002f, 0.002f, (i % Sides + 1f) / Sides - 0.002f, 0.998f);
                _quads.Add(handle, _wall!, middle + from * outer, middle + to * outer, middle + to * inner, middle + from * inner, part, far, far, near, near);
            }

            inner = outer;
        }

        _quads.Flush(handle, _wall!);
        // Every other course is set half a stone on.
        static Vector2 Way(int side, int course) => new Angle(MathF.Tau * (side / (float) (Stones * Sides) + course % 2 * 0.5f / Stones)).ToVec();
        static float Lit(int course) => 1.5f * MathF.Pow(1f - course / (float) Courses, 1.8f);
    }

    private static Color Tone(Color color, float light, float alpha)
    {
        return new Color(Math.Min(1f, color.R * light), Math.Min(1f, color.G * light), Math.Min(1f, color.B * light), alpha);
    }
}
