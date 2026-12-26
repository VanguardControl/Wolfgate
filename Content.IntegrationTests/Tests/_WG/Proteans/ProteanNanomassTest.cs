using System.Linq;
using System.Numerics;
using Content.Server._WG.Augments;
using Content.Server._WG.Proteans;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Proteans;
using Content.Shared.Atmos;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.FixedPoint;
using Content.Shared.Stacks;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;
using StatusEffectsSystem = Content.Shared.StatusEffectNew.StatusEffectsSystem;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>Nanomass on the seed's battery: upkeep, absorbing and its refusals, feeding, slurry, traces and EMP.</summary>
[TestFixture]
[TestOf(typeof(WGNanomassSystem))]
public sealed class ProteanNanomassTest
{
    private const string Protean = "MobWGProtean";
    private static readonly Robust.Shared.Prototypes.ProtoId<DamageTypePrototype> Blunt = "Blunt";

    /// <summary>Upkeep by game time: a full load lasts about 33 minutes gathered and 16 times that as a puddle.</summary>
    [Test]
    public async Task UpkeepTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var nanomass = entities.System<WGNanomassSystem>();
        const int seconds = 60;

        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            // The test map has no air; vacuum damage would shed mass as slurry.
            entities.System<SharedGodmodeSystem>().EnableGodmode(mob);
            nanomass.SetMass(mob, 100f);
        });

        var gathered = await Drain(pair, timing, () => nanomass.GetMass(mob), seconds);
        var fullLoad = 100f / gathered;
        Assert.That(fullLoad / 60f, Is.InRange(31f, 35f), $"a full load lasts {fullLoad / 60f:F1} minutes, not about 33");

        await server.WaitPost(() =>
        {
            entities.GetComponent<WGNanomassComponent>(mob).Pooled = true;
            nanomass.SetMass(mob, 100f);
        });

        var pooled = await Drain(pair, timing, () => nanomass.GetMass(mob), seconds);
        Assert.That(gathered / pooled, Is.InRange(14f, 18f), "a puddle does not last about 16 times longer");

        await pair.CleanReturnAsync();
    }

    /// <summary>Mass lost per second of game time over about the given number of seconds.</summary>
    private static async Task<float> Drain(Pair.TestPair pair, IGameTiming timing, Func<float> mass, int seconds)
    {
        var startMass = 0f;
        var startTime = TimeSpan.Zero;
        await pair.Server.WaitPost(() =>
        {
            startMass = mass();
            startTime = timing.CurTime;
        });

        await pair.RunTicksSync((int) (seconds * timing.TickRate));

        var drained = 0f;
        await pair.Server.WaitPost(() =>
        {
            drained = (startMass - mass()) / (float) (timing.CurTime - startTime).TotalSeconds;
        });
        return drained;
    }

    [Test]
    public async Task AbsorbTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var stacks = entities.System<SharedStackSystem>();

        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            var ent = (mob, entities.GetComponent<WGNanomassComponent>(mob));
            nanomass.SetMass(mob, 0f);

            // Ten steel sheets fill an empty body; from a stack of thirty, twenty are left.
            var steel = entities.SpawnAttachedTo("SheetSteel", map.GridCoords);
            stacks.SetCount(steel, 30);
            Assert.That(nanomass.TryAbsorb(ent, steel, null), Is.True);
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(100f).Within(0.01f), "ten steel sheets don't fill an empty body");
            Assert.That(stacks.GetCount(steel), Is.EqualTo(20), "the wrong number of sheets was taken");

            var more = entities.SpawnAttachedTo("SheetSteel", map.GridCoords);
            Assert.That(nanomass.TryAbsorb(ent, more, null), Is.False, "a full Protean absorbed more");

            // Each refusal leaves the item whole.
            nanomass.SetMass(mob, 0f);
            var mouse = entities.SpawnAttachedTo("MobMouse", map.GridCoords);
            var card = entities.SpawnAttachedTo("PassengerIDCard", map.GridCoords);
            var paid = entities.SpawnAttachedTo("SheetSteel", map.GridCoords);
            entities.AddComponent<WGAugmentPaidComponent>(paid);
            var box = entities.SpawnAttachedTo("ToolboxMechanical", map.GridCoords);
            var inside = entities.SpawnAttachedTo("SheetSteel", map.GridCoords);
            Assert.That(entities.System<SharedStorageSystem>().Insert(box, inside, out _, playSound: false), Is.True,
                "the toolbox would not take a sheet");

            // Modules and platings are made of steel and glass, so only the refusal keeps them whole.
            var module = entities.SpawnAttachedTo("ModsuitModuleFlashlight", map.GridCoords);
            var plating = entities.SpawnAttachedTo("ModsuitPlatingExternal", map.GridCoords);
            var anchored = entities.SpawnAttachedTo("SheetSteel", map.GridCoords);
            Assert.That(entities.System<SharedTransformSystem>().AnchorEntity(anchored), Is.True, "the sheet would not anchor");
            var fixedSheet = entities.SpawnAttachedTo("SheetSteel", map.GridCoords);
            entities.System<SharedPhysicsSystem>().SetBodyType(fixedSheet, BodyType.Static);

            foreach (var refused in new[] { mouse, card, paid, box, module, plating, anchored, fixedSheet })
            {
                Assert.That(nanomass.TryAbsorb(ent, refused, null), Is.False, $"{entities.ToPrettyString(refused)} was absorbed");
                Assert.That(entities.Deleted(refused) || entities.IsQueuedForDeletion(refused), Is.False,
                    $"{entities.ToPrettyString(refused)} was eaten after a refusal");
            }

            Assert.That(nanomass.GetMass(mob), Is.Zero, "a refusal gave mass");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FeedSlurryTraceEmpTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var proto = server.ProtoMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var damageable = entities.System<DamageableSystem>();
        var status = entities.System<StatusEffectsSystem>();
        var blunt = proto.Index(Blunt);

        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            var ent = (mob, entities.GetComponent<WGNanomassComponent>(mob));
            var feeder = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            nanomass.SetMass(mob, 100f);

            // Damage sheds 0.3 mass a point as slurry, and walking it back returns it.
            damageable.TryChangeDamage(mob, new DamageSpecifier(blunt, 10));
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(100f - 12f * 0.3f).Within(0.01f), "the slurry took the wrong mass");
            var query = entities.EntityQueryEnumerator<WGProteanSlurryComponent>();
            Assert.That(query.MoveNext(out var slurryUid, out var slurry), Is.True, "no slurry was spilled");
            Assert.That(slurry!.Mass, Is.EqualTo(12f * 0.3f).Within(0.01f));
            Assert.That(nanomass.Reclaim((slurryUid, slurry), mob), Is.True);
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(100f).Within(0.01f), "the slurry didn't come back");
            Assert.That(entities.IsQueuedForDeletion(slurryUid), Is.True, "emptied slurry stayed");

            // Fed by someone else, the Protean heals faster for a while; none of it lands at once.
            nanomass.SetMass(mob, 50f);
            var before = entities.GetComponent<DamageableComponent>(mob).TotalDamage;
            var sheet = entities.SpawnAttachedTo("SheetSteel", map.GridCoords);
            Assert.That(nanomass.TryAbsorb(ent, sheet, feeder), Is.True);
            Assert.That(entities.GetComponent<DamageableComponent>(mob).TotalDamage, Is.EqualTo(before), "feeding healed at once");
            Assert.That(ent.Item2.FedUntil - server.Timing.CurTime, Is.EqualTo(ent.Item2.FedTime), "feeding didn't speed up healing");

            // Plasteel leaves Hardened, which eases the fragility. (The full steel stack above filled the body.)
            nanomass.SetMass(mob, 50f);
            var plasteel = entities.SpawnAttachedTo("SheetPlasteel", map.GridCoords);
            Assert.That(nanomass.TryAbsorb(ent, plasteel, null), Is.True);
            Assert.That(status.HasStatusEffect(mob, "WGStatusEffectProteanHardened"), Is.True, "plasteel left no trace");
            var hurt = entities.GetComponent<DamageableComponent>(mob).TotalDamage;
            damageable.TryChangeDamage(mob, new DamageSpecifier(blunt, 10));
            Assert.That(entities.GetComponent<DamageableComponent>(mob).TotalDamage - hurt,
                Is.EqualTo(FixedPoint2.New(12 * 0.8)), "Hardened didn't ease the damage");

            // An EMP burns mass from the body but never drains the seed itself.
            var seed = nanomass.GetSeed(mob)!.Value;
            nanomass.SetMass(mob, 50f);
            var emp = entities.System<SharedEmpSystem>();
            Assert.That(emp.TryEmpEffects(seed, 2_700_000f, TimeSpan.FromSeconds(1)), Is.False, "the seed took an EMP");
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(50f).Within(0.01f));
            emp.TryEmpEffects(mob, 2_700_000f, TimeSpan.FromSeconds(1));
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(40f).Within(0.01f), "a heavy EMP didn't burn 10 mass");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Feeding takes three seconds, like force-feeding a drink, and then a Protean heals three times as fast for a while,
    /// for the usual mass and without waiting out its last hit.
    /// </summary>
    [Test]
    public async Task FeedingTakesTimeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var nanomass = entities.System<WGNanomassSystem>();
        var blunt = server.ProtoMan.Index(Blunt);
        var maps = server.System<SharedMapSystem>();

        EntityUid mob = default;
        EntityUid sheet = default;
        FixedPoint2 hurt = default;
        var start = 0f;
        var fed = 0f;
        await server.WaitPost(() =>
        {
            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            entities.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);

            // Side by side: two mobs on one spot push apart, and moving breaks the feeding.
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            for (var x = -1; x <= 2; x++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), new Tile(plating));
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var feeder = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
            entities.System<SharedGodmodeSystem>().EnableGodmode(feeder);
            sheet = entities.SpawnAttachedTo("SheetSteel1", map.GridCoords);
            Assert.That(entities.System<SharedHandsSystem>().TryPickupAnyHand(feeder, sheet), Is.True, "the feeder couldn't hold the sheet");

            nanomass.SetMass(mob, 50f);
            entities.System<DamageableSystem>().TryChangeDamage(mob, new DamageSpecifier(blunt, 30));
            hurt = entities.GetComponent<DamageableComponent>(mob).TotalDamage;
            foreach (var spill in entities.AllEntities<WGProteanSlurryComponent>().ToList())
                entities.DeleteEntity(spill.Owner); // It would take this back, and hide what healing costs.
            start = nanomass.GetMass(mob);
            entities.GetComponent<WGNanomassComponent>(mob).FedTime = TimeSpan.FromSeconds(5);
            Assert.That(nanomass.StartAbsorb((mob, entities.GetComponent<WGNanomassComponent>(mob)), sheet, feeder), Is.True,
                "feeding didn't start");
        });

        await pair.RunTicksSync((int) (2 * timing.TickRate));
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(sheet) || entities.IsQueuedForDeletion(sheet), Is.False, "the sheet went in before three seconds");
            Assert.That(nanomass.GetMass(mob), Is.LessThan(start), "the mass came before three seconds");
            Assert.That(entities.GetComponent<DamageableComponent>(mob).TotalDamage, Is.EqualTo(hurt), "it should still be waiting out the hit");
        });

        await pair.RunTicksSync((int) (2 * timing.TickRate));
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(sheet) || entities.IsQueuedForDeletion(sheet), Is.True, "the sheet never went in");
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(start + 10f).Within(1.5f), "one sheet should give 10 mass");
            fed = nanomass.GetMass(mob);
        });

        await pair.RunTicksSync((int) (10 * timing.TickRate));
        await server.WaitAssertion(() =>
        {
            var healed = (hurt - entities.GetComponent<DamageableComponent>(mob).TotalDamage).Float();
            Assert.That(healed, Is.InRange(11.5f, 18.5f), "being fed should heal three a second for as long as it lasts, and no longer");
            Assert.That(fed - nanomass.GetMass(mob), Is.GreaterThan(1.5f), "healing costs its mass");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Slurry stays where it fell until five seconds after the last hit, then comes back to a Protean standing on it,
    /// weightless and still as it is, and to one that moves onto it at any speed.
    /// </summary>
    [Test]
    public async Task SlurryComesBackTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var nanomass = entities.System<WGNanomassSystem>();
        var blunt = server.ProtoMan.Index(Blunt);

        EntityUid mob = default;
        WGNanomassComponent comp = null;
        await server.WaitPost(() =>
        {
            // A second spot on the same grid, to move onto.
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            for (var x = 0; x <= 3; x++)
                server.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), new Tile(plating));
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            comp = entities.GetComponent<WGNanomassComponent>(mob);
            nanomass.SetMass(mob, 100f);
            entities.System<DamageableSystem>().TryChangeDamage(mob, new DamageSpecifier(blunt, 10));
        });

        await pair.RunTicksSync((int) (3.5f * timing.TickRate));
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.EntityQuery<WGProteanSlurryComponent>().Count(), Is.EqualTo(1), "the trail was gone within five seconds");
            Assert.That(nanomass.GetMass(mob), Is.LessThan(97f));
        });

        await pair.RunTicksSync((int) (3.5f * timing.TickRate));
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.EntityQuery<WGProteanSlurryComponent>().Any(), Is.False, "slurry under a Protean never came back");
            Assert.That(nanomass.GetMass(mob), Is.GreaterThan(99f));

            // With its own tick held off, only stepping onto it can bring this one back.
            nanomass.SetMass(mob, 50f);
            comp.NextUpdate = timing.CurTime + TimeSpan.FromMinutes(5);
            entities.System<SharedTransformSystem>().SetCoordinates(mob, map.GridCoords.Offset(new Vector2(2.5f, 0.5f)));
            nanomass.SpillSlurry(map.GridCoords.Offset(new Vector2(3.5f, 0.5f)), comp.SlurryPrototype, 5f);
            entities.System<SharedPhysicsSystem>().SetLinearVelocity(mob, new Vector2(1.5f, 0f));
        });

        await pair.RunTicksSync(timing.TickRate);
        await server.WaitAssertion(() =>
        {
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(55f).Within(0.01f), "slurry didn't come back to a slow, weightless Protean");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Anyone can mop slurry up over two seconds, and its mass is gone.</summary>
    [Test]
    public async Task MopSlurryTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var nanomass = entities.System<WGNanomassSystem>();

        EntityUid slurry = default;
        await server.WaitPost(() =>
        {
            var human = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            entities.System<SharedGodmodeSystem>().EnableGodmode(human);
            var mop = entities.SpawnAttachedTo("MopItem", map.GridCoords);
            Assert.That(entities.System<SharedHandsSystem>().TryPickupAnyHand(human, mop), Is.True, "the human couldn't hold the mop");
            slurry = nanomass.SpillSlurry(map.GridCoords, "WGProteanSlurry", 5f);
            entities.System<SharedInteractionSystem>().InteractUsing(human, mop, slurry, map.GridCoords, checkCanInteract: false);
        });

        await pair.RunTicksSync(timing.TickRate);
        await server.WaitAssertion(() => Assert.That(entities.Deleted(slurry), Is.False, "mopping was instant"));
        await pair.RunTicksSync(2 * timing.TickRate);
        await server.WaitAssertion(() => Assert.That(entities.Deleted(slurry), Is.True, "the mop left the slurry"));

        await pair.CleanReturnAsync();
    }

    /// <summary>Absorbing by itself takes about 25 mass a second, carries on until full, and stops when hit.</summary>
    [Test]
    public async Task AbsorbBitesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var nanomass = entities.System<WGNanomassSystem>();
        var stacks = entities.System<SharedStackSystem>();
        var blunt = server.ProtoMan.Index(Blunt);

        EntityUid mob = default;
        EntityUid steel = default;
        Entity<WGNanomassComponent> ent = default;
        await server.WaitPost(() =>
        {
            mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            ent = (mob, entities.GetComponent<WGNanomassComponent>(mob));
            nanomass.SetMass(mob, 0f);
            steel = entities.SpawnAttachedTo("SheetSteel", map.GridCoords);
            stacks.SetCount(steel, 30);
            Assert.That(nanomass.StartAbsorb(ent, steel, null), Is.True, "absorbing didn't start");
        });

        await pair.RunTicksSync((int) (1.5f * timing.TickRate));
        await server.WaitAssertion(() =>
            Assert.That(stacks.GetCount(steel), Is.EqualTo(28), "a bite took more or less than 25 mass allows"));

        await pair.RunTicksSync((int) (5f * timing.TickRate));
        await server.WaitAssertion(() =>
        {
            Assert.That(stacks.GetCount(steel), Is.EqualTo(20), "four bites should fill an empty body with ten sheets");
            Assert.That(nanomass.GetMass(mob), Is.GreaterThan(99f));
            Assert.That(entities.GetComponent<DoAfterComponent>(mob).DoAfters.Values.All(d => d.Completed || d.Cancelled), Is.True,
                "a full Protean went on eating");

            nanomass.SetMass(mob, 10f);
            Assert.That(nanomass.StartAbsorb(ent, steel, null), Is.True);
            entities.System<DamageableSystem>().TryChangeDamage(mob, new DamageSpecifier(blunt, 5));
        });

        await pair.RunTicksSync(2 * timing.TickRate);
        await server.WaitAssertion(() =>
            Assert.That(stacks.GetCount(steel), Is.EqualTo(20), "a hit didn't stop the eating"));

        await pair.CleanReturnAsync();
    }

    /// <summary>A Protean is told once as its mass falls below where healing stops, and again only after recovering.</summary>
    [Test]
    public async Task TooThinToHealTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var nanomass = server.EntMan.System<WGNanomassSystem>();

        await server.WaitAssertion(() =>
        {
            var mob = server.EntMan.SpawnAttachedTo(Protean, map.GridCoords);
            var comp = server.EntMan.GetComponent<WGNanomassComponent>(mob);
            nanomass.SetMass(mob, 31f);
            Assert.That(comp.CannotHeal, Is.False);
            nanomass.SetMass(mob, 29f);
            Assert.That(comp.CannotHeal, Is.True);
            nanomass.SetMass(mob, 40f);
            Assert.That(comp.CannotHeal, Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A carried Protean is parented to its carrier; the slurry it sheds still lands on the grid.</summary>
    [Test]
    public async Task CarriedSlurryTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var damageable = entities.System<DamageableSystem>();
        var transform = entities.System<SharedTransformSystem>();
        var blunt = server.ProtoMan.Index(Blunt);

        await server.WaitAssertion(() =>
        {
            var mob = entities.SpawnAttachedTo(Protean, map.GridCoords);
            var carrier = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            nanomass.SetMass(mob, 100f);

            // CarryingSystem.Carry parents the carried to the carrier; that parenting is set up directly here, clear
            // of the carry do-after and its mass and hand rules.
            transform.SetParent(mob, carrier);
            Assert.That(entities.GetComponent<TransformComponent>(mob).ParentUid, Is.EqualTo(carrier));

            damageable.TryChangeDamage(mob, new DamageSpecifier(blunt, 10));
            var query = entities.EntityQueryEnumerator<WGProteanSlurryComponent>();
            Assert.That(query.MoveNext(out var slurryUid, out _), Is.True, "no slurry was spilled");
            Assert.That(entities.GetComponent<TransformComponent>(slurryUid).ParentUid, Is.EqualTo(map.Grid.Owner),
                "the slurry rides along with the carrier");
        });

        await pair.CleanReturnAsync();
    }
}
