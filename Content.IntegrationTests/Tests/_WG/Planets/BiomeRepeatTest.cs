#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared._WG.Planets;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Parallax.Biomes.Layers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Planets;

/// <summary>Ground that repeats is the same each time over in its tiles, what grows on them and the marks on them. What lies beside it stays as it was.</summary>
[TestFixture]
[TestOf(typeof(WGBiomeRepeatLayer))]
public sealed class BiomeRepeatTest
{
    private const int Seed = 424242;
    private const float From = 40f, Half = 12f;
    private const int Times = 3;
    private static readonly Vector2i Origin = new(1041, -2104);
    private static readonly Vector2i Step = new(-14, 17);
    private static readonly Entity<MapGridComponent>? NoGrid = null;

    /// <summary>What a tile has, and where on it its marks lie.</summary>
    private readonly record struct Terrain(Tile? Tile, string? Entity, string Marks);

    /// <summary>One whose ground is all its own, and one that takes the ground of others in.</summary>
    [TestCase("WGBiomeCathedral")]
    [TestCase("Continental")]
    public async Task EachTimeIsTheSame(string template)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var biome = server.System<SharedBiomeSystem>();
            var plain = server.ProtoMan.Index<BiomeTemplatePrototype>(template).Layers;
            var repeat = new WGBiomeRepeatLayer { Origin = Origin, Step = Step, From = From, Times = Times, Half = Half };
            var layers = plain.Append(repeat).ToList();
            var (moved, other, grown, marked) = (0, 0, 0, 0);
            var wrong = new List<string>();
            for (var x = -100; x <= 40; x++)
            for (var y = -40; y <= 110; y++)
            {
                var tile = Origin + new Vector2i(x, y);
                var source = repeat.Source(tile);
                var got = Sample(biome, layers, tile);
                if (got != Sample(biome, plain, source))
                    wrong.Add($"{new Vector2i(x, y)}: {got}, but {source - Origin} has {Sample(biome, plain, source)}");
                if (source == tile)
                    continue;

                moved++;
                other += got == Sample(biome, plain, tile) ? 0 : 1;
                grown += got.Entity == null ? 0 : 1;
                marked += got.Marks.Length == 0 ? 0 : 1;
            }

            Assert.That(wrong, Is.Empty);
            Assert.That(moved, Is.GreaterThan(1000));
            Assert.That(other, Is.GreaterThan(100), "The ground was the same everywhere as it is.");
            Assert.That(grown + marked, Is.GreaterThan(20), "Nothing grows there, so nothing was tried.");
        });
        await pair.CleanReturnAsync();
    }

    private static Terrain Sample(SharedBiomeSystem biome, List<IBiomeLayer> layers, Vector2i tile)
    {
        if (!biome.TryGetBiomeTile(tile, layers, Seed, NoGrid, out var ground))
            return default;

        biome.TryGetEntity(tile, layers, ground.Value, Seed, NoGrid, out var entity);
        biome.TryGetDecals(tile, layers, Seed, NoGrid, out var decals);
        var marks = decals?.Select(decal => (decal.ID, At: decal.Position - (Vector2) tile)).Select(decal => $"{decal.ID} {decal.At.X:0.00} {decal.At.Y:0.00}");
        return new Terrain(ground, entity, marks == null ? string.Empty : string.Join(", ", marks));
    }
}
