#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Proteans;
using Content.Server.Database;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Proteans;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>
/// Staff can give, take and restore a character's bonded suit and clear its starvations, and can set a Protean's mass,
/// collapse and rebuild it, put it on someone and take it off, end its shape, and pull or put back a staple.
/// </summary>
[TestFixture]
[TestOf(typeof(WGProteanStaffSystem))]
public sealed class ProteanStaffTest
{
    private const string Protean = "MobWGProtean";
    private const string BondedHarness = "WGBondedHarness";
    private static readonly ProtoId<ModPatternPrototype> Engineer = "WGPatternEngineer";
    private static readonly ProtoId<ModPatternPrototype> Volta = "WGPatternVolta";

    private static async Task<bool> Run(TestPair pair, Func<Task<bool>> work)
    {
        Task<bool>? task = null;
        await pair.Server.WaitPost(() => task = work());
        await PoolManager.WaitUntil(pair.Server, () => task!.IsCompleted, maxTicks: 300);
        Assert.That(task!.IsCompletedSuccessfully, $"It failed: {task.Exception}");
        return task.Result;
    }

    [Test]
    public async Task SuitTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var db = server.ResolveDependency<IServerDbManager>();
        var suits = server.EntMan.System<WGBondedSuitSystem>();
        var user = new NetUserId(Guid.NewGuid());
        var owner = new WGBondedSuitOwner(user, 0);
        await db.InitPrefsAsync(user, HumanoidCharacterProfile.DefaultWithSpecies("Human"), default);

        async Task<WGBondedSuit> Stored() => ((HumanoidCharacterProfile) (await db.GetPlayerPreferencesAsync(user, default))!.Characters[0]).BondedSuit;

        Task<bool> Do(WGBondedSuitStaffAction action, params ProtoId<ModPatternPrototype>[] plates)
        {
            return Run(pair, () => suits.Staff(owner, action, plates.ToList(), "a test"));
        }

        Assert.That(await Do(WGBondedSuitStaffAction.Restore), Is.False, "nothing was lost");
        Assert.That(await Do(WGBondedSuitStaffAction.Give, Engineer, Volta));
        var given = await Stored();
        Assert.Multiple(() =>
        {
            Assert.That(given.Owned);
            Assert.That(given.OwnedPlates, Is.EqualTo(new[] { Engineer, Volta }));
            Assert.That(given.Found, "what staff give can't be sold");
            Assert.That(given.FoundPlates, Is.EqualTo(new[] { Engineer, Volta }));
        });
        Assert.That(await Do(WGBondedSuitStaffAction.Give, Engineer), Is.False, "they have it already");

        Assert.That(await Do(WGBondedSuitStaffAction.Take, Volta));
        Assert.That((await Stored()).OwnedPlates, Is.EqualTo(new[] { Engineer }));
        Assert.That(await Do(WGBondedSuitStaffAction.Take));
        Assert.That((await Stored()).Owned, Is.False);
        Assert.That(await Do(WGBondedSuitStaffAction.Restore));
        var restored = await Stored();
        Assert.Multiple(() =>
        {
            Assert.That(restored.Owned);
            Assert.That(restored.OwnedPlates, Is.EqualTo(new[] { Engineer }));
        });

        restored.Neglect = 2;
        await db.SaveCharacterSlotAsync(user, HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBondedSuit(restored), 0);
        Assert.That(await Do(WGBondedSuitStaffAction.Clear));
        Assert.That((await Stored()).Neglect, Is.Zero);

        await server.WaitAssertion(() =>
        {
            Assert.That(suits.ParsePlates("engineer, WGPatternVolta", out var unknown), Is.EqualTo(new[] { Engineer, Volta }));
            Assert.That(unknown, Is.Empty);
            suits.ParsePlates("sofa", out unknown);
            Assert.That(unknown, Is.EqualTo(new[] { "sofa" }));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BodyTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var staff = entities.System<WGProteanStaffSystem>();
        var nanomass = entities.System<WGNanomassSystem>();
        var inventory = entities.System<InventorySystem>();
        EntityUid protean = default, host = default, bag = default;

        await server.WaitPost(() =>
        {
            protean = entities.SpawnAttachedTo(Protean, map.GridCoords);
            host = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            bag = entities.SpawnAttachedTo("ClothingBackpack", map.GridCoords);
            Assert.That(inventory.TryEquip(host, bag, "back", silent: true, force: true));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(staff.Do(null, WGProteanStaffAction.Mass, protean, 55f));
            Assert.That(nanomass.GetMass(protean), Is.EqualTo(55f).Within(0.5f));

            Assert.That(staff.Do(null, WGProteanStaffAction.Collapse, protean));
            var seed = entities.GetComponent<WGProteanDormantComponent>(protean).Seed;
            Assert.That(staff.Do(null, WGProteanStaffAction.Ride, protean, host: host), Is.False, "a collapsed one can't ride");
            Assert.That(staff.ProteanOf(seed), Is.EqualTo(protean), "its seed stands for it");
            Assert.That(staff.Do(null, WGProteanStaffAction.Rebuild, seed));
            Assert.That(entities.HasComponent<WGProteanDormantComponent>(protean), Is.False);

            Assert.That(staff.Do(null, WGProteanStaffAction.Ride, protean, host: host), "it should go on over their bag");
            Assert.That(entities.GetComponent<WGProteanWornComponent>(protean).Host, Is.EqualTo(host));
            Assert.That(entities.Deleted(bag), Is.False);
            Assert.That(staff.Do(null, WGProteanStaffAction.Release, host), Is.False, "nobody is driving");
            Assert.That(staff.Do(null, WGProteanStaffAction.Eject, host));
            Assert.That(entities.HasComponent<WGProteanWornComponent>(protean), Is.False);
            Assert.That(inventory.TryGetSlotEntity(host, "back", out var back) && back == bag, "their bag should be back on");

            nanomass.SetMass(protean, 100f);
            var forms = entities.System<WGProteanFormsSystem>();
            var puddle = forms.TryPuddle((protean, entities.GetComponent<WGProteanFormsComponent>(protean)));
            Assert.That(puddle, Is.Not.Null);
            Assert.That(staff.Do(null, WGProteanStaffAction.Shape, puddle!.Value));
            Assert.That(staff.Do(null, WGProteanStaffAction.Shape, protean), Is.False, "it is in its own shape again");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A pulled staple can be put back: a bonded harness in the same plates, whatever became of the one freed.</summary>
    [Test]
    public async Task StapleTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var staff = entities.System<WGProteanStaffSystem>();
        EntityUid harness = default, mob = default;

        await server.WaitPost(() =>
        {
            harness = entities.SpawnAttachedTo(BondedHarness, map.GridCoords);
            mob = entities.GetComponent<WGProteanHarnessComponent>(harness).Protean!.Value;
            Assert.That(entities.System<WGProteanBondedSystem>().TrySetPattern(harness, Engineer));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(staff.Do(null, WGProteanStaffAction.Staple, harness), Is.False, "it is still in");
            Assert.That(staff.Do(null, WGProteanStaffAction.Unstaple, harness));
            Assert.That(entities.HasComponent<WGProteanBondedComponent>(mob), Is.False);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(staff.Do(null, WGProteanStaffAction.Staple, mob));
            Assert.That(entities.Deleted(mob), "the freed one is gone");
            var back = entities.EntityQuery<WGProteanBondedHarnessComponent, ModSuitComponent>().ToList();
            Assert.That(back, Has.Count.EqualTo(1));
            Assert.That(back[0].Item2.Pattern, Is.EqualTo(Engineer));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Every action has its words.</summary>
    [Test]
    public async Task StringsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var loc = pair.Server.ResolveDependency<ILocalizationManager>();
        await pair.Server.WaitAssertion(() =>
        {
            var keys = new List<string> { "wg-protean-staff-verb-pick", "wg-protean-staff-plates-give", "wg-protean-staff-plates-take" };
            foreach (var action in Enum.GetValues<WGProteanStaffAction>())
            {
                keys.Add($"wg-protean-staff-verb-{WGProteanStaffSystem.Word(action)}");
                keys.Add($"wg-protean-staff-fail-{WGProteanStaffSystem.Word(action)}");
            }

            keys.AddRange(Enum.GetNames<WGBondedSuitStaffAction>().Select(name => $"wg-protean-staff-verb-suit-{name.ToLowerInvariant()}"));
            Assert.Multiple(() =>
            {
                foreach (var key in keys)
                {
                    Assert.That(loc.HasString(key), $"{key} is missing");
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
