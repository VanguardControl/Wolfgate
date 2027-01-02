using System.Linq;
using System.Numerics;
using Content.Client.Light;
using Content.Shared._WG.Psionics.Lab;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Psionics.Lab;

/// <summary>
/// Draws the lit cells of the sensor floor: the light in their grooves under everything that stands there, and the glow
/// it throws on the room.
/// </summary>
public sealed class WGLivingFloorOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> AdditiveShader = "WGAdditiveUnshaded";
    private static readonly ResPath Art = new("/Textures/_WG/Psionics/Lab/Floor/response.rsi");

    /// <summary>How strongly writing alone lights what stands on it.</summary>
    private const float InkShed = 0.6f;

    private readonly IOverlayManager _overlays;
    private readonly SharedTransformSystem _transform;
    private readonly WGLivingFloorSystem _floor;
    private readonly ShaderInstance _additive;

    private readonly RSI _rsi;

    /// <summary>Each kind of floor's masks, from the faintest answer to the one underfoot.</summary>
    private readonly Dictionary<WGLivingTilePrototype, Texture[]> _steps = new();
    private readonly Texture[] _letters = new Texture[26];

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities | OverlaySpace.BeforeLighting;

    public WGLivingFloorOverlay(IEntityManager entities, IOverlayManager overlays, IPrototypeManager prototypes,
        IResourceCache resources, WGLivingFloorSystem floor)
    {
        _overlays = overlays;
        _transform = entities.System<SharedTransformSystem>();
        _floor = floor;
        _additive = prototypes.Index(AdditiveShader).Instance();
        _rsi = resources.GetResource<RSIResource>(Art).RSI;
        for (var i = 0; i < _letters.Length; i++)
            _letters[i] = State($"glyph-{(char) ('a' + i)}-c1");
        // Between the light target copy and its blur, like tile emission.
        ZIndex = TileEmissionOverlay.ContentZIndex;
    }

    private Texture State(string name) => _rsi.TryGetState(name, out var state) ? state.Frame0 : Texture.Transparent;

    private Texture[] Steps(WGLivingTilePrototype tile)
    {
        if (!_steps.TryGetValue(tile, out var steps))
            _steps[tile] = steps = tile.States.Select(State).ToArray();

        return steps;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return args.MapId != MapId.Nullspace && _floor.Cells.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Space == OverlaySpace.BeforeLighting)
            DrawLight(args);
        else
            DrawCells(args);
    }

    private void DrawCells(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        handle.UseShader(_additive);
        foreach (var ((grid, at), light) in _floor.Cells)
        {
            if (!Shown(grid, at, args.MapId, args.WorldAABB, out var matrix))
                continue;

            handle.SetTransform(matrix);
            var box = Box2.FromDimensions(at, Vector2.One);
            if (light.Level > 0f && light.Tile is { States.Count: > 0 } tile)
            {
                // Two neighbouring masks at a time, so a cell opens up smoothly as somebody comes closer.
                var steps = Steps(tile);
                var step = Math.Clamp(light.Level * 1.15f, 0f, 1f) * (steps.Length - 1);
                var low = Math.Min((int) step, steps.Length - 1);
                var part = step - low;
                var strength = (0.35f + 0.65f * light.Level) * Math.Min(1f, light.Level * 6f) * (1f - light.Ink);
                handle.DrawTextureRect(steps[low], box, Scale(light.Colour, strength * (1f - part)));
                if (part > 0f)
                    handle.DrawTextureRect(steps[low + 1], box, Scale(light.Colour, strength * part));
            }

            if (light.Ink > 0f && light.Letter is >= 'a' and <= 'z')
                handle.DrawTextureRect(_letters[light.Letter - 'a'], box, Scale(light.InkColour, light.Ink));
        }

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
    }

    private void DrawLight(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye || !_overlays.TryGetOverlay<BeforeLightTargetOverlay>(out var lightOverlay))
            return;

        var bounds = lightOverlay.EnlargedBounds.CalcBoundingBox();
        var handle = args.WorldHandle;
        var viewport = args.Viewport;
        var map = args.MapId;
        var target = lightOverlay.GetCachedForViewport(viewport).EnlargedLightTarget;
        var lightScale = viewport.LightRenderTarget.Size / (Vector2) viewport.Size;
        var scale = viewport.RenderScale / (Vector2.One / lightScale);

        handle.RenderInRenderTarget(target,
            () =>
            {
                var invMatrix = target.GetWorldToLocalMatrix(eye, scale);
                handle.UseShader(_additive);
                foreach (var ((grid, at), light) in _floor.Cells)
                {
                    if (!Shown(grid, at, map, bounds, out var matrix))
                        continue;

                    handle.SetTransform(Matrix3x2.Multiply(matrix, invMatrix));
                    var ink = light.Ink * 0.7f;
                    var colour = ink > light.Level ? light.InkColour : light.Colour;
                    handle.DrawRect(Box2.FromDimensions(at, Vector2.One), Scale(colour, Math.Max(ink, light.Level) * (light.Tile?.Shed ?? InkShed)));
                }

                handle.UseShader(null);
            }, null);

        handle.SetTransform(Matrix3x2.Identity);
    }

    private bool Shown(EntityUid grid, Vector2i at, MapId map, Box2 bounds, out Matrix3x2 matrix)
    {
        matrix = Matrix3x2.Identity;
        if (_transform.GetMapId(grid) != map)
            return false;

        matrix = _transform.GetWorldMatrix(grid);
        return bounds.Enlarged(1f).Contains(Vector2.Transform(at + new Vector2(0.5f, 0.5f), matrix));
    }

    /// <summary>
    /// Added light has no use for alpha, so a fainter light is a darker colour. Light is added in linear space and colours
    /// are sRGB, so half the light is not half the colour.
    /// </summary>
    private static Color Scale(Color colour, float light)
    {
        var by = MathF.Pow(Math.Max(light, 0f), 1f / 2.2f);
        return new Color(colour.R * by, colour.G * by, colour.B * by);
    }
}
