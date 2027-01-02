#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client.IconSmoothing;
using Content.IntegrationTests.Tests._WG.EngineCompat;
using Content.Shared._WG.BitmaskWalls;
using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.Sight;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What the Shard looks like with the eyes shut.</summary>
[TestFixture]
public sealed class CathedralLookTest
{
    /// <summary>Every second look has its sprite and its state. A wall's has one for each way the wall itself joins its neighbours.</summary>
    [Test]
    public async Task EverySecondLookIsThere()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var prototypes = client.ResolveDependency<IPrototypeManager>();
        var resources = client.ResolveDependency<IResourceCache>();
        var factory = client.ResolveDependency<IComponentFactory>();
        await client.WaitAssertion(() =>
        {
            var missing = new List<string>();
            var looks = 0;

            void Has(string whose, ResPath path, string state)
            {
                looks++;
                if (!resources.TryGetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / path, out var sprite))
                    missing.Add($"{whose}: {path}");
                else if (!sprite.RSI.TryGetState(state, out _))
                    missing.Add($"{whose}: {state} in {path}");
            }

            void HasLayers(string whose, IEnumerable<PrototypeLayerData> layers, RSI? own = null, string[]? joins = null)
            {
                foreach (var layer in layers)
                {
                    if (layer.State is not { } state || (layer.RsiPath ?? own?.Path.ToString()) is not { } path)
                    {
                        missing.Add($"{whose}: a layer with nothing in it");
                        continue;
                    }

                    foreach (var join in state.EndsWith('*') ? joins ?? new[] { "0" } : new[] { string.Empty })
                    {
                        Has(whose, new ResPath(path), state.TrimEnd('*') + join);
                    }
                }
            }

            foreach (var what in prototypes.EnumeratePrototypes<EntityPrototype>())
            {
                if (!what.TryComp<WGTwofoldComponent>(out var twofold, factory))
                    continue;

                var own = WGPrototypeRsi.BaseRsi(prototypes, resources, what);
                string[]? joins = null;
                if (what.TryComp<WGSmoothLayerComponent>(out var second, factory))
                    joins = Enumerable.Range(0, second.Variants * 16).Select(join => $"{join / 16}-{join % 16}").ToArray();
                else if (own != null && what.TryComp<IconSmoothComponent>(out var smooth, factory))
                    joins = own.Select(state => state.StateId.Name!).Where(state => state.StartsWith(smooth.StateBase)).Select(state => state[smooth.StateBase.Length..]).ToArray();
                HasLayers(what.ID, twofold.Sung, own, joins);
            }

            foreach (var look in prototypes.EnumeratePrototypes<WGCathedralSungPrototype>())
            {
                foreach (var (tile, sung) in look.Tiles)
                {
                    foreach (var path in sung.Fringe.Append(sung.Sprite))
                    {
                        looks++;
                        if (!resources.TryGetResource<TextureResource>(path, out _))
                            missing.Add($"{tile}: {path}");
                    }

                    sung.Grows.ForEach(plant => Has(tile, plant.RsiPath, plant.RsiState));
                }

                look.Hair.ForEach(hair => Has("hair", hair.RsiPath, hair.RsiState));
                look.Outfits.ForEach(outfit => HasLayers("an outfit", outfit));
                HasLayers("a beadle's coat", look.Steward);
            }

            foreach (var feast in prototypes.EnumeratePrototypes<WGCathedralFeastPrototype>())
            {
                HasLayers(feast.ID, feast.WornSung);
            }

            Assert.That(looks, Is.GreaterThan(100));
            Assert.That(missing, Is.Empty, string.Join("; ", missing.Take(40)));
        });
        await pair.CleanReturnAsync();
    }
}
