using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Lattice;
using Content.Server._WG.Proteans;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.Proteans;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Actions;
using Content.Shared.Atmos;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Movement.Systems;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Shuttles.Components;
using Content.Shared.UserInterface;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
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

            mob = entities.SpawnAttachedTo(Protean, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            host = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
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

    /// <summary>On its own a Protean has steady and caustic shots, and leaving a host never leaves it a charged one.</summary>
    [Test]
    public async Task OwnShotModesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entities = pair.Server.EntMan;
        var (mob, host, map) = await Spawn(pair, "WGPatternSecurity", wear: false);
        var worn = entities.System<WGProteanWornSystem>();
        var abilities = entities.GetComponent<WGProteanAbilitiesComponent>(mob);

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(Cycle(entities, mob), Is.EqualTo(WGProteanShot.Caustic), "steady should go on to caustic");
            Assert.That(Cycle(entities, mob), Is.EqualTo(WGProteanShot.Steady), "unworn, caustic goes back to steady");

            Assert.That(worn.TryWear(mob, host), "the Protean wouldn't go on");
            Cycle(entities, mob);
            Assert.That(Cycle(entities, mob), Is.EqualTo(WGProteanShot.Stun), "worn, security plates charge the stun shot");
            worn.Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            Assert.That(abilities.Shot, Is.EqualTo(WGProteanShot.Steady), "a charged shot needs a host");

            Cycle(entities, mob);
            var action = entities.System<SharedActionsSystem>().GetActions(mob)
                .Single(a => entities.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID == "ActionWGProteanOwnShot");
            var before = entities.System<WGNanomassSystem>().GetMass(mob);
            var shot = new WGProteanShotActionEvent { Performer = mob, Target = map.GridCoords.Offset(new Vector2(4.5f, 0.5f)), Action = (action.Id, action.Comp) };
            entities.EventBus.RaiseLocalEvent(mob, shot);
            Assert.That(shot.Handled, "a caustic shot should fire unworn");
            Assert.That(before - entities.System<WGNanomassSystem>().GetMass(mob), Is.EqualTo(5f).Within(0.01f), "a caustic shot costs 5");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A pistol fires clean; a heavy gun sheds mass by what it fires; one too thin to spare it can't fire.</summary>
    [Test]
    public async Task RecoilTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entities = pair.Server.EntMan;
        var (mob, _, map) = await Spawn(pair, wear: false);
        var nanomass = entities.System<WGNanomassSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            SelfBeforeGunShotEvent Fire(string proto, string ammo)
            {
                var gun = entities.SpawnAttachedTo(proto, map.GridCoords);
                var round = entities.SpawnAttachedTo(ammo, map.GridCoords.Offset(new Vector2(-2f, 0f)));
                IShootable shootable = entities.TryGetComponent(round, out CartridgeAmmoComponent cartridge) ? cartridge : entities.EnsureComponent<AmmoComponent>(round);
                var ev = new SelfBeforeGunShotEvent(mob, (gun, entities.GetComponent<GunComponent>(gun)),
                    new List<(EntityUid? Entity, IShootable Shootable)> { (round, shootable) });
                entities.EventBus.RaiseLocalEvent(mob, ev);
                entities.DeleteEntity(round);
                entities.DeleteEntity(gun);
                return ev;
            }

            float Cost(string proto, string ammo)
            {
                nanomass.SetMass(mob, 100f);
                Assert.That(Fire(proto, ammo).Cancelled, Is.False, $"{proto} should fire");
                return 100f - nanomass.GetMass(mob);
            }

            Assert.Multiple(() =>
            {
                Assert.That(Cost("WeaponPistolViper", "Cartridge556x45mmFMJ"), Is.Zero.Within(0.01f), "a pistol shouldn't cost mass");
                Assert.That(entities.EntityQuery<WGProteanSlurryComponent>().Any(), Is.False);
                Assert.That(Cost("WeaponRifleNtsfLtr", "Cartridge556x45mmFMJ"), Is.EqualTo(0.92f).Within(0.02f), "5.56 does 23");
                Assert.That(Cost("WeaponRifleBurner", "Cartridge127x99mm"), Is.EqualTo(2.6f).Within(0.02f), "12.7 mm does 65, and its damage to walls doesn't count");
                Assert.That(Cost("WeaponSniperMosin", "Bullet762x54mmRFMJ"), Is.EqualTo(2.7f).Within(0.02f), "the gun's own modifier counts");
                Assert.That(Cost("WeaponEnergyShotgun", "BulletLaserSpread"), Is.EqualTo(3.2f).Within(0.02f), "five pellets of 16 add up");
                Assert.That(Cost("WeaponLaserCarbine", "RedMediumLaser"), Is.EqualTo(0.88f).Within(0.02f), "a beam counts like a bullet");
                Assert.That(Cost("WeaponRifleNtsfLtr", "Bullet556x45mmRubber"), Is.EqualTo(0.25f).Within(0.01f), "rubber still costs the least a heavy gun can");
                Assert.That(Cost("WeaponLauncherChinaLake", "Bullet40mmGrenadeFlash"), Is.EqualTo(3f).Within(0.01f), "a grenade costs a flat 3");
                var splatter = entities.AllEntities<WGProteanSlurryComponent>().ToList();
                var transform = entities.System<SharedTransformSystem>();
                Assert.That(splatter, Is.Not.Empty, "the recoil should splatter slurry");
                foreach (var spill in splatter)
                {
                    var away = (transform.GetWorldPosition(spill.Owner) - transform.GetWorldPosition(mob)).Length();
                    Assert.That(away, Is.InRange(0.9f, 3.5f), "it should land a few steps away, not underfoot");
                }

                var spilled = splatter.Sum(s => s.Comp.Mass);
                nanomass.SetMass(mob, 100f);
                Fire("WeaponRifleBurner", "Cartridge127x99mm");
                Assert.That(entities.EntityQuery<WGProteanSlurryComponent>().Sum(c => c.Mass) - spilled, Is.EqualTo(2.6f).Within(0.02f), "all of it should land somewhere");
            });

            nanomass.SetMass(mob, 1f);
            Assert.That(Fire("WeaponRifleBurner", "Cartridge127x99mm").Cancelled, "a Protean too thin to spare the mass shouldn't fire");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Food goes in for a trace of mass; fed by someone else, it speeds up no healing.</summary>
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
            var apple = entities.SpawnAttachedTo("FoodApple", map.GridCoords);
            Assert.That(nanomass.TryAbsorb(ent, apple, host), "the Protean should eat the apple");
            Assert.That(nanomass.GetMass(mob), Is.EqualTo(50.5f).Within(0.01f), "food gives half a point of mass");
            Assert.That(ent.Item2.FedUntil, Is.EqualTo(TimeSpan.Zero), "food shouldn't speed up healing");
        });

        await pair.CleanReturnAsync();
    }

    private static bool UseConsole(IEntityManager entities, EntityUid mob, EntityUid console)
    {
        var ev = new WGProteanConsoleActionEvent { Performer = mob, Target = console };
        entities.EventBus.RaiseLocalEvent(mob, ev);
        return ev.Handled;
    }

    /// <summary>A console stays open while the host stands at it, closes when they walk off, and answers to the Protean's own ID.</summary>
    [Test]
    public async Task ConsoleAccessTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entities = pair.Server.EntMan;
        var (mob, host, map) = await Spawn(pair);
        var ui = entities.System<SharedUserInterfaceSystem>();
        EntityUid console = default;
        Enum key = null;

        await pair.Server.WaitAssertion(() =>
        {
            console = entities.SpawnAttachedTo("ComputerCrewMonitoring", map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
            key = entities.GetComponent<ActivatableUIComponent>(console).Key;
            entities.GetComponent<ApcPowerReceiverComponent>(console).NeedsPower = false;
            entities.System<AccessReaderSystem>().SetAccesses(console, entities.EnsureComponent<AccessReaderComponent>(console), new List<ProtoId<AccessLevelPrototype>> { "Captain" });
            entities.EnsureComponent<ActivatableUIRequiresAccessComponent>(console);
        });
        await pair.RunSeconds(1f); // Power is worked out every half a second.

        await pair.Server.WaitAssertion(() =>
        {
            var inventory = entities.System<InventorySystem>();
            void GiveCard(EntityUid to)
            {
                Assert.That(inventory.SpawnItemInSlot(to, "id", "PassengerIDCard", true, true), "the card should go on");
                Assert.That(inventory.TryGetSlotEntity(to, "id", out var card));
                entities.System<SharedAccessSystem>().TrySetTags(card!.Value, new List<ProtoId<AccessLevelPrototype>> { "Captain" });
            }

            GiveCard(host);
            Assert.That(UseConsole(entities, mob, console), Is.False, "the host's ID shouldn't open it for the Protean");
            Assert.That(ui.IsUiOpen(console, key, mob), Is.False);

            GiveCard(mob);
            Assert.That(UseConsole(entities, mob, console), "the Protean's own ID should open it");
        });

        await pair.RunSeconds(1.5f);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(ui.IsUiOpen(console, key, mob), "it should still be open a second later");
            entities.System<SharedTransformSystem>().SetCoordinates(host, map.GridCoords.Offset(new Vector2(4.5f, 0.5f)));
        });
        await pair.RunSeconds(1f);
        await pair.Server.WaitAssertion(() => Assert.That(ui.IsUiOpen(console, key, mob), Is.False, "it should close when the host walks off"));
        await pair.CleanReturnAsync();
    }

    /// <summary>What the Protean has open on its host's own body stays open too; that is how a rider runs a Protean host's suit.</summary>
    [Test]
    public async Task HostItemStaysOpenTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entities = pair.Server.EntMan;
        var (mob, host, _) = await Spawn(pair);
        var ui = entities.System<SharedUserInterfaceSystem>();
        EntityUid pda = default;
        Enum key = null;

        await pair.Server.WaitAssertion(() =>
        {
            var inventory = entities.System<InventorySystem>();
            Assert.That(inventory.SpawnItemInSlot(host, "id", "PassengerPDA", true, true), "the PDA should go on");
            Assert.That(inventory.TryGetSlotEntity(host, "id", out var worn));
            pda = worn!.Value;
            key = entities.GetComponent<ActivatableUIComponent>(pda).Key;
            Assert.That(entities.System<SharedInteractionSystem>().IsAccessible(mob, pda), Is.False, "what it hasn't open stays out of reach");
            ui.OpenUi(pda, key, mob);
        });
        await pair.RunSeconds(1.5f);
        await pair.Server.WaitAssertion(() => Assert.That(ui.IsUiOpen(pda, key, mob), "it should still be open a second later"));
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A locked helm refuses; an open one takes the Protean as its pilot and turns the ship, until the host walks off.
    /// Played from a client, which checks the window's range for itself.
    /// </summary>
    [Test]
    public async Task HelmTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var entities = pair.Server.EntMan;
        var (mob, host, map) = await Spawn(pair);
        await pair.Server.WaitPost(() => pair.Server.PlayerMan.SetAttachedEntity(pair.Player, mob));
        var grid = map.Grid.Owner;
        EntityUid helm = default;

        await pair.Server.WaitAssertion(() =>
        {
            helm = entities.SpawnAttachedTo("ComputerShuttle", map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
            entities.GetComponent<ApcPowerReceiverComponent>(helm).NeedsPower = false;
            SetLocked(true);
            entities.EnsureComponent<ShuttleComponent>(grid).AngularThrust = 2f / entities.GetComponent<PhysicsComponent>(grid).InvI;
        });
        await pair.RunSeconds(1f); // Power is worked out every half a second.

        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(UseConsole(entities, mob, helm), Is.False, "a locked helm should refuse");
            Assert.That(entities.HasComponent<PilotComponent>(mob), Is.False, "a refused Protean shouldn't be its pilot");

            SetLocked(false);
            Assert.That(UseConsole(entities, mob, helm), "an unlocked helm should open");
            Assert.That(entities.GetComponent<PilotComponent>(mob).Console, Is.EqualTo(helm), "the Protean should be its pilot");
            entities.GetComponent<PilotComponent>(mob).HeldButtons = ShuttleButtons.RotateLeft;
        });

        await pair.RunSeconds(1.5f);
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(entities.System<SharedUserInterfaceSystem>().IsUiOpen(helm, ShuttleConsoleUiKey.Key, mob), "the helm should still be open");
            Assert.That(entities.GetComponent<PilotComponent>(mob).Console, Is.EqualTo(helm), "the Protean should still be its pilot");
            Assert.That(MathF.Abs(entities.GetComponent<PhysicsComponent>(grid).AngularVelocity), Is.GreaterThan(0.1f), "the ship should turn");
            entities.System<SharedTransformSystem>().SetCoordinates(host, map.GridCoords.Offset(new Vector2(4.5f, 0.5f)));
        });
        await pair.RunSeconds(1f);
        await pair.Server.WaitAssertion(() => Assert.That(entities.HasComponent<PilotComponent>(mob), Is.False, "walking off should take it off the helm"));
        await pair.CleanReturnAsync();

        // The ship's lock, which every helm on it answers to.
        void SetLocked(bool locked)
        {
#pragma warning disable RA0002
            entities.EnsureComponent<ShipGridLockComponent>(grid).Locked = locked;
#pragma warning restore RA0002
        }
    }

    /// <summary>A worn Protean opens a console its host stands at, and not one across the room.</summary>
    [Test]
    public async Task ConsoleTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entities = pair.Server.EntMan;
        var (mob, _, map) = await Spawn(pair);
        var ui = entities.System<SharedUserInterfaceSystem>();
        EntityUid near = default, far = default;

        await pair.Server.WaitAssertion(() =>
        {
            near = entities.SpawnAttachedTo("ComputerCrewMonitoring", map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
            far = entities.SpawnAttachedTo("ComputerCrewMonitoring", map.GridCoords.Offset(new Vector2(5.5f, 0.5f)));
            Assert.That(UseConsole(entities, mob, near), Is.False, "a console without power shouldn't open");
            entities.GetComponent<ApcPowerReceiverComponent>(near).NeedsPower = false;
            entities.GetComponent<ApcPowerReceiverComponent>(far).NeedsPower = false;
        });
        await pair.RunSeconds(1f); // Power is worked out every half a second.

        await pair.Server.WaitAssertion(() =>
        {
            var key = entities.GetComponent<ActivatableUIComponent>(near).Key!;

            var refused = new WGProteanConsoleActionEvent { Performer = mob, Target = far };
            entities.EventBus.RaiseLocalEvent(mob, refused);
            Assert.That(refused.Handled, Is.False, "a console across the room shouldn't open");

            var opened = new WGProteanConsoleActionEvent { Performer = mob, Target = near };
            entities.EventBus.RaiseLocalEvent(mob, opened);
            Assert.That(opened.Handled, "the console at the host should open");
            Assert.That(ui.IsUiOpen(near, key, mob), "the Protean should have the console open");
            Assert.That(UseConsole(entities, mob, near), "using it again should close it");
            Assert.That(ui.IsUiOpen(near, key, mob), Is.False);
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
