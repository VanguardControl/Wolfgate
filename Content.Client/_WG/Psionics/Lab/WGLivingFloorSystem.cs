using System.Numerics;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Lab;

/// <summary>
/// The light in the lab's sensor floor. Every cell keeps its own brightness and colour: it wakes quickly under a body the
/// floor feels and goes dark slowly behind it, so a walk leaves a trail.
/// </summary>
public sealed partial class WGLivingFloorSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    /// <summary>How fast a cell wakes, in full brightness per second.</summary>
    private const float Wake = 7f;

    /// <summary>How fast a power's ripple crosses the floor, in tiles per second, and how far.</summary>
    private const float RippleSpeed = 7f;
    private const float RippleReach = 8f;

    /// <summary>Seconds between the letters of a word.</summary>
    private const float LetterStep = 0.7f;
    private const float LetterFade = 2.5f;

    /// <summary>What the floor is showing, cell by cell. Only cells that are lit at all are here.</summary>
    public readonly Dictionary<(EntityUid Grid, Vector2i At), WGFloorLight> Cells = new();

    private readonly Dictionary<(EntityUid Grid, Vector2i At), WGFloorLight> _wanted = new();
    private readonly List<(EntityUid Grid, Vector2i At)> _dark = new();
    private readonly List<(EntityUid Grid, Vector2i At)> _lit = new();
    private readonly HashSet<(EntityUid Grid, Vector2i At)> _burnt = new();
    private readonly List<Ripple> _ripples = new();
    private readonly List<Writing> _writings = new();
    private bool _reduced;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGPsionicTellEvent>(OnTell);
        SubscribeNetworkEvent<WGFloorWritingEvent>(OnWriting);
        Subs.CVar(_cfg, CCVars.ReducedMotion, reduced => _reduced = reduced, true);
        _overlays.AddOverlay(new WGLivingFloorOverlay(EntityManager, _overlays, _prototypes, _resources, this));
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<WGLivingFloorOverlay>();
        base.Shutdown();
    }

    private void OnTell(WGPsionicTellEvent ev)
    {
        var coords = GetCoordinates(ev.At);
        if (_reduced || !coords.IsValid(EntityManager))
            return;

        // Sent from the map's point of view, whatever grid it lies on.
        var at = _transform.ToMapCoordinates(coords);
        if (!_map.TryFindGridAt(at, out var gridUid, out var grid))
            return;

        _ripples.Add(new Ripple(gridUid, _map.WorldToLocal(gridUid, grid, at.Position), WGLivingFloor.Readable(ev.Colour),
            Math.Min(ev.Radius, RippleReach), _timing.RealTime));
    }

    private void OnWriting(WGFloorWritingEvent ev)
    {
        if (GetEntity(ev.Grid) is { Valid: true } grid)
            _writings.Add(new Writing(grid, ev.Letters, WGLivingFloor.Readable(ev.Colour), ev.Seconds, _timing.RealTime));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _wanted.Clear();
        var now = _timing.RealTime;
        FindBurnt();

        var seconds = (float) now.TotalSeconds;
        var felt = EntityQueryEnumerator<WGFloorPresenceComponent, TransformComponent>();
        while (felt.MoveNext(out _, out var presence, out var xform))
        {
            if (xform.GridUid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
                Pool((gridUid, grid), presence, _map.LocalToGrid(gridUid, grid, xform.Coordinates), seconds);
        }

        _ripples.RemoveAll(r => Deleted(r.Grid) || (now - r.Start).TotalSeconds * RippleSpeed > r.Reach);
        foreach (var ripple in _ripples)
            Spread(ripple, (float) (now - ripple.Start).TotalSeconds * RippleSpeed);

        Settle(frameTime);
        Write(now);
        ShineSeams();
    }

    private void FindBurnt()
    {
        _burnt.Clear();
        var cells = EntityQueryEnumerator<WGFloorCellComponent, TransformComponent>();
        while (cells.MoveNext(out _, out var cell, out var xform))
        {
            if (!cell.Mended && xform.GridUid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
                _burnt.Add((gridUid, _map.TileIndicesFor(gridUid, grid, xform.Coordinates)));
        }
    }

    /// <summary>The kind of floor in a cell, if it is one that lights and isn't burnt out.</summary>
    private WGLivingTilePrototype? Living(Entity<MapGridComponent> grid, Vector2i at)
    {
        return _map.TryGetTileRef(grid, grid, at, out var found) && !found.Tile.IsEmpty && !_burnt.Contains((grid, at))
               && _prototypes.TryIndex<WGLivingTilePrototype>(_tiles[found.Tile.TypeId].ID, out var tile)
            ? tile
            : null;
    }

    /// <summary>The light one body wants, added to what is wanted already.</summary>
    private void Pool(Entity<MapGridComponent> grid, WGFloorPresenceComponent presence, Vector2 at, float seconds)
    {
        const int span = 4;
        var middle = new Vector2i((int) MathF.Floor(at.X), (int) MathF.Floor(at.Y));
        for (var x = -span; x <= span; x++)
        for (var y = -span; y <= span; y++)
        {
            var cell = middle + new Vector2i(x, y);
            var distance = (cell + new Vector2(0.5f, 0.5f) - at).Length();
            // Somebody Still breathes, and the breath travels outward.
            var breath = presence.Still && !_reduced ? 0.5f + 0.5f * MathF.Sin(seconds * MathF.Tau / 5f - distance * 1.1f) : 1f;
            var level = WGLivingFloor.Level(distance, presence.Strength, presence.Still) * (0.72f + 0.28f * breath);
            if (level > 0.02f && Living(grid, cell) is { } tile)
                Want((grid, cell), level, presence.Colour, distance, seconds, tile);
        }
    }

    private void Want((EntityUid, Vector2i) key, float level, Color colour, float distance, float seconds,
        WGLivingTilePrototype tile)
    {
        if (!_wanted.TryGetValue(key, out var before))
        {
            _wanted[key] = new WGFloorLight { Level = level, Colour = colour, Distance = distance, Tile = tile };
            return;
        }

        // Two pools don't simply add up. They cross like ripples: the cells between two Espers brighten and dim in bands.
        var sum = before.Level + level;
        var shared = 2f * Math.Min(before.Level, level) / sum;
        var band = _reduced ? 1f : 0.5f + 0.5f * MathF.Cos((before.Distance - distance) * MathF.Tau * 0.55f + seconds * 1.6f);
        before.Colour = Color.InterpolateBetween(before.Colour, colour, level / sum);
        before.Level = Math.Min(1f, Math.Max(before.Level, level) * (1f + 0.5f * shared) * (1f - 0.55f * shared * (1f - band)));
        _wanted[key] = before;
    }

    /// <summary>A power's ring, crossing whatever sensor floor lies round it.</summary>
    private void Spread(Ripple ripple, float radius)
    {
        if (!TryComp<MapGridComponent>(ripple.Grid, out var grid))
            return;

        var fade = 1f - radius / ripple.Reach;
        var span = (int) MathF.Ceiling(radius) + 1;
        var middle = new Vector2i((int) MathF.Floor(ripple.At.X), (int) MathF.Floor(ripple.At.Y));
        for (var x = -span; x <= span; x++)
        for (var y = -span; y <= span; y++)
        {
            var cell = middle + new Vector2i(x, y);
            var off = MathF.Abs((cell + new Vector2(0.5f, 0.5f) - ripple.At).Length() - radius);
            if (off >= 0.8f || Living((ripple.Grid, grid), cell) is not { } tile)
                continue;

            var level = fade * (1f - off / 0.8f) * 0.85f;
            var key = (ripple.Grid, cell);
            if (!_wanted.TryGetValue(key, out var before) || before.Level < level)
                _wanted[key] = new WGFloorLight { Level = level, Colour = ripple.Colour, Tile = tile };
        }
    }

    /// <summary>Moves every cell towards the light it wants: up at once, down slowly.</summary>
    private void Settle(float frameTime)
    {
        foreach (var (key, want) in _wanted)
        {
            var light = Cells.GetValueOrDefault(key);
            light.Tile = want.Tile;
            if (light.Level <= 0f)
                light.Colour = want.Colour;
            // A brighter light takes the cell over quickly; a dying trail keeps its own colour.
            else if (want.Level >= light.Level * 0.5f)
                light.Colour = Color.InterpolateBetween(light.Colour, want.Colour, Math.Min(1f, frameTime * 8f));
            light.Level = want.Level > light.Level
                ? Math.Min(want.Level, light.Level + Wake * frameTime)
                : Math.Max(want.Level, light.Level - frameTime / WGLivingFloor.Afterglow);
            Cells[key] = light;
        }

        _dark.Clear();
        _lit.Clear();
        foreach (var (key, light) in Cells)
        {
            if (_wanted.ContainsKey(key))
                continue;
            if (light.Level - frameTime / WGLivingFloor.Afterglow <= 0f || _burnt.Contains(key) || Deleted(key.Grid))
                _dark.Add(key);
            else
                _lit.Add(key);
        }

        foreach (var key in _dark)
            Cells.Remove(key);
        foreach (var key in _lit)
        {
            var light = Cells[key];
            light.Level -= frameTime / WGLivingFloor.Afterglow;
            Cells[key] = light;
        }
    }

    /// <summary>Puts the letters being written over the cells they stand in.</summary>
    private void Write(TimeSpan now)
    {
        foreach (var key in Cells.Keys)
        {
            _lit.Add(key);
        }

        foreach (var key in _lit)
        {
            if (Cells.TryGetValue(key, out var light) && light.Letter != default)
                Cells[key] = light with { Letter = default, Ink = 0f };
        }

        _writings.RemoveAll(w => Deleted(w.Grid) || (now - w.Start).TotalSeconds > w.Letters.Count * LetterStep + w.Seconds + LetterFade);
        foreach (var writing in _writings)
        {
            var time = (float) (now - writing.Start).TotalSeconds;
            var end = writing.Letters.Count * LetterStep + writing.Seconds;
            for (var i = 0; i < writing.Letters.Count; i++)
            {
                var ink = Math.Clamp((time - i * LetterStep) / 0.35f, 0f, 1f) * Math.Clamp(1f - (time - end) / LetterFade, 0f, 1f);
                if (ink <= 0f)
                    continue;

                var letter = writing.Letters[i];
                var key = (writing.Grid, letter.At);
                var light = Cells.GetValueOrDefault(key);
                if (light.Level <= 0f)
                    light.Colour = writing.Colour;
                light.Letter = letter.Letter;
                light.Ink = ink;
                light.InkColour = writing.Colour;
                Cells[key] = light;
            }
        }
    }

    /// <summary>The gold in a mended cell shines as brightly as the cell does.</summary>
    private void ShineSeams()
    {
        var cells = EntityQueryEnumerator<WGFloorCellComponent, SpriteComponent, TransformComponent>();
        while (cells.MoveNext(out var uid, out var cell, out var sprite, out var xform))
        {
            if (!cell.Mended || xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid)
                || !_sprites.LayerMapTryGet((uid, sprite), WGFloorCellLayers.Seam, out var layer, false))
                continue;

            var light = Cells.GetValueOrDefault((gridUid, _map.TileIndicesFor(gridUid, grid, xform.Coordinates)));
            var shine = Math.Clamp(MathF.Sqrt(Math.Max(light.Level, light.Ink)), 0f, 1f);
            _sprites.LayerSetColor((uid, sprite), layer, Color.White.WithAlpha(shine));
        }
    }

    private readonly record struct Ripple(EntityUid Grid, Vector2 At, Color Colour, float Reach, TimeSpan Start);

    private readonly record struct Writing(EntityUid Grid, List<WGFloorLetter> Letters, Color Colour, float Seconds, TimeSpan Start);
}

/// <summary>The light in one cell.</summary>
public record struct WGFloorLight
{
    public float Level;
    public Color Colour;

    /// <summary>The kind of floor it is in, or null where there is only writing.</summary>
    public WGLivingTilePrototype? Tile;

    /// <summary>How far from the body that lights it, for the bands between two pools.</summary>
    public float Distance;

    /// <summary>The letter of Silence code written over it, if any, and how clearly.</summary>
    public char Letter;
    public float Ink;
    public Color InkColour;
}
