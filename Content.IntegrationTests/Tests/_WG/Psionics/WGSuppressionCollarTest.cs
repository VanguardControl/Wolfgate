using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Counters;
using Content.Server._WG.Psionics.Lab;
using Content.Server.Station.Systems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Counters;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared.Damage.Systems;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Preferences;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>The suppression collar: the lab's settings on one person, who can get out of it, and what its controller may do.</summary>
[TestFixture]
[TestOf(typeof(WGSuppressionCollarSystem))]
public sealed class WGSuppressionCollarTest
{
    private const string Collar = "WGPsionicSuppressionCollar";
    private const string Controller = "WGPsionicCollarController";
    private const string Hush = "WGPsionicHush";
    private const string Loose = "WGTestLooseCollar";

    // The test map has no air to struggle in for a whole minute.
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: WGPsionicSuppressionCollar
  id: WGTestLooseCollar
  components:
  - type: WGSuppressionCollar
    struggleTime: 5
";

    [Test]
    public async Task ACollarWorksOnItsWearerAlone()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var protos = server.ResolveDependency<IPrototypeManager>();
        var psionics = server.System<WGPsionicsSystem>();
        var interference = server.System<WGEsperInterferenceSystem>();
        var collars = server.System<WGSuppressionCollarSystem>();
        var inventory = server.System<InventorySystem>();

        await server.WaitAssertion(() =>
        {
            var esper = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var beside = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var uid = entMan.SpawnAttachedTo(Collar, map.GridCoords);
            var collar = (uid, entMan.GetComponent<WGSuppressionCollarComponent>(uid));
            var psion = psionics.MakePsion(esper, 1, Hush).Value;
            psionics.MakePsion(beside, 1, Hush);
            var drawn = psionics.Listen(esper).Multiplier;

            Assert.That(collar.Item2.StruggleTime, Is.EqualTo(TimeSpan.FromMinutes(1)));
            Assert.That(interference.At(esper, out _), Is.EqualTo(WGEsperInterferenceLevel.Off), "a collar on the floor does something.");
            Assert.That(inventory.TryEquip(beside, esper, uid, "neck", force: true));
            Assert.That(interference.At(esper, out var source), Is.EqualTo(WGEsperInterferenceLevel.Silence));
            Assert.That(source, Is.EqualTo(uid));
            Assert.That(interference.At(beside, out _), Is.EqualTo(WGEsperInterferenceLevel.Off), "a collar reaches past its wearer.");
            Assert.That(interference.Around(esper, out _), Is.EqualTo(WGEsperInterferenceLevel.Off), "a collar counts as a noisy room.");

            psionics.SetHolds(psion, 1);
            Assert.That(psionics.TryCast(psion, Hush, beside, null), Is.False, "a silenced Esper used a power.");
            Assert.That(WGEsperInterference.Allows(WGEsperInterferenceLevel.Silence, protos.Index<WGPsionicPowerPrototype>("WGPsionicBeStill")),
                "going still has to work under any setting.");

            foreach (var level in new[] { WGEsperInterferenceLevel.Dampen, WGEsperInterferenceLevel.Suppress })
            {
                collars.SetLevel(collar, level);
                Assert.That(interference.At(esper, out _), Is.EqualTo(level));
                Assert.That(psionics.Listen(esper).Multiplier, Is.EqualTo(drawn * 0.5f).Within(0.001f), $"{level} doesn't halve the draw.");
            }

            collars.SetLevel(collar, WGEsperInterferenceLevel.Off);
            Assert.That(interference.At(esper, out _), Is.EqualTo(WGEsperInterferenceLevel.Off));
            entMan.DeleteEntity(esper);
            entMan.DeleteEntity(beside);
        });

        // The whine comes from the collar here, where a room's comes from a generator.
        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyTheWearerIsHeldByTheLockAndNotForLong()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var collars = server.System<WGSuppressionCollarSystem>();
        var inventory = server.System<InventorySystem>();
        var verbs = server.System<SharedVerbSystem>();
        var wearer = EntityUid.Invalid;
        var other = EntityUid.Invalid;
        var uid = EntityUid.Invalid;
        WGSuppressionCollarComponent comp = null;

        string[] Verbs(EntityUid user) => verbs.GetLocalVerbs(wearer, user, typeof(EquipmentVerb), force: true).Select(v => v.Text).ToArray();

        await server.WaitAssertion(() =>
        {
            wearer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            other = entMan.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(1f, 0f))); // Apart, or they push each other.
            uid = entMan.SpawnAttachedTo(Loose, map.GridCoords);
            comp = entMan.GetComponent<WGSuppressionCollarComponent>(uid);
            Assert.That(inventory.TryEquip(other, wearer, uid, "neck", force: true));
            Assert.That(inventory.TryUnequip(wearer, "neck"), Is.False, "the wearer slipped a locked collar off.");

            var struggle = server.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().GetString("wg-collar-verb-struggle");
            Assert.That(Verbs(wearer), Is.EqualTo(new[] { struggle }), "the wearer should only be able to struggle.");
            Assert.That(Verbs(other), Has.Length.EqualTo(5).And.No.Member(struggle), "somebody else gets four settings and the lock.");

            Assert.That(inventory.TryUnequip(other, wearer, "neck"), "somebody else couldn't take it off.");
            Assert.That(inventory.TryEquip(other, wearer, uid, "neck", force: true));
            server.System<SharedGodmodeSystem>().EnableGodmode(wearer);
            Assert.That(collars.Struggle((uid, comp), wearer));
        });

        await pair.RunSeconds(3);
        await server.WaitAssertion(() => Assert.That(collars.Wearer(uid), Is.EqualTo(wearer), "the collar came off too soon."));
        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(comp.Locked, Is.False, "the struggle was cut short.");
            Assert.That(collars.Wearer(uid), Is.Null, "struggling didn't get it off.");
            Assert.That(inventory.TryEquip(other, wearer, uid, "neck", force: true));
            Assert.That(inventory.TryUnequip(wearer, "neck"), "an unlocked collar held its wearer.");
            entMan.DeleteEntity(wearer);
            entMan.DeleteEntity(other);
            entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task JudgesStartWithCuffsAndNoCollar()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var judge = server.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, "SecurityGuard", new HumanoidCharacterProfile(), null);
            var transform = server.System<SharedTransformSystem>();
            var carried = new List<string>();
            var items = entMan.AllEntityQueryEnumerator<ItemComponent, MetaDataComponent>();
            while (items.MoveNext(out var item, out _, out var meta))
            {
                if (transform.ContainsEntity(judge, item))
                    carried.Add(meta.EntityPrototype?.ID);
            }

            Assert.That(carried, Does.Contain("WGPsionicDampingCuffs"));
            Assert.That(carried, Has.No.Member(Collar).And.No.Member(Controller), "collars stay with the ASF.");
            entMan.DeleteEntity(judge);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AControllerKeepsItsCollars()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var collars = server.System<WGSuppressionCollarSystem>();
        var inventory = server.System<InventorySystem>();

        await server.WaitAssertion(() =>
        {
            var wearer = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var judge = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);

            Entity<WGSuppressionCollarComponent> NewCollar()
            {
                var uid = entMan.SpawnAttachedTo(Collar, map.GridCoords);
                return (uid, entMan.GetComponent<WGSuppressionCollarComponent>(uid));
            }

            Entity<WGCollarControllerComponent> NewController()
            {
                var uid = entMan.SpawnAttachedTo(Controller, map.GridCoords);
                return (uid, entMan.GetComponent<WGCollarControllerComponent>(uid));
            }

            var first = NewController();
            var second = NewController();
            var collar = NewCollar();
            Assert.That(inventory.TryEquip(judge, wearer, collar, "neck", force: true));
            Assert.That(collars.Link(second, collar, wearer), Is.False, "the wearer linked their own locked collar.");
            Assert.That(collars.Link(first, collar, judge));
            Assert.That(collars.Link(second, collar, judge), Is.False, "a locked collar took a second controller.");

            collars.SetLocked(collar, false);
            Assert.That(collars.Link(second, collar, judge), "an unlocked collar can move to another controller.");
            Assert.That(first.Comp.Collars, Is.Empty);

            var spares = Enumerable.Range(0, 4).Select(_ => NewCollar()).ToArray();
            Assert.That(spares.Select(spare => collars.Link(second, spare, judge)), Is.EqualTo(new[] { true, true, true, false }), "four at most.");

            entMan.DeleteEntity(spares[0]);
            Assert.That(second.Comp.Collars, Has.Count.EqualTo(3), "a collar that is gone still fills the controller.");
            entMan.DeleteEntity(second);
            Assert.That(collar.Comp.Controller, Is.Null, "a collar still answers to a controller that is gone.");

            foreach (var uid in new[] { wearer, judge, first.Owner, spares[1].Owner, spares[2].Owner, spares[3].Owner })
                entMan.DeleteEntity(uid);
        });

        await pair.CleanReturnAsync();
    }
}
