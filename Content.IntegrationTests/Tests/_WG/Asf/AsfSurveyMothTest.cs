using System;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Asf;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Asf;
using Content.Shared.Actions;
using Content.Shared.Atmos;
using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Asf;

/// <summary>Checks the wearer, the temporary sprite and the sampled air on a real grid.</summary>
[TestFixture]
public sealed class AsfSurveyMothTest
{
    [Test]
    public async Task SurveyAndRecall()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        var actions = server.System<SharedActionsSystem>();
        var inventory = server.System<InventorySystem>();
        var clock = server.ResolveDependency<IGameTiming>();
        var ticks = (int) clock.TickRate;
        EntityUid wearer = default, moth = default, sprite = default;
        WGSurveyMothComponent pip = default!;
        EntityCoordinates At(int x) => new(map.Grid, x + 0.5f, 1.5f);

        void Send(int x)
        {
            var id = pip.Action!.Value;
            var action = em.GetComponent<WorldTargetActionComponent>(id);
            var ev = (WGPipSurveyEvent) action.Event!;
            ev.Target = At(x);
            actions.PerformAction(wearer, null, id, action, ev, clock.CurTime, false);
            Assert.That(ev.Handled);
        }

        void Perched()
        {
            Assert.That(pip.Flight, Is.Null);
            Assert.That(em.GetComponent<ClothingComponent>(moth).EquippedPrefix, Is.Null);
            Assert.That(em.EntityExists(sprite), Is.False);
        }

        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            for (var x = 0; x <= 8; x++)
            for (var y = 0; y <= 2; y++)
            {
                maps.SetTile(map.Grid, map.Grid, new Vector2i(x, y), map.Tile.Tile);
                if (y != 1 || x is 0 or 8)
                    em.SpawnAttachedTo("WallSolid", new EntityCoordinates(map.Grid, x + 0.5f, y + 0.5f));
            }
            em.EnsureComponent<GridAtmosphereComponent>(map.Grid);
            wearer = em.SpawnAtPosition("MobHuman", At(1));
            moth = em.SpawnAtPosition("WGAsfPropMoth", At(1));
            Assert.That(inventory.TryEquip(wearer, moth, "neck", silent: true, force: true));
            pip = em.GetComponent<WGSurveyMothComponent>(moth);
            Assert.That(pip.Action, Is.Not.Null);
        });

        await server.WaitRunTicks(ticks);
        await server.WaitAssertion(() =>
        {
            for (var x = 1; x <= 7; x++)
            {
                var air = server.System<AtmosphereSystem>().GetTileMixture(map.Grid.Owner, null, new Vector2i(x, 1), true)!;
                air.AdjustMoles(Gas.Oxygen, Atmospherics.MolesCellStandard);
            }

            Send(7);
            Assert.That(pip.Flight, Is.Null, "Six tiles is out of reach.");
            var id = pip.Action!.Value;
            Assert.That(actions.ValidateWorldTarget(wearer, At(6), (id, em.GetComponent<WorldTargetActionComponent>(id))));
            Send(6);
            Assert.That(pip.Flight, Is.Not.Null);
            sprite = pip.Flight!.Sprite;
            Assert.That(em.GetComponent<ClothingComponent>(moth).EquippedPrefix, Is.EqualTo("away"));
            Assert.That(inventory.TryGetSlotEntity(wearer, "neck", out var worn) && worn == moth);
        });

        await server.WaitRunTicks(ticks / 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(pip.Flight?.Phase, Is.EqualTo(WGPipPhase.Fly));
            Assert.That(em.GetComponent<TransformComponent>(sprite).ParentUid, Is.EqualTo(map.Grid.Owner));
        });
        await server.WaitRunTicks(ticks * 2 - ticks / 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(pip.Flight?.Phase, Is.EqualTo(WGPipPhase.Survey));
            server.System<SharedTransformSystem>().SetLocalPosition(wearer, At(2).Position);
        });

        await server.WaitRunTicks(ticks * 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(pip.Flight?.Returning, Is.True);
            Assert.That(pip.Flight?.Reading, Does.Contain("kPa"));
            Assert.That(pip.Flight?.Reading, Does.Contain("°C"));
        });
        await server.WaitRunTicks(ticks * 4);
        await server.WaitAssertion(() =>
        {
            Perched();
            var lamp = em.SpawnAtPosition("Lantern", At(4));
            server.System<SharedPointLightSystem>().SetEnabled(lamp, true);
            Send(4);
            Assert.That(pip.Flight?.Lamp, Is.True);
            sprite = pip.Flight!.Sprite;
        });
        await server.WaitRunTicks(ticks * 3);
        await server.WaitAssertion(() =>
        {
            Assert.That(pip.Flight?.Phase, Is.EqualTo(WGPipPhase.Survey), "She lingers by the light.");
            Send(2);
            Assert.That(pip.Flight!.Returning);
            Assert.That(pip.Flight.Sprite, Is.EqualTo(sprite));
            Assert.That(pip.Flight.Reading, Is.Null);
        });
        await server.WaitRunTicks(ticks * 4);
        await server.WaitAssertion(() =>
        {
            Perched();
            Send(5);
            sprite = pip.Flight!.Sprite;
            em.SpawnAttachedTo("WallSolid", At(3));
        });
        await server.WaitRunTicks(ticks * 3);
        await server.WaitAssertion(() =>
        {
            Perched();
            Send(5);
            Assert.That(pip.Flight, Is.Null, "A wall separates the two tiles.");
            Send(1);
            sprite = pip.Flight!.Sprite;
            Assert.That(inventory.TryUnequip(wearer, "neck", silent: true, force: true));
        });
        await server.WaitRunTicks(4);
        await server.WaitAssertion(() =>
        {
            Perched();
            Assert.That(pip.Wearer, Is.Null);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task APrivatePairAndAThirdMoth()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        var em = server.EntMan;
        var clock = server.ResolveDependency<IGameTiming>();
        var ticks = (int) clock.TickRate;
        var items = new EntityUid[3];
        var moths = new WGSurveyMothComponent[3];
        EntityUid first = default, second = default;
        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < 3; i++)
            {
                server.System<SharedMapSystem>().SetTile(map.Grid, map.Grid, new Vector2i(i, 0), map.Tile.Tile);
                var pos = new EntityCoordinates(map.Grid, i + 0.5f, 0.5f);
                var user = em.SpawnAtPosition("MobHuman", pos);
                items[i] = em.SpawnAtPosition("WGAsfPropMoth", pos);
                Assert.That(server.System<InventorySystem>().TryEquip(user, items[i], "neck", silent: true, force: true));
                moths[i] = em.GetComponent<WGSurveyMothComponent>(items[i]);
                moths[i].NextTap = clock.CurTime;
                moths[i].NextGreeting = clock.CurTime;
            }
        });

        // The idle check runs once a second, independently of the test pair's start tick.
        await PoolManager.WaitUntil(server,
            () => moths.Count(p => p.Flight?.Phase == WGPipPhase.Greet) == 2,
            maxTicks: ticks * 4, tickStep: 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(moths.All(p => p.Wearer != null));
            Assert.That(moths.Count(p => p.NextGreeting > clock.CurTime), Is.EqualTo(2));
            var guests = moths.Where(p => p.Flight != null).ToArray();
            Assert.That(guests, Has.Length.EqualTo(2));
            var a = guests[0].Flight!;
            var b = guests[1].Flight!;
            first = a.Sprite;
            second = b.Sprite;
            Assert.That(first, Is.Not.EqualTo(second));
            Assert.That(a.Partner, Is.EqualTo(items[Array.IndexOf(moths, guests[1])]));
            Assert.That(b.Partner, Is.EqualTo(items[Array.IndexOf(moths, guests[0])]));
            Assert.That(a.Target, Is.EqualTo(b.Target));
            Assert.That(a.Phase, Is.EqualTo(WGPipPhase.Greet));
            Assert.That(moths.All(p => p.NextTap > clock.CurTime));

            // A command wins over curiosity. Reuse the same visual and send the other moth home.
            var id = guests[0].Action!.Value;
            var action = em.GetComponent<WorldTargetActionComponent>(id);
            var ev = (WGPipSurveyEvent) action.Event!;
            ev.Target = new EntityCoordinates(map.Grid, 1.5f, 0.5f);
            server.System<SharedActionsSystem>().PerformAction(guests[0].Wearer!.Value, null, id, action, ev, clock.CurTime, false);
            Assert.That(guests[0].Flight!.Sprite, Is.EqualTo(first));
            Assert.That(guests[0].Flight!.Partner, Is.Null);
        });
        await server.WaitRunTicks(ticks * 6);
        await server.WaitAssertion(() =>
        {
            Assert.That(moths.All(p => p.Flight == null));
            Assert.That(em.EntityExists(first) || em.EntityExists(second), Is.False);
            Assert.That(moths.Count(p => p.NextGreeting > clock.CurTime), Is.EqualTo(2));
            Assert.That(moths.All(p => p.Wearer != null));
        });

        await pair.CleanReturnAsync();
    }
}
