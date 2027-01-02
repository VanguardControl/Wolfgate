#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Cargo.UI;
using Content.IntegrationTests.Pair;
using Content.Server._NF.Bank;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.SafeZones;
using Content.Server._WG.SocialServer;
using Content.Server.Cargo.Components;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Server.RoundEnd;
using Content.Server.Station.Systems;
using Content.Server.StationEvents.Components;
using Content.Server.Worldgen.Components;
using Content.Shared._Mono.Shipyard;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.SocialServer;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.SocialServer;

/// <summary>A round started with the social server's preset and config file.</summary>
[TestFixture]
[TestOf(typeof(WGSocialRuleSystem))]
public sealed class WGSocialRoundTest
{
    private static readonly ProtoId<VesselPrototype> Sold = "Sandbox";
    private static readonly ProtoId<VesselPrototype> NotSold = "Sellsword";
    private const string Fuel = "AtmosphericsPlasma";
    private const string Missile = "ArmoryShipAmmoSandboxHEMissile";

    /// <summary>
    /// Players arrive on the hub, its shipyard works and offers only the listed ships, its cargo orders arrive but hold no ship weapons,
    /// the places round it are the rule's, and nothing that sends events or enemies, or would end the shift, is there.
    /// </summary>
    [Test]
    public async Task RoundIsQuiet()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = false,
            Connected = true,
            InLobby = true,
        });
        var server = pair.Server;
        var em = server.EntMan;
        var ticker = server.System<GameTicker>();

        await server.WaitPost(() =>
        {
            var config = server.ResolveDependency<IConfigurationManager>();
            using var file = server.ResolveDependency<IResourceManager>().ContentFileRead("/ConfigPresets/_WG/SocialServer/social.toml");
            config.LoadDefaultsFromTomlStream(file);
            // The test pool sets these itself, which a default can't change. A real server has them as the file says.
            config.SetCVar(CCVars.GameMap, string.Empty);
            config.SetCVar(CCVars.GameLobbyDefaultPreset, WGSocialContentTest.Preset);
        });
        ticker.ToggleReadyAll(true);
        await pair.WaitCommand($"forcepreset {WGSocialContentTest.Preset}");
        await WaitFor(pair, 300, () => ticker.RunLevel == GameRunLevel.InRound && pair.Player?.AttachedEntity != null);

        await server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(ticker.CurrentPreset?.ID, Is.EqualTo(WGSocialContentTest.Preset));

            var hubs = new List<(EntityUid Grid, WGSocialHubComponent Hub)>();
            var hubQuery = em.EntityQueryEnumerator<WGSocialHubComponent>();
            while (hubQuery.MoveNext(out var uid, out var comp))
                hubs.Add((uid, comp));
            Assert.That(hubs, Has.Count.EqualTo(1));
            var hub = hubs[0].Grid;
            Assert.That(em.HasComponent<WGSafeZoneComponent>(hub), "The hub has no safe zone.");
            Assert.That(server.System<StationSystem>().GetOwningStation(hub), Is.Not.Null, "The hub is no station.");

            var player = pair.Player!.AttachedEntity;
            Assert.That(player, Is.Not.Null);
            Assert.That(em.GetComponent<TransformComponent>(player!.Value).GridUid, Is.EqualTo(hub), "The player didn't arrive on the hub.");

            // Every other grid is one of the rule's places or the bus.
            var rule = em.EntityQuery<WGSocialRuleComponent>().Single();
            var protos = server.ProtoMan;
            var places = rule.Places.Select(id => protos.Index(id)).Where(p => p.GridPath != hubs[0].Hub.MapPath).Select(p => p.Name).ToList();
            var names = new List<string>();
            var grids = em.EntityQueryEnumerator<MapGridComponent, TransformComponent, MetaDataComponent>();
            while (grids.MoveNext(out var grid, out _, out var xform, out var meta))
            {
                if (grid != hub && xform.MapID == ticker.DefaultMap && !em.HasComponent<MapComponent>(grid)
                    && !em.HasComponent<Content.Server._NF.PublicTransit.Components.TransitShuttleComponent>(grid))
                    names.Add(meta.EntityName);
            }

            Assert.That(names, Is.EquivalentTo(places));

            Assert.That(em.Count<BiomeSelectionComponent>(), Is.Zero, "Worldgen is on.");
            Assert.That(em.Count<WGLatticeFieldComponent>(), Is.Zero, "The Lattice formed.");
            Assert.That(em.Count<WGEncounterComponent>(), Is.Zero);
            Assert.That(em.Count<BasicStationEventSchedulerComponent>(), Is.Zero);
            Assert.That(em.Count<RampingStationEventSchedulerComponent>(), Is.Zero);
            Assert.That(em.Count<RoundEndTimeRuleComponent>(), Is.Zero);
            Assert.That(server.System<RoundEndSystem>().WgTimeLeft(), Is.Null, "The shift ends by itself.");
        });

        // The APCs take a moment to come on.
        await WaitFor(pair, 600, () =>
        {
            var query = em.EntityQueryEnumerator<ShipyardConsoleComponent, ApcPowerReceiverComponent, TransformComponent>();
            while (query.MoveNext(out _, out var power, out var xform))
            {
                if (em.HasComponent<WGSocialHubComponent>(xform.GridUid) && !power.Powered)
                    return false;
            }

            return true;
        });

        await server.WaitAssertion(() =>
        {
            var hub = em.EntityQueryEnumerator<WGSocialHubComponent>();
            Assert.That(hub.MoveNext(out var grid, out _));
            var consoles = new List<EntityUid>();
            var query = em.EntityQueryEnumerator<ShipyardConsoleComponent, TransformComponent, MetaDataComponent>();
            while (query.MoveNext(out var uid, out _, out var xform, out var meta))
            {
                if (xform.GridUid == grid && meta.EntityPrototype?.ID == "ComputerShipyard")
                    consoles.Add(uid);
            }

            Assert.That(consoles, Is.Not.Empty);
            foreach (var console in consoles)
                Assert.That(em.GetComponent<ApcPowerReceiverComponent>(console).Powered, $"{em.ToPrettyString(console)} has no power.");

            var rule = em.EntityQuery<WGSocialRuleComponent>().Single();
            var yard = server.System<ShipyardSystem>();
            foreach (var key in Enum.GetValues<ShipyardConsoleUiKey>())
            {
                var (available, unavailable) = yard.GetAvailableShuttles(consoles[0], key);
                Assert.That(available.Concat(unavailable).Except(rule.Ships.Select(id => id.Id)), Is.Empty, $"The {key} list sells more than the rule allows.");
            }

            Assert.That(yard.GetAvailableShuttles(consoles[0], ShipyardConsoleUiKey.Shipyard).available, Is.EquivalentTo(rule.Ships.Select(id => id.Id)));

            // A ship set up some other way than from a console's list.
            Assert.That(Attempt(Sold), Is.False);
            Assert.That(Attempt(NotSold), Is.True);

            bool Attempt(ProtoId<VesselPrototype> id)
            {
                var ev = new AttemptShipyardShuttlePurchaseEvent(EntityUid.Invalid, EntityUid.Invalid, server.ProtoMan.Index(id));
                em.EventBus.RaiseEvent(EventSource.Local, ref ev);
                return ev.Cancelled;
            }
        });

        // One order from each console on the hub, paid by the player.
        EntityUid station = default;
        EntityUid shown = default;
        await server.WaitAssertion(() =>
        {
            var hub = em.EntityQueryEnumerator<WGSocialHubComponent>();
            Assert.That(hub.MoveNext(out var grid, out _));
            station = server.System<StationSystem>().GetOwningStation(grid)!.Value;
            var orders = em.GetComponent<StationCargoOrderDatabaseComponent>(station).Orders;
            var buyer = pair.Player!.AttachedEntity!.Value;
            em.EnsureComponent<BankAccountComponent>(buyer);

            var consoles = em.EntityQueryEnumerator<CargoOrderConsoleComponent, TransformComponent>();
            while (consoles.MoveNext(out var console, out _, out var xform))
            {
                if (xform.GridUid != grid)
                    continue;

                shown = console;
                var before = orders.Count;
                em.EventBus.RaiseLocalEvent(console, new CargoConsoleAddOrderMessage("Buyer", "Boom", Missile, 1)
                {
                    Actor = buyer,
                    UiKey = CargoConsoleUiKey.Orders,
                });
                Assert.That(orders, Has.Count.EqualTo(before), $"{em.ToPrettyString(console)} sells missiles.");

                em.EventBus.RaiseLocalEvent(console, new CargoConsoleAddOrderMessage("Buyer", "Fuel", Fuel, 1)
                {
                    Actor = buyer,
                    UiKey = CargoConsoleUiKey.Orders,
                });
                var order = orders.Last();
                Assert.That(server.System<BankSystem>().TryBankDeposit(buyer, order.Price, tax: false));
                em.EventBus.RaiseLocalEvent(console, new CargoConsoleApproveOrderMessage(order.OrderId)
                {
                    Actor = buyer,
                    UiKey = CargoConsoleUiKey.Orders,
                });
                Assert.That(order.Approved, $"{em.ToPrettyString(console)} refused the order.");
            }

            Assert.That(orders, Is.Not.Empty, "The hub has no cargo console.");

            // Next to a console, so the client is sent it.
            server.System<SharedTransformSystem>().SetCoordinates(buyer, em.GetComponent<TransformComponent>(shown).Coordinates);
        });

        // The telepads deliver in turns.
        await WaitFor(pair, 1800, () => em.GetComponent<StationCargoOrderDatabaseComponent>(station).Orders.Count == 0
            && pair.Client.EntMan.HasComponent<WGSocialCargoComponent>(pair.ToClientUid(shown)));
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<StationCargoOrderDatabaseComponent>(station).Orders, Is.Empty, "An order never arrived.");
        });

        // The list a player sees.
        var client = pair.Client;
        var unsold = em.GetComponent<WGSocialCargoComponent>(shown).Unsold.Select(id => id.Id).ToList();
        await client.WaitAssertion(() =>
        {
            var menu = new CargoConsoleMenu(pair.ToClientUid(shown), client.EntMan, client.ProtoMan, client.System<SpriteSystem>());
            var listed = menu.ProductPrototypes.Select(good => good.ID).ToList();
            Assert.That(unsold, Does.Contain(Missile));
            Assert.That(listed, Does.Contain(Fuel));
            Assert.That(listed.Intersect(unsold), Is.Empty);
        });

        // With the rule ended by an admin, the consoles sell everything again.
        await server.WaitAssertion(() =>
        {
            var rules = em.EntityQueryEnumerator<WGSocialRuleComponent>();
            Assert.That(rules.MoveNext(out var ruleUid, out _));
            Assert.That(ticker.EndGameRule(ruleUid));
            Assert.That(em.Count<WGSocialCargoComponent>(), Is.Zero, "A console still leaves goods out.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Runs both sides until the server meets the condition, for at most this many ticks.</summary>
    private static async Task WaitFor(TestPair pair, int ticks, Func<bool> met)
    {
        for (var i = 0; i < ticks; i++)
        {
            var done = false;
            await pair.Server.WaitPost(() => done = met());
            if (done)
                return;

            await pair.RunTicksSync(1);
        }
    }

    /// <summary>Without the rule the shipyards sell what they always did.</summary>
    [Test]
    public async Task OtherPresetsSellEverything()
    {
        await using var pair = await PoolManager.GetServerClient();
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(pair.Server.System<WGSocialRuleSystem>().Sells(NotSold));
        });
        await pair.CleanReturnAsync();
    }
}
