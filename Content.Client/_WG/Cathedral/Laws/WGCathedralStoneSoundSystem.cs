using System.Numerics;
using Content.Client._WG.Cathedral.Feasts;
using Content.Client._WG.Cathedral.Procession;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared.Maps;
using Robust.Client.Graphics;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cathedral.Laws;

/// <summary>What is heard of the stones by the roads: grit as one works loose, and a knock as it comes home.</summary>
public sealed partial class WGCathedralStoneSoundSystem : EntitySystem
{
    /// <summary>Seconds between two looks, and before it is home that a stone is first heard, which is where the knock lies in the sound.</summary>
    private const float Every = 0.25f, Before = 1.4f;

    /// <summary>Tiles from which a stone is heard, the most that are heard to start in one look, and the takes there are of each.</summary>
    private const float Reach = 9f;
    private const int Most = 2, Takes = 6;

    /// <summary>How far one has gone before it has left.</summary>
    private const float Loose = 0.02f;

    private static readonly ProtoId<ContentTileDefinition> Grave = "WGFloorCathedralGrave";
    private static readonly AudioParams Quiet = AudioParams.Default.WithVolume(-13f).WithMaxDistance(Reach + 2f).WithReferenceDistance(2f).WithVariation(0.06f);

    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralHymnSystem _hymn = default!;

    private readonly List<(float Distance, Vector2i Tile, bool Up)> _heard = new();
    private double _last;

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var t = WGCathedralBreath.At(_timing.CurTime);
        var last = _last;
        if (t >= last && t < last + Every)
            return;

        _last = t;
        // A new breath, or somebody who has only just come.
        if (t < last || t > last + 2f)
            return;

        var eye = _eyes.CurrentEye.Position;
        if (!_maps.TryGetMap(eye.MapId, out var map) || !TryComp<WGCathedralLayerComponent>(map, out var layer) || !layer.Ground
            || !TryComp<MapGridComponent>(map, out var grid) || !layer.Keeps(WGCathedralChapelKind.CharnelHouse) || _feasts.On?.StonesUp == true || _hymn.Amount > 0.5f)
            return;

        _heard.Clear();
        var grave = _tiles[Grave].TileId;
        foreach (var tile in _maps.GetTilesIntersecting(map.Value, grid, Box2.CenteredAround(eye.Position, new Vector2(Reach * 2f))))
        {
            if (tile.Tile.TypeId != grave)
                continue;

            var distance = (new Vector2(tile.X + 0.5f, tile.Y + 0.5f) - eye.Position).Length();
            if (distance > Reach)
                continue;

            if (Leaves(tile.GridIndices, layer, last, t))
                _heard.Add((distance, tile.GridIndices, true));
            else if (Leaves(tile.GridIndices, layer, t + Before, last + Before))
                _heard.Add((distance, tile.GridIndices, false));
        }

        _heard.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        for (var i = 0; i < Math.Min(Most, _heard.Count); i++)
        {
            var (_, tile, up) = _heard[i];
            _audio.PlayStatic(new SoundPathSpecifier($"/Audio/_WG/Cathedral/Shard/stone_{(up ? "up" : "down")}_{_random.Next(Takes) + 1}.ogg"), Filter.Local(),
                new EntityCoordinates(map.Value, tile.X + 0.5f, tile.Y + 0.5f), false, Quiet);
        }
    }

    /// <summary>Whether a stone lies in its grave at the one moment, and is on its way at the other.</summary>
    private static bool Leaves(Vector2i tile, WGCathedralLayerComponent layer, double lies, double away)
    {
        return WGCathedralStoneOverlay.Out(tile, layer, lies) <= Loose && WGCathedralStoneOverlay.Out(tile, layer, away) > Loose;
    }
}
