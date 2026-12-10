using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Lattice;
using Content.Server._WG.Proteans;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Atmos;
using Content.Shared.Damage.Systems;
using Content.Shared.Maps;
using Content.Shared.UserInterface;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>
/// The owner's calls of 2026-12-10: shot modes and plates, heavy guns' recoil, food for a trace of mass, consoles from a
/// host's back, and the Coda's weaker hold on a Protean and its host.
/// </summary>
[TestFixture]
[TestOf(typeof(WGProteanAbilitiesSystem))]
public sealed class ProteanCallsTest
{
    private const string Protean = "MobWGProtean";

    private sealed record Rig(EntityUid Mob, EntityUid Host, TestMapData Map);

    /// <summary>A Protean in the given plates and a human on breathable plating, both in godmode, with full mass.</summary>
    private static async Task<Rig> Spawn(Pair.TestPair pair, string plates = "", bool wear = true)
    {
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        EntityUid mob = default, host = default;
        await server.WaitPost(() =>
        {
            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            entities.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
            var maps = entities.System<SharedMapSystem>();
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            for (var x = -3; x <= 6; x++)
            for (var y = -3; y <= 3; y++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), new Tile(plating));

            mob = entities.SpawnEntity(Protean, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            host = entities.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var godmode = entities.System<SharedGodmodeSystem>();
            godmode.EnableGodmode(mob);
            godmode.EnableGodmode(host);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            entities.System<WGNanomassSystem>().SetMass(mob, 100f);
            if (plates != "")
            {
                var harness = entities.System<WGProteanHarnessSystem>().GetHarness(mob)!.Value.Owner;
                Assert.That(entities.System<ModSuitSystem>().TryReplate((harness, entities.GetComponent<ModSuitComponent>(harness)), plates, out var refusal),
                    $"the harness wouldn't take {plates}: {refusal}");
            }

            if (wear)
                Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host), "the Protean wouldn't go on");
        });
        return new Rig(mob, host, map);
    }

    private static WGProteanShot Cycle(IEntityManager entities, EntityUid mob)
    {
        entities.EventBus.RaiseLocalEvent(mob, new WGProteanShotModeActionEvent { Performer = mob });
        return entities.GetComponent<WGProteanAbilitiesComponent>(mob).Shot;
    }

    /// <summary>Standard plates cycle past caustic straight back to heavy; police plates can charge the stun shot.</summary>
    [Test]
    public async Task ShotModesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entities = pair.Server.EntMan;
        var standard = await Spawn(pair);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(Cycle(entities, standard.Mob), Is.EqualTo(WGProteanShot.Caustic), "steady should go on to caustic");
            Assert.That(Cycle(entities, standard.Mob), Is.EqualTo(WGProteanShot.Heavy), "standard plates can't charge a stun shot");
        });
        await pair.CleanReturnAsync();

        await using var pair2 = await PoolManager.GetServerClient();
        entities = pair2.Server.EntMan;
        var police = await Spawn(pair2, "WGPatternSecurity");
        await pair2.Server.WaitAssertion(() =>
        {
            Assert.That(Cycle(entities, police.Mob), Is.EqualTo(WGProteanShot.Caustic));
            Assert.That(Cycle(entities, police.Mob), Is.EqualTo(WGProteanShot.Stun), "security plates should charge the stun shot");
        });
        await pair2.CleanReturnAsync();
    }

    /// <summary>A pistol fires clean; a two-handed gun sheds mass as slurry; one too thin to spare it can't fire.</summary>
    [Test]
    public async Task RecoilTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entities = pair.Server.EntMan;
        var (mob, _, map) = await Spawn(pair, wear: false);
        var nanomass = entities.System<WGNanomassSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            SelfBeforeGunShotEvent Fire(string proto)
            {
                var gun = entities.SpawnEntity(proto, map.GridCoords);
                var ev = new SelfBeforeGunShotEvent(mob, (gun, entities.GetComponent<GunComponent>(gun)),
                    new List<(EntityUid? Entity, IShootable Shootable)> { (null, new AmmoComponent()) });
                entities.EventBus.RaiseLocalEvent(mob, ev);
                return ev;
            }

            var before = nanomass.GetMass(mob);
            Assert.That(Fire("WeaponPistolViper").Cancelled, Is.False);
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(before).Within(0.01f), "a pistol shouldn't cost mass");

            Assert.That(Fire("WeaponEnergyShotgun").Cancelled, Is.False);
            Assert.That(before - nanomass.GetMass(mob), Is.EqualTo(3f).Within(0.01f), "a two-handed gun costs 3 mass a shot");
            Assert.That(entities.EntityQuery<WGProteanSlurryComponent>().Any(), "the recoil should splatter slurry");

            nanomass.SetMass(mob, 1f);
            Assert.That(Fire("WeaponEnergyShotgun").Cancelled, "a Protean too thin to spare the mass shouldn't fire");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Food goes in for a trace of mass; fed by someone else, it banks no healing.</summary>
    [Test]
    public async Task FoodTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entities = pair.Server.EntMan;
        var (mob, host, map) = await Spawn(pair, wear: false);
        var nanomass = entities.System<WGNanomassSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            nanomass.SetMass(mob, 50f);
            var ent = (mob, entities.GetComponent<WGNanomassComponent>(mob));
            var apple = entities.SpawnEntity("FoodApple", map.GridCoords);
            Assert.That(nanomass.TryAbsorb(ent, apple, host), "the Protean should eat the apple");
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(50.5f).Within(0.01f), "food gives half a point of mass");
            Assert.That(ent.Item2.Digesting, Is.Zero, "food shouldn't bank feeding's healing");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A worn Protean opens a console its host stands at, and not one across the room.</summary>
    [Test]
    public async Task ConsoleTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entities = pair.Server.EntMan;
        var (mob, _, map) = await Spawn(pair);
        var ui = entities.System<SharedUserInterfaceSystem>();
        EntityUid near = default;

        await pair.Server.WaitAssertion(() =>
        {
            near = entities.SpawnEntity("ComputerCrewMonitoring", map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
            var far = entities.SpawnEntity("ComputerCrewMonitoring", map.GridCoords.Offset(new Vector2(5.5f, 0.5f)));
            var key = entities.GetComponent<ActivatableUIComponent>(near).Key!;

            var refused = new WGProteanConsoleActionEvent { Performer = mob, Target = far };
            entities.EventBus.RaiseLocalEvent(mob, refused);
            Assert.That(refused.Handled, Is.False, "a console across the room shouldn't open");

            var opened = new WGProteanConsoleActionEvent { Performer = mob, Target = near };
            entities.EventBus.RaiseLocalEvent(mob, opened);
            Assert.That(opened.Handled, "the console at the host should open");
            Assert.That(ui.IsUiOpen(near, key, mob), "the Protean should have the console open");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The Coda has less hold on a Protean, and some of that passes to the host it is worn by.</summary>
    [Test]
    public async Task DriftResistTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entities = pair.Server.EntMan;
        var (mob, host, _) = await Spawn(pair);

        await pair.Server.WaitAssertion(() =>
        {
            var own = new WGDriftResistEvent(1f);
            entities.EventBus.RaiseLocalEvent(mob, ref own);
            Assert.That(own.Multiplier, Is.EqualTo(0.6f).Within(0.01f), "a Protean should feel 60% of the Drift");

            var worn = new WGDriftResistEvent(1f);
            entities.EventBus.RaiseLocalEvent(host, ref worn);
            Assert.That(worn.Multiplier, Is.LessThan(0.9f).And.GreaterThan(0.5f), "the host should keep some Drift off");
        });

        await pair.CleanReturnAsync();
    }
}
