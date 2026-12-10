using System.Numerics;
using Content.Server._WG.Proteans;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Proteans;
using Content.Shared.ActionBlocker;
using Content.Shared.Atmos;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Players;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>A worn Protean driving its host: taking a downed body, asking and being offered, the cost, and every way it ends.</summary>
[TestFixture]
[TestOf(typeof(WGProteanWornSystem))]
public sealed class ProteanControlTest
{
    private const string Protean = "MobWGProtean";

    private sealed record Rig(EntityUid Mob, EntityUid Host, EntityUid ProteanMind, EntityUid? HostMind);

    /// <summary>Who has the test player, if anyone; everyone else gets a mind with no player.</summary>
    private enum Player
    {
        None,
        Protean,
        Host,
    }

    /// <summary>
    /// A Protean worn by a human on breathable plating, with a full load of mass. Both have minds; the host is in
    /// godmode unless <paramref name="hurtHost"/>, the Protean unless <paramref name="hurtProtean"/>.
    /// </summary>
    private static async Task<Rig> Spawn(Pair.TestPair pair, Player player = Player.None, bool hurtHost = false, bool hurtProtean = false)
    {
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var minds = entities.System<SharedMindSystem>();
        EntityUid mob = default, host = default, proteanMind = default;
        EntityUid? hostMind = null;
        await server.WaitPost(() =>
        {
            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            entities.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
            var maps = entities.System<SharedMapSystem>();
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            for (var x = -3; x <= 3; x++)
            for (var y = -3; y <= 3; y++)
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), new Tile(plating));

            mob = entities.SpawnEntity(Protean, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            host = entities.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            var godmode = entities.System<SharedGodmodeSystem>();
            if (!hurtProtean)
                godmode.EnableGodmode(mob);
            if (!hurtHost)
                godmode.EnableGodmode(host);

            if (player != Player.None)
                minds.WipeMind(pair.Player!.ContentData()?.Mind);

            proteanMind = minds.CreateMind(player == Player.Protean ? pair.Player!.UserId : null, "Protean").Owner;
            minds.TransferTo(proteanMind, mob);
            if (player != Player.Protean)
            {
                hostMind = minds.CreateMind(player == Player.Host ? pair.Player!.UserId : null, "Host").Owner;
                minds.TransferTo(hostMind.Value, host);
            }
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            entities.System<WGNanomassSystem>().SetMass(mob, 100f);
            Assert.That(entities.System<WGProteanWornSystem>().TryWear(mob, host), "the Protean wouldn't go on");
        });
        return new Rig(mob, host, proteanMind, hostMind);
    }

    private static EntityUid? Visiting(IEntityManager entities, EntityUid? mind)
    {
        return mind == null ? null : entities.GetComponent<MindComponent>(mind.Value).VisitingEntity;
    }

    private static void TakeControl(IEntityManager entities, EntityUid mob)
    {
        var ev = new WGProteanControlActionEvent { Performer = mob };
        entities.EventBus.RaiseLocalEvent(mob, ev);
        Assert.That(ev.Handled, "the control action should be taken");
    }

    /// <summary>A critical host's body moves and uses its hands for the Protean; its own mind waits in a passenger.</summary>
    [Test]
    public async Task CriticalHostTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var blocker = entities.System<ActionBlockerSystem>();
        var standing = entities.System<StandingStateSystem>();
        var (mob, host, proteanMind, hostMind) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            entities.System<MobStateSystem>().ChangeMobState(host, MobState.Critical);
            Assert.That(blocker.CanMove(host), Is.False, "a critical host can't move by itself");

            TakeControl(entities, mob);
            var wrench = entities.SpawnEntity("Wrench", entities.GetComponent<TransformComponent>(host).Coordinates);
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanControlledComponent>(host), "the Protean should be driving");
                Assert.That(Visiting(entities, proteanMind), Is.EqualTo(host), "the Protean's mind should visit the host");
                Assert.That(Visiting(entities, hostMind) is { } seat && entities.HasComponent<WGProteanPassengerComponent>(seat),
                    "the host's mind should wait in a passenger");
                Assert.That(blocker.CanMove(host), "the driven body should move");
                Assert.That(blocker.CanInteract(host, null), "the driven body should use its hands");
                Assert.That(blocker.CanPickup(host, wrench), "the driven body should pick things up");
                Assert.That(blocker.CanSpeak(host), Is.False, "the Protean can't make a downed host talk");
                Assert.That(standing.IsDown(host), Is.False, "the driven body should stand");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A dead host still walks for the Protean, at about half speed, and can't use its hands.</summary>
    [Test]
    public async Task DeadHostWalksSlowerTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var blocker = entities.System<ActionBlockerSystem>();
        var mobState = entities.System<MobStateSystem>();
        var (mob, host, _, _) = await Spawn(pair);
        var critSpeed = 0f;

        await server.WaitAssertion(() =>
        {
            mobState.ChangeMobState(host, MobState.Critical);
            TakeControl(entities, mob);
            critSpeed = entities.GetComponent<MovementSpeedModifierComponent>(host).SprintSpeedModifier;

            mobState.ChangeMobState(host, MobState.Dead);
            var deadSpeed = entities.GetComponent<MovementSpeedModifierComponent>(host).SprintSpeedModifier;
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanControlledComponent>(host), "the Protean keeps hold when its host dies");
                Assert.That(entities.HasComponent<WGProteanWornComponent>(mob), "the Protean stays on a dead host");
                Assert.That(blocker.CanMove(host), "a dead body still walks for the Protean");
                Assert.That(blocker.CanInteract(host, null), Is.False, "a dead body's hands don't work");
                Assert.That(deadSpeed, Is.EqualTo(critSpeed * 0.5f).Within(0.05f), "a dead body walks at half speed");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Releasing returns both minds to their bodies and lays a downed host back down.</summary>
    [Test]
    public async Task ReleaseTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, host, proteanMind, hostMind) = await Spawn(pair, Player.Protean);

        await server.WaitAssertion(() =>
        {
            var session = pair.Player!;
            Assert.That(session.AttachedEntity, Is.EqualTo(mob));
            entities.System<MobStateSystem>().ChangeMobState(host, MobState.Dead);
            TakeControl(entities, mob);
            Assert.That(session.AttachedEntity, Is.EqualTo(host), "the Protean's player should be in the host's body");

            entities.EventBus.RaiseLocalEvent(host, new WGProteanReleaseControlActionEvent { Performer = host });
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanControlledComponent>(host), Is.False);
                Assert.That(session.AttachedEntity, Is.EqualTo(mob), "the Protean's player should be back in the Protean");
                Assert.That(Visiting(entities, proteanMind), Is.Null);
                Assert.That(Visiting(entities, hostMind), Is.Null, "the host's mind should be back in their body");
                Assert.That(entities.System<ActionBlockerSystem>().CanMove(host), Is.False, "a dead host can't move by itself again");
                Assert.That(entities.System<StandingStateSystem>().IsDown(host), "a dead host lies back down");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The Protean asks an awake host, who says yes, waits inside as a passenger and takes their body back.</summary>
    [Test]
    public async Task AskAcceptAndTakeBackTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var (mob, host, proteanMind, _) = await Spawn(pair, Player.Host);

        await server.WaitAssertion(() =>
        {
            var session = pair.Player!;
            Assert.That(session.AttachedEntity, Is.EqualTo(host));
            TakeControl(entities, mob);
            Assert.That(entities.HasComponent<WGProteanControlledComponent>(host), Is.False, "an awake host is asked first");
            var ask = worn.OpenAsk(mob);
            Assert.That(ask, Is.Not.Null, "the host should be asked");

            ask!.HandleMessage(new WGProteanAskEuiMessage(true));
            Assert.Multiple(() =>
            {
                Assert.That(entities.TryGetComponent(host, out WGProteanControlledComponent? controlled) && controlled.Consented,
                    "a yes should hand over the body");
                Assert.That(Visiting(entities, proteanMind), Is.EqualTo(host));
                Assert.That(session.AttachedEntity is { } seat && entities.HasComponent<WGProteanPassengerComponent>(seat),
                    "the host's player should wait inside as a passenger");
                Assert.That(entities.System<ActionBlockerSystem>().CanSpeak(session.AttachedEntity!.Value), Is.False,
                    "the passenger can't speak");
            });

            var passenger = session.AttachedEntity!.Value;
            entities.EventBus.RaiseLocalEvent(passenger, new WGProteanTakeBackActionEvent { Performer = passenger });
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanControlledComponent>(host), Is.False, "the host should have their body back");
                Assert.That(session.AttachedEntity, Is.EqualTo(host), "the host's player should be back in their body");
                Assert.That(Visiting(entities, proteanMind), Is.Null);
            });
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.EntityQuery<WGProteanPassengerComponent>(), Is.Empty, "the passenger should be gone");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A host offers their body; the Protean's player says yes and lands in it.</summary>
    [Test]
    public async Task OfferTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var (mob, host, _, _) = await Spawn(pair, Player.Protean);

        await server.WaitAssertion(() =>
        {
            var offer = new WGProteanOfferControlActionEvent { Performer = host };
            entities.EventBus.RaiseLocalEvent(host, offer);
            Assert.That(offer.Handled, "the host's offer should go out");
            var ask = worn.OpenAsk(mob);
            Assert.That(ask, Is.Not.Null, "the Protean should be asked");

            ask!.HandleMessage(new WGProteanAskEuiMessage(true));
            Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(host), "the Protean's player should drive the host");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Driving costs mass, a share of the host's damage lands on the Protean, and running thin lets go.</summary>
    [Test]
    public async Task RiskTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var (mob, host, _, _) = await Spawn(pair, hurtHost: true, hurtProtean: true);
        var before = 0f;

        await server.WaitAssertion(() =>
        {
            var worn = entities.GetComponent<WGProteanWornComponent>(mob);
            Assert.That(entities.System<WGProteanWornSystem>().TryStartControl((mob, worn), true));
            before = nanomass.GetMass(mob);
        });

        await pair.RunSeconds(4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(before - nanomass.GetMass(mob), Is.GreaterThanOrEqualTo(0.3f),
                "driving an awake host costs at least 0.1 a second on top of upkeep");

            var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
            var dealt = entities.System<DamageableSystem>().TryChangeDamage(host, new DamageSpecifier(blunt, 10));
            var hostDamage = dealt?.GetTotal().Float() ?? 0f;
            Assert.That(hostDamage, Is.GreaterThan(0f), "the host should be hurt");
            var proteanDamage = entities.GetComponent<DamageableComponent>(mob).TotalDamage.Float();
            Assert.That(proteanDamage, Is.GreaterThan(0f), "a share of the host's damage should land on the Protean");
            Assert.That(proteanDamage, Is.LessThan(hostDamage), "only a share");

            nanomass.SetMass(mob, 3f);
        });

        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGProteanControlledComponent>(host), Is.False, "running thin lets go of the body");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A downed host costs more to drive than an awake one.</summary>
    [Test]
    public async Task DownedUpkeepTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var (mob, host, _, _) = await Spawn(pair);
        var before = 0f;

        await server.WaitAssertion(() =>
        {
            entities.System<MobStateSystem>().ChangeMobState(host, MobState.Critical);
            TakeControl(entities, mob);
            before = nanomass.GetMass(mob);
        });

        await pair.RunSeconds(4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(before - nanomass.GetMass(mob), Is.GreaterThanOrEqualTo(0.9f), "a downed host costs 0.3 a second to drive");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Collapsing lets go of the body before the seed drops.</summary>
    [Test]
    public async Task CollapseEndsControlTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, host, proteanMind, hostMind) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            entities.System<MobStateSystem>().ChangeMobState(host, MobState.Critical);
            TakeControl(entities, mob);
            Assert.That(entities.System<WGProteanCollapseSystem>().TryCollapse(mob), "the Protean should collapse");
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanControlledComponent>(host), Is.False);
                Assert.That(Visiting(entities, proteanMind), Is.Null, "the Protean's mind should be back in it");
                Assert.That(Visiting(entities, hostMind), Is.Null, "the host's mind should be back in their body");
                Assert.That(entities.GetComponent<MindComponent>(proteanMind).OwnedEntity, Is.EqualTo(mob));
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Leaving the host, or the host being deleted, ends control and keeps each mind with its own body.</summary>
    [Test]
    public async Task LeaveEndsControlTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var (mob, host, proteanMind, hostMind) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            entities.System<MobStateSystem>().ChangeMobState(host, MobState.Critical);
            TakeControl(entities, mob);
            worn.Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanControlledComponent>(host), Is.False);
                Assert.That(Visiting(entities, proteanMind), Is.Null);
                Assert.That(Visiting(entities, hostMind), Is.Null);
            });
        });

        var (mob2, host2, proteanMind2, _) = await Spawn(pair);
        await server.WaitAssertion(() =>
        {
            entities.System<MobStateSystem>().ChangeMobState(host2, MobState.Critical);
            TakeControl(entities, mob2);
            entities.DeleteEntity(host2);
            Assert.Multiple(() =>
            {
                Assert.That(entities.Deleted(mob2), Is.False, "the Protean should survive its host");
                Assert.That(Visiting(entities, proteanMind2), Is.Null);
                Assert.That(entities.GetComponent<MindComponent>(proteanMind2).OwnedEntity, Is.EqualTo(mob2));
            });
        });

        await pair.CleanReturnAsync();
    }
}
