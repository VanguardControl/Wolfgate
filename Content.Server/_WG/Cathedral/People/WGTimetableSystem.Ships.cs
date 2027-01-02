using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Strange;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Planets;
using Content.Shared._WG.Undergrowth;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Parallax.Biomes.Layers;
using Robust.Shared.Map.Components;
using Robust.Shared.Noise;
using Robust.Shared.Serialization.Manager;

namespace Content.Server._WG.Cathedral.People;

/// <summary>Has everybody go round the ships that have come down on their way.</summary>
public sealed partial class WGTimetableSystem
{
    /// <summary>A grid no longer than this is a scrap of something, and no ship.</summary>
    private const float Scrap = 2f;

    /// <summary>Tiles from a ship at which nobody comes out of their line.</summary>
    private const float ByShip = 0.5f;

    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private WGUndergrowthSystem _undergrowth = default!;

    private List<Entity<MapGridComponent>> _ships = new();

    /// <summary>Whether a place, from the middle of the church, is in a ship or right beside her.</summary>
    public static bool InShip(WGTimetableComponent table, Vector2 at)
    {
        foreach (var ship in table.Ships.Values)
        {
            if (ship.Holds(at, ByShip))
                return true;
        }

        return false;
    }

    /// <summary>Looks where every ship on the ground is. As soon as one has come to rest, or one that had is gone, the lines are taken round those that are left.</summary>
    private void MindShips(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer)
    {
        var table = ground.Comp;
        if (table.Bending is { IsCompleted: true } bent)
        {
            table.Bending = null;
            if (bent.IsFaulted)
                Log.Error($"The lines of {ToPrettyString(ground)} could not be taken round its ships: {bent.Exception}");
            else
#pragma warning disable RA0004 // It is done.
                table.Table = bent.Result;
#pragma warning restore RA0004
        }

        _ships.Clear();
        _maps.FindGridsIntersecting(Transform(ground).MapID, Box2.CenteredAround(layer.Centre, new Vector2(layer.Radius * 2.2f)), ref _ships, approx: true, includeMap: false);
        var (ships, rest) = (new Dictionary<EntityUid, WGGroundedShip>(), new Dictionary<EntityUid, WGGroundedShip>());
        foreach (var (uid, grid) in _ships)
        {
            if (Math.Max(grid.LocalAABB.Width, grid.LocalAABB.Height) <= Scrap)
                continue;

            var ship = ships[uid] = new WGGroundedShip(Matrix3x2.CreateTranslation(layer.Centre) * _transform.GetInvWorldMatrix(uid), grid.LocalAABB);
            // The Convoy keeps off the roads by itself, and goes on every few seconds.
            if (HasComp<WGConvoyShipComponent>(uid))
                continue;

            // Whoever goes round one does so as before until she lies still again, though she has lost a wing or been given one.
            var gone = table.Rounded.TryGetValue(uid, out var known);
            if (gone && known.LiesAs(ship))
                rest[uid] = known;
            else if (table.Ships.TryGetValue(uid, out var was) && was.LiesAs(ship))
                rest[uid] = ship;
            else if (gone)
                rest[uid] = known;
        }

        table.Ships = ships;
        if (table.Bending != null || table.Drawn is not { } drawn || CompOrNull<WGCathedralLandComponent>(ground) is not { Plan: { } plan } land
            || rest.Count == table.Rounded.Count && rest.All(ship => table.Rounded.TryGetValue(ship.Key, out var before) && before == ship.Value))
            return;

        table.Rounded = rest;
        if (rest.Count == 0)
        {
            table.Table = drawn;
            return;
        }

        var stands = Rocks(ground, land.Origin);
        table.Bending = Task.Run(() => WGTimetableBuilder.Round(plan, drawn, rest.Values, stands));
    }

    /// <summary>Which tiles of the ash, counted as the plan counts them, have a rock on them or anything else that is in the way. It can be asked on any thread.</summary>
    public Func<Vector2i, bool>? Rocks(EntityUid ground, Vector2i origin)
    {
        if (!TryComp<BiomeComponent>(ground, out var biome))
            return null;

        var (layers, seed) = (biome.Layers, biome.Seed);
        var repeats = layers.OfType<WGBiomeRepeatLayer>().FirstOrDefault();
        var rocks = new List<(FastNoiseLite Noise, float From)>();
        foreach (var layer in layers)
        {
            // What has no noise to it grows on the plan's own tiles, and the plan knows of it.
            if (layer is not BiomeEntityLayer { Threshold: > -1f, Invert: false } grows || grows.Entities.All(_undergrowth.IsUndergrowth))
                continue;

            var noise = new FastNoiseLite();
            _serialization.CopyTo(grows.Noise, ref noise, notNullableOverride: true);
            noise.SetSeed(noise.GetSeed() + seed);
            noise.SetFractalOctaves(noise.GetFractalOctaves());
            rocks.Add((noise, grows.Threshold));
        }

        return tile =>
        {
            var at = repeats?.Source(tile + origin) ?? tile + origin;
            foreach (var (noise, from) in rocks)
            {
                if (noise.GetNoise(at.X, at.Y) >= from)
                    return true;
            }

            return false;
        };
    }
}
