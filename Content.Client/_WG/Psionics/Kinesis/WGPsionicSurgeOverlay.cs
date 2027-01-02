using System.Numerics;
using Content.Shared._WG.Psionics.Kinesis;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Psionics.Kinesis;

/// <summary>
/// Draws each Surge and Ebb from its component: the front over everybody in it and the streaks it leaves on the floor, half a
/// tile at a time, so each lane ends where its wall is.
/// </summary>
public sealed partial class WGPsionicSurgeOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> Unshaded = "unshaded";
    private static readonly ResPath Folder = new("/Textures/_WG/Psionics/Kinesis");

    private const float PixelsPerTile = EyeManager.PixelsPerMeter;

    /// <summary>The front's picture is three tiles deep, and the crest's middle is this far below its top edge.</summary>
    private const float Depth = 3f;
    private const float Lead = 10f / PixelsPerTile;

    /// <summary>Seconds a frame of the front stays, and how many frames and floors there are.</summary>
    private const float FrameSeconds = 0.05f;
    private const int Frames = 12;
    private const int Floors = 4;

    /// <summary>Tiles over which it gathers at the start and thins out at the end.</summary>
    private const float Gather = 1f;
    private const float Thin = 2f;

    /// <summary>When the streaks begin to go, and how long that takes.</summary>
    private const float StreakSeconds = 0.9f;
    private const float StreakFade = 1.3f;

    private readonly IEntityManager _entities;
    private readonly IGameTiming _timing;
    private readonly SharedTransformSystem _transform;
    private readonly ShaderInstance _unshaded;
    private readonly Pictures _surge;
    private readonly Pictures _ebb;

    /// <summary>With reduced motion the front keeps one picture as it goes.</summary>
    public bool Still;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities | OverlaySpace.WorldSpaceBelowFOV;

    private readonly record struct Pictures(Texture[] Colour, Texture[] Core, Texture[] Floor);

    public WGPsionicSurgeOverlay(IEntityManager entities, IPrototypeManager prototypes, IGameTiming timing)
    {
        _entities = entities;
        _timing = timing;
        _transform = entities.System<SharedTransformSystem>();
        _unshaded = prototypes.Index(Unshaded).Instance();
        var sprites = entities.System<SpriteSystem>();
        _surge = Load(sprites, "surge");
        _ebb = Load(sprites, "ebb");
    }

    private static Pictures Load(SpriteSystem sprites, string name)
    {
        var pictures = new Pictures(new Texture[Frames], new Texture[Frames], new Texture[Floors]);
        for (var i = 0; i < Frames; i++)
        {
            pictures.Colour[i] = Frame($"{name}.rsi", "front-c1", i);
            pictures.Core[i] = Frame($"{name}.rsi", "front-core", i);
        }

        for (var i = 0; i < Floors; i++)
        {
            pictures.Floor[i] = Frame($"{name}_floor.rsi", $"streaks{i}-c1", 0);
        }

        return pictures;

        Texture Frame(string rsi, string state, int frame)
        {
            return sprites.GetState(new SpriteSpecifier.Rsi(Folder / rsi, state)).GetFrame(RsiDirection.South, frame);
        }
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var floor = args.Space == OverlaySpace.WorldSpaceBelowEntities;
        var used = false;
        var query = _entities.EntityQueryEnumerator<WGPsionicSurgeComponent, TransformComponent>();
        while (query.MoveNext(out var wave, out var xform))
        {
            if (xform.MapID != args.MapId || wave.Reaches.Count != WGPsionicSurgeShape.Lanes)
                continue;

            var (at, rotation) = _transform.GetWorldPositionRotation(xform);
            if (!args.WorldAABB.Enlarged(wave.Length + Depth).Contains(at))
                continue;

            if (!used)
                handle.UseShader(_unshaded);
            used = true;

            // The pictures travel up. So does everything below, on a page laid over the floor with its top the way the wave goes.
            var way = wave.Ebb ? -rotation.ToWorldVec() : rotation.ToWorldVec();
            handle.SetTransform(Matrix3Helpers.CreateTransform(at, new Angle(Math.Atan2(way.Y, way.X) - Math.PI / 2)));
            var age = (float) (_timing.RealTime - wave.Seen).TotalSeconds;
            if (floor)
                Streaks(handle, wave, age);
            else
                Front(handle, wave, age);
        }

        if (!used)
            return;

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
    }

    private void Front(DrawingHandleWorld handle, WGPsionicSurgeComponent wave, float age)
    {
        var run = age * wave.Speed;
        var alpha = Math.Clamp(0.4f + run / Gather, 0f, 1f) * (1f - Math.Clamp((run - wave.Length + 0.5f) / Thin, 0f, 1f));
        if (alpha <= 0f)
            return;

        var pictures = wave.Ebb ? _ebb : _surge;
        var frame = Still ? 0 : (int) (age / FrameSeconds) % Frames;
        var top = (wave.Ebb ? run - wave.Length : run) + Lead;
        for (var lane = 0; lane < WGPsionicSurgeShape.Lanes; lane++)
        {
            Lane(handle, wave, lane, pictures.Colour[frame], top, Depth, wave.Colour.WithAlpha(alpha));
            Lane(handle, wave, lane, pictures.Core[frame], top, Depth, Color.White.WithAlpha(alpha));
        }
    }

    private void Streaks(DrawingHandleWorld handle, WGPsionicSurgeComponent wave, float age)
    {
        var alpha = 1f - Math.Clamp((age - StreakSeconds) / StreakFade, 0f, 1f);
        if (alpha <= 0f)
            return;

        var run = age * wave.Speed;
        var pictures = wave.Ebb ? _ebb : _surge;
        for (var tile = 0; tile < wave.Length; tile++)
        {
            // Each tile is there as soon as the front has gone over all of it.
            if (tile + 1 > run)
                break;

            for (var lane = 0; lane < WGPsionicSurgeShape.Lanes; lane++)
            {
                Lane(handle, wave, lane, pictures.Floor[tile % Floors], tile + 1 - (wave.Ebb ? wave.Length : 0f), 1f, wave.Colour.WithAlpha(alpha));
            }
        }
    }

    /// <summary>One lane's strip of a picture whose top edge is this far along the page, as far as the lane runs.</summary>
    private static void Lane(DrawingHandleWorld handle, WGPsionicSurgeComponent wave, int lane, Texture picture, float top, float depth, Color colour)
    {
        // Seen along an Ebb, the wave's left is on the right.
        var middle = WGPsionicSurgeShape.Middle(lane) * (wave.Ebb ? 1f : -1f);
        var left = middle - WGPsionicSurgeShape.LaneWidth / 2f;
        var low = Math.Max(top - depth, wave.Ebb ? -wave.Reaches[lane] : 0f);
        var high = Math.Min(top, wave.Ebb ? 0f : wave.Reaches[lane]);
        if (high <= low)
            return;

        var x = (left + WGPsionicSurgeShape.Half) * PixelsPerTile;
        handle.DrawTextureRectRegion(picture,
            new Box2(left, low, left + WGPsionicSurgeShape.LaneWidth, high),
            colour,
            new UIBox2(x, (top - high) * PixelsPerTile, x + WGPsionicSurgeShape.LaneWidth * PixelsPerTile, (top - low) * PixelsPerTile));
    }
}
