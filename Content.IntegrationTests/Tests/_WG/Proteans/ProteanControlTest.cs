using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.Wolfmed.Overlays;
using Content.Client.UserInterface.Systems.Chat;
using Content.Server._WG.Proteans;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Chat.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Starlight.CollectiveMind;
using Content.Shared._WG.Proteans;
using Content.Shared._WG.RMCCore.Stun;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Atmos;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Players;
using Content.Shared.Speech.Muting;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using ClientChatManager = Content.Client.Chat.Managers.IChatManager;

namespace Content.IntegrationTests.Tests._WG.Proteans;

/// <summary>A worn Protean driving its host: taking a downed body, asking and being offered, the cost, and every way it ends.</summary>
[TestFixture]
[TestOf(typeof(WGProteanWornSystem))]
public sealed class ProteanControlTest
{
    private const string Protean = "MobWGProtean";
    private const string Gauge = "WGProteanMass";
    private const string ThinGauge = "WGProteanMassLow";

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

            mob = entities.SpawnAttachedTo(Protean, map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
            host = entities.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0.5f)));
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
            var wrench = entities.SpawnAttachedTo("Wrench", entities.GetComponent<TransformComponent>(host).Coordinates);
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

            // The same button, which came along to the body it took.
            var actions = entities.System<SharedActionsSystem>();
            var control = actions.GetActions(host).Single(a => entities.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID == "ActionWGProteanControl");
            Assert.That(control.Comp.Toggled, "it should be lit while it drives");
            Assert.That(control.Comp.CheckConsciousness, Is.False, "and work from a dead body");
            entities.EventBus.RaiseLocalEvent(host, new WGProteanControlActionEvent { Performer = host });
            Assert.That(actions.GetActions(host).Any(a => a.Id == control.Id), Is.False, "the host isn't left with it");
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
                Assert.That(entities.TryGetComponent(host, out WGProteanControlledComponent controlled) && controlled.Consented,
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

    /// <summary>
    /// A host asleep in bed is taken at once, and the Protean walks, uses hands, sees and talks with the body without
    /// waking them: not by getting up, nor by the body's own hand or Wake action. Waking ends it.
    /// </summary>
    [Test]
    public async Task SleepingHostTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var blocker = entities.System<ActionBlockerSystem>();
        var sleep = entities.System<SleepingSystem>();
        var worn = entities.System<WGProteanWornSystem>();
        var (mob, host, proteanMind, hostMind) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            entities.EnsureComponent<StunnedComponent>(host);
            entities.EnsureComponent<KnockedDownComponent>(host);
            Assert.That(worn.IsDown(host), Is.False, "a trip or a stun doesn't count as down");
            entities.RemoveComponent<StunnedComponent>(host);
            entities.RemoveComponent<KnockedDownComponent>(host);

            var bed = entities.SpawnAttachedTo("Bed", entities.GetComponent<TransformComponent>(host).Coordinates);
            Assert.That(entities.System<SharedBuckleSystem>().TryBuckle(host, host, bed), "the host should get into bed");
            Assert.That(sleep.TrySleeping(host), "the host should fall asleep");
        });

        // A body can't leave a bed in the moment after getting in.
        await pair.RunSeconds(1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(worn.IsDown(host), "a sleeper counts as down");
            Assert.That(blocker.CanMove(host), Is.False, "a sleeper can't move");

            TakeControl(entities, mob);
            var wrench = entities.SpawnAttachedTo("Wrench", entities.GetComponent<TransformComponent>(host).Coordinates);
            var sleeping = entities.GetComponent<SleepingComponent>(host);
            Assert.Multiple(() =>
            {
                Assert.That(entities.GetComponent<WGProteanControlledComponent>(host).Consented, Is.False, "nobody asked them");
                Assert.That(Visiting(entities, proteanMind), Is.EqualTo(host));
                Assert.That(blocker.CanMove(host), "the driven sleeper should move");
                Assert.That(blocker.CanInteract(host, null), "the driven sleeper should use its hands");
                Assert.That(blocker.CanPickup(host, wrench), "the driven sleeper should pick things up");
                Assert.That(blocker.CanSpeak(host), "the Protean should talk with a sleeper's mouth");
                Assert.That(entities.GetComponent<BlindableComponent>(host).IsBlind, Is.False, "the Protean should see");
                Assert.That(entities.System<StandingStateSystem>().IsDown(host), Is.False, "the driven body should be on its feet");
                Assert.That(sleep.TryWaking((host, sleeping), user: host), Is.False, "the body can't shake itself awake");
                Assert.That(entities.System<SharedActionsSystem>().TryGetActionData(sleeping.WakeAction, out var wake) && !wake.Enabled,
                    "the Wake action isn't the Protean's to use");
            });
        });

        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<SleepingComponent>(host), "driving the body shouldn't wake the host");
            Assert.That(entities.HasComponent<WGProteanControlledComponent>(host), "the Protean keeps hold while they sleep");
            Assert.That(sleep.TryWaking(host), "the host should wake");
        });

        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<WGProteanControlledComponent>(host), Is.False, "waking should end control");
                Assert.That(Visiting(entities, proteanMind), Is.Null);
                Assert.That(Visiting(entities, hostMind), Is.Null, "the host should be back in their body");
                Assert.That(blocker.CanMove(host), "the host should be able to move again");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Letting go of a knocked-out host puts every hold of the knockout back; a real stun holds the driver too.</summary>
    [Test]
    public async Task KnockedOutHostTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var blocker = entities.System<ActionBlockerSystem>();
        var (mob, host, _, _) = await Spawn(pair, hurtHost: true);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.System<RMCSizeStunSystem>().TryKnockOut(host, TimeSpan.FromMinutes(5)), "the host should be knocked out");
            TakeControl(entities, mob);
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<ForcedSleepingComponent>(host), "the host stays knocked out");
                Assert.That(blocker.CanMove(host), "the knocked-out body should move");
                Assert.That(blocker.CanInteract(host, null), "the knocked-out body should use its hands");
                Assert.That(entities.GetComponent<BlindableComponent>(host).IsBlind, Is.False, "the Protean should see");
            });
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            entities.System<SharedStunSystem>().TryStun(host, TimeSpan.FromSeconds(30), true);
            Assert.That(blocker.CanMove(host), Is.False, "a stun lands on a driven body");
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(blocker.CanMove(host), Is.False, "and stays until it runs out");
            entities.System<WGProteanWornSystem>().EndControl(host);
            Assert.Multiple(() =>
            {
                Assert.That(entities.HasComponent<StunnedComponent>(host));
                Assert.That(entities.HasComponent<KnockedDownComponent>(host));
                Assert.That(entities.HasComponent<MutedComponent>(host));
                Assert.That(entities.GetComponent<BlindableComponent>(host).IsBlind, "the host is out cold again");
                Assert.That(entities.System<StandingStateSystem>().IsDown(host), "the host lies back down");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A lent body that falls asleep stays lent and keeps moving, asleep and awake.</summary>
    [Test]
    public async Task LentBodySleepsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var blocker = entities.System<ActionBlockerSystem>();
        var sleep = entities.System<SleepingSystem>();
        var (mob, host, _, _) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            var worn = entities.GetComponent<WGProteanWornComponent>(mob);
            Assert.That(entities.System<WGProteanWornSystem>().TryStartControl((mob, worn), true));
            Assert.That(sleep.TrySleeping(host));
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<SleepingComponent>(host));
            Assert.That(blocker.CanMove(host), "the Protean keeps the sleeping body moving");
            Assert.That(sleep.TryWaking(host));
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGProteanControlledComponent>(host), "a lent body stays lent when its owner wakes");
            Assert.That(blocker.CanMove(host));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Succumb, Last words and their Wolfmed counterparts are kept from the driver and given back to the host.</summary>
    [Test]
    public async Task CriticalActionsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var (mob, host, _, _) = await Spawn(pair);
        EntityUid? late = null;

        string[] Critical() => entities.System<SharedActionsSystem>().GetActions(host)
            .Select(a => entities.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID)
            .Where(id => id is "ActionCritSuccumb" or "ActionCritLastWords" or "WGActionWolfmedSuccumb")
            .ToArray();

        await server.WaitAssertion(() =>
        {
            // A wound host has these taken off its list; other bodies keep them.
            entities.EnsureComponent<MobStateActionsComponent>(host).Actions = new Dictionary<MobState, List<string>>
            {
                [MobState.Critical] = new() { "ActionCritSuccumb", "ActionCritLastWords" },
            };
            entities.System<MobStateSystem>().ChangeMobState(host, MobState.Critical);
            Assert.That(Critical(), Has.Length.EqualTo(2), "a critical body is given its actions");

            TakeControl(entities, mob);
            Assert.That(Critical(), Is.Empty, "the Protean shouldn't see them");
            Assert.That(entities.System<SharedActionsSystem>().AddAction(host, ref late, "WGActionWolfmedSuccumb"));
        });

        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(Critical(), Is.Empty, "nor one the body is given while driven");
            entities.System<WGProteanWornSystem>().EndControl(host);
            Assert.That(Critical(), Is.EquivalentTo(new[] { "ActionCritSuccumb", "ActionCritLastWords", "WGActionWolfmedSuccumb" }),
                "a host still critical should have them back");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The Protean's own client isn't shown its critical or dead host's dying screen.</summary>
    [Test]
    public async Task DownedViewHiddenTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var client = pair.Client;
        var (mob, host, _, _) = await Spawn(pair, Player.Protean);

        async Task Drives(MobState state)
        {
            await pair.RunTicksSync(10);
            await client.WaitAssertion(() =>
            {
                var local = client.AttachedEntity!.Value;
                Assert.Multiple(() =>
                {
                    Assert.That(client.EntMan.GetComponent<MobStateComponent>(local).CurrentState, Is.EqualTo(state));
                    Assert.That(client.EntMan.System<WGProteanControlledSystem>().HidesDownedView(local), "the dying view should be hidden");
                    Assert.That(client.EntMan.System<WolfmedExplanationCardSystem>().ShowsCard(local), Is.False);
                    Assert.That(client.EntMan.System<WolfmedDyingEffectsSystem>().OwnsDeadScreen, Is.False);
                });
            });
        }

        await server.WaitAssertion(() =>
        {
            entities.System<MobStateSystem>().ChangeMobState(host, MobState.Critical);
            TakeControl(entities, mob);
        });
        await Drives(MobState.Critical);

        await server.WaitPost(() => entities.System<MobStateSystem>().ChangeMobState(host, MobState.Dead));
        await Drives(MobState.Dead);

        await server.WaitPost(() => entities.System<WGProteanWornSystem>().EndControl(host));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(client.EntMan.System<WGProteanControlledSystem>().HidesDownedView(client.EntMan.GetEntity(entities.GetNetEntity(host))), Is.False,
                "the host's own view comes back with their body");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Which end of the private line the test client is on.</summary>
    public enum Ear
    {
        Host,
        Protean,
        Bystander,
    }

    /// <summary>
    /// A worn Protean and its host hear each other and themselves down the line, whoever is driving; someone beside them
    /// hears nothing of it. The host's plain speech goes down it only while they are inside.
    /// </summary>
    [Test]
    public async Task InsideLineTest([Values] Ear ear, [Values] bool driven)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var minds = entities.System<SharedMindSystem>();
        var chat = entities.System<ChatSystem>();
        var dummies = await server.AddDummySessions(2);
        var (mob, host, proteanMind, hostMind) = await Spawn(pair);

        await server.WaitPost(() =>
        {
            minds.WipeMind(pair.Player!.ContentData()?.Mind);
            var bystander = entities.SpawnAttachedTo("MobHuman", entities.GetComponent<TransformComponent>(host).Coordinates);
            var bystanderMind = minds.CreateMind(null, "Bystander").Owner;
            minds.TransferTo(bystanderMind, bystander);

            var user = pair.Player!.UserId;
            minds.SetUserId(proteanMind, ear == Ear.Protean ? user : dummies[0].UserId);
            minds.SetUserId(hostMind!.Value, ear == Ear.Host ? user : dummies[1].UserId);
            if (ear == Ear.Bystander)
                minds.SetUserId(bystanderMind, user);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<CollectiveMindComponent>(host), "the host should be given the line");
            Assert.That(entities.HasComponent<CollectiveMindComponent>(mob), "and so should the Protean");
            if (!driven)
                return;

            entities.System<MobStateSystem>().ChangeMobState(host, MobState.Critical);
            TakeControl(entities, mob);
        });
        await pair.RunTicksSync(10);

        // A pooled client still holds the chat of the last test that used it.
        await pair.Client.WaitPost(() => pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History.Clear());

        // Plain speech from a passenger, the + channel from anyone else; then the same typed by the test client.
        await server.WaitPost(() =>
        {
            if (driven)
            {
                chat.TrySendInGameICMessage(Visiting(entities, hostMind)!.Value, "lanterns", InGameICChatType.Speak, ChatTransmitRange.Normal);
                chat.TrySendInGameICMessage(host, "+ harbour", InGameICChatType.CollectiveMind, ChatTransmitRange.Normal);
                return;
            }

            chat.TrySendInGameICMessage(host, "+ lanterns", InGameICChatType.CollectiveMind, ChatTransmitRange.Normal);
            chat.TrySendInGameICMessage(mob, "+ harbour", InGameICChatType.CollectiveMind, ChatTransmitRange.Normal);
            chat.TrySendInGameICMessage(host, "meadow", InGameICChatType.Speak, ChatTransmitRange.Normal);
        });
        await pair.RunTicksSync(10);
        if (ear != Ear.Bystander)
        {
            var channel = ear == Ear.Host && driven ? ChatSelectChannel.Local : ChatSelectChannel.CollectiveMind;
            await pair.Client.WaitPost(() => pair.Client.ResolveDependency<ClientChatManager>().SendMessage("kettle", channel));
            await pair.RunTicksSync(10);
        }

        await pair.Client.WaitAssertion(() =>
        {
            var history = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History;
            bool Heard(string word) => history.Any(h => h.Msg.Message.Contains(word, StringComparison.OrdinalIgnoreCase));
            Assert.Multiple(() =>
            {
                Assert.That(Heard("lanterns"), Is.EqualTo(ear != Ear.Bystander), "the host");
                Assert.That(Heard("harbour"), Is.EqualTo(ear != Ear.Bystander), "the Protean");
                Assert.That(Heard("kettle"), Is.EqualTo(ear != Ear.Bystander), "the client's own message");
                if (ear == Ear.Bystander)
                    Assert.That(Heard("meadow"), Is.Not.EqualTo(driven), "a host in their own body still speaks aloud");
                Assert.That(history.Where(h => h.Msg.Message.Contains("lanterns", StringComparison.OrdinalIgnoreCase)
                    || h.Msg.Message.Contains("kettle", StringComparison.OrdinalIgnoreCase)).All(h => h.Msg.Channel == ChatChannel.CollectiveMind),
                    "all of it goes down the line, none of it aloud");
            });
        });

        await server.WaitAssertion(() =>
        {
            var worn = entities.System<WGProteanWornSystem>();
            worn.EndControl(host);
            Assert.That(entities.HasComponent<CollectiveMindComponent>(host), "the line outlasts control");
            worn.Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            Assert.That(entities.HasComponent<CollectiveMindComponent>(host), Is.False, "it closes when the Protean leaves");
            Assert.That(entities.HasComponent<CollectiveMindComponent>(mob), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A host's own hivemind gives up the bare + while a Protean is worn and has it back after.</summary>
    [Test]
    public async Task HivemindReturnsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var worn = entities.System<WGProteanWornSystem>();
        var (mob, host, _, _) = await Spawn(pair);

        await server.WaitAssertion(() =>
        {
            worn.Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            entities.System<CollectiveMindUpdateSystem>().AddCollectiveMind(host, "Binary", true);
            Assert.That(worn.TryWear(mob, host));

            var mind = entities.GetComponent<CollectiveMindComponent>(host);
            Assert.That(mind.DefaultChannel?.Id, Is.EqualTo("WGProteanInside"), "a bare + reaches the Protean");
            Assert.That(mind.Channels, Has.Count.EqualTo(2), "their own is still there by its key");

            worn.Leave((mob, entities.GetComponent<WGProteanWornComponent>(mob)));
            Assert.That(mind.DefaultChannel?.Id, Is.EqualTo("Binary"));
            Assert.That(mind.Channels, Has.Count.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A driver's gauge and warnings are on the host's body: what hurts its own body (once in five seconds, and not the
    /// damage it shares), getting low, an EMP and running thin. The gauge goes when it lets go.
    /// </summary>
    [Test]
    public async Task DriverWarningsTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var nanomass = entities.System<WGNanomassSystem>();
        var alerts = entities.System<AlertsSystem>();
        var loc = server.ResolveDependency<ILocalizationManager>();
        var popups = pair.Client.System<ProteanPopupProbeSystem>();
        var (mob, host, _, _) = await Spawn(pair, Player.Protean, hurtHost: true, hurtProtean: true);

        void Hurt(EntityUid body) => entities.System<DamageableSystem>()
            .TryChangeDamage(body, new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 5));

        // Every one of them shown on the body the player is in.
        async Task AssertTold(string key, int times)
        {
            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() =>
            {
                var line = loc.GetString(key).Split('{')[0];
                var told = popups.Received.Where(p => p.Message.Contains(line)).ToList();
                Assert.That(told, Has.Count.EqualTo(times), $"{key}. Received: {string.Join(" | ", popups.Received.Select(p => p.Message))}");
                Assert.That(told.All(p => p.Uid == entities.GetNetEntity(host)), $"{key} belongs on the host's body");
            });
        }

        await server.WaitAssertion(() =>
        {
            // A new test map's pressure hurts for a moment, which would use up the one warning in five seconds.
            entities.RemoveComponent<BarotraumaComponent>(mob);
            entities.RemoveComponent<BarotraumaComponent>(host);
            Assert.That(alerts.IsShowingAlert(host, Gauge), Is.False);
            Assert.That(entities.System<WGProteanWornSystem>().TryStartControl((mob, entities.GetComponent<WGProteanWornComponent>(mob)), true));
            Assert.That(alerts.IsShowingAlert(host, Gauge), "the driver's gauge should come with them");
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitPost(popups.Start);

        await server.WaitPost(() => Hurt(host));
        await AssertTold("wg-protean-away-hurt", 0);
        await server.WaitPost(() =>
        {
            Hurt(mob);
            Hurt(mob);
        });
        await AssertTold("wg-protean-away-hurt", 1);

        await server.WaitPost(() => nanomass.SetMass(mob, 14f));
        await pair.RunSeconds(2.5f);
        await pair.Client.WaitAssertion(() =>
            Assert.That(popups.Received.Count(p => p.Message.Contains("much longer") && p.Uid == entities.GetNetEntity(host)), Is.EqualTo(1),
                "a driver this low is warned once"));

        await server.WaitPost(() =>
        {
            var pulse = new EmpPulseEvent(1000f, false, false, TimeSpan.FromSeconds(1), null);
            entities.EventBus.RaiseLocalEvent(mob, ref pulse);
        });
        await AssertTold("wg-protean-emp-light", 1);

        await server.WaitAssertion(() =>
        {
            nanomass.SetMass(mob, 3f);
            Assert.That(alerts.IsShowingAlert(host, ThinGauge), "running thin shows there too");
        });
        await AssertTold("wg-protean-mass-starving", 1);
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.HasComponent<WGProteanControlledComponent>(host), Is.False, "running thin lets go");
            Assert.That(alerts.IsShowingAlert(host, ThinGauge) || alerts.IsShowingAlert(host, Gauge), Is.False, "the gauge goes with the driver");
            Assert.That(alerts.IsShowingAlert(mob, ThinGauge));
        });

        await pair.Client.WaitPost(popups.Stop);
        await pair.CleanReturnAsync();
    }

    /// <summary>Refused because there is too little of the Protean, each of them is told in their own words, names filled in.</summary>
    [Test]
    public async Task ThinRefusalTest([Values] bool offered)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var loc = server.ResolveDependency<ILocalizationManager>();
        var popups = pair.Client.System<ProteanPopupProbeSystem>();
        var (mob, host, _, _) = await Spawn(pair, offered ? Player.Host : Player.Protean);
        var expected = string.Empty;

        await pair.Client.WaitPost(popups.Start);
        await server.WaitPost(() =>
        {
            entities.System<WGNanomassSystem>().SetMass(mob, 3f);
            if (offered)
                entities.EventBus.RaiseLocalEvent(host, new WGProteanOfferControlActionEvent { Performer = host });
            else
                entities.EventBus.RaiseLocalEvent(mob, new WGProteanControlActionEvent { Performer = mob });

            expected = offered
                ? loc.GetString("wg-protean-control-offer-thin", ("protean", Identity.Entity(mob, entities)))
                : loc.GetString("wg-protean-control-thin", ("host", Identity.Entity(host, entities)));
        });
        await pair.RunTicksSync(10);

        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(expected, Does.Not.Contain("$"));
            Assert.That(popups.Received.Select(p => p.Message), Does.Contain(expected));
        });

        await pair.Client.WaitPost(popups.Stop);
        await pair.CleanReturnAsync();
    }

    /// <summary>A driver knits its host's wounds from inside their body, on the same cooldown its own action has.</summary>
    [Test]
    public async Task DriverKnitsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var actions = entities.System<SharedActionsSystem>();
        var nanomass = entities.System<WGNanomassSystem>();
        var worn = entities.System<WGProteanWornSystem>();
        var (mob, host, _, _) = await Spawn(pair, hurtHost: true);

        (EntityUid Id, BaseActionComponent Comp)[] Tending(EntityUid body) => actions.GetActions(body)
            .Where(a => entities.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID is "ActionWGProteanKnit" or "ActionWGProteanDraw")
            .ToArray();

        float Wounds() => entities.System<SharedBodySystem>().GetBodyChildren(host)
            .SelectMany(part => entities.System<WoundSystem>().GetWounds(part.Id))
            .Sum(wound => wound.Comp.Severity.Float());

        bool Knit()
        {
            var knit = Tending(host).Single(a => entities.GetComponent<MetaDataComponent>(a.Id).EntityPrototype?.ID == "ActionWGProteanKnit");
            var ev = new WGProteanKnitActionEvent { Performer = host, Action = (knit.Id, knit.Comp) };
            entities.EventBus.RaiseLocalEvent(host, ev);
            return ev.Handled;
        }

        await server.WaitAssertion(() =>
        {
            var slash = server.ProtoMan.Index<DamageTypePrototype>("Slash");
            entities.System<DamageableSystem>().TryChangeDamage(host, new DamageSpecifier(slash, 20));
            Assert.That(Tending(host), Is.Empty);
            Assert.That(worn.TryStartControl((mob, entities.GetComponent<WGProteanWornComponent>(mob)), true));
            Assert.That(Tending(host), Has.Length.EqualTo(2), "a driver can knit and draw shrapnel");

            var hurt = Wounds();
            Assert.That(hurt, Is.GreaterThan(0f), "the host should be wounded");
            var mass = nanomass.GetMass(mob);
            Assert.That(Knit(), "the driver should knit");
            Assert.Multiple(() =>
            {
                Assert.That(Wounds(), Is.LessThan(hurt), "their wounds should close");
                Assert.That(mass - nanomass.GetMass(mob), Is.EqualTo(15f).Within(0.5f), "it costs the Protean its mass");
                Assert.That(Knit(), Is.False, "and waits for its cooldown");
            });

            worn.EndControl(host);
            Assert.That(Tending(host), Is.Empty, "the host is left with none of it");
            Assert.That(entities.GetComponent<WGProteanWornComponent>(mob).Actions
                    .Where(a => entities.GetComponent<MetaDataComponent>(a).EntityPrototype?.ID == "ActionWGProteanKnit")
                    .Any(a => actions.TryGetActionData(a, out var data) && data.Cooldown is { } wait && wait.End > server.Timing.CurTime),
                "the Protean's own action waits too");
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
