#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._EinsteinEngines.Language;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.RaceChitinid.ShellKnock;
using Content.Server._WG.RaceResomi.AlarmCall;
using Content.Server._WG.RaceRodentia.AlarmSqueak;
using Content.Server._WG.Warcry;
using Content.Server.Chat.Systems;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Modsuits.Modules;
using Content.Shared._WG.ShipPa;
using Content.Shared._WG.Vehicles.Base;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared._WG.Warcry;
using Content.Shared.Actions;
using Content.Shared.Buckle;
using Content.Shared.Chat;
using Content.Shared.Damage.Systems;
using Content.Shared.Mind;
using Content.Shared.Shuttles.Components;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>
/// A warcry, and the horns nobody holds in a hand: of something ridden, of a ship on the ground and of a vehicle with a crew. Then the other ways
/// there are of making oneself heard, and the one way of talking that nobody hears.
/// </summary>
[TestFixture]
[TestOf(typeof(WGCathedralNewsSystem))]
public sealed class CathedralHornTest
{
    private const string Vehicle = "WGNpcTargetTestVehicle";

    [Test]
    public async Task TheyAreHeard()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 5);
        var em = watch.Ent;
        var (viewer, men, _) = await watch.MeetSquad();
        var actions = em.System<SharedActionsSystem>();
        var canon = em.System<WGCathedralCanonSystem>();
        var maps = em.System<SharedMapSystem>();
        var wrong = new List<string>();
        await server.WaitPost(() => em.System<SharedGodmodeSystem>().EnableGodmode(viewer));

        // As a word it would be less. The cry and the line that goes with it are each heard again.
        await Heard("their warcry", viewer, viewer, WGSuspicion.WordReach - 1f, WGSuspicion.Scream, () => server.WaitPost(() =>
            em.System<WGWarcrySystem>().Cry(viewer, server.ProtoMan.Index<WGWarcryPrototype>("WGWarcryTsf"))), 2);

        EntityUid quad = default;
        await server.WaitAssertion(() =>
        {
            quad = em.SpawnAttachedTo("VehicleATV", new EntityCoordinates(watch.Ground, watch.Centre + watch.At(viewer)));
            Assert.That(em.System<SharedBuckleSystem>().TryBuckle(viewer, viewer, quad), Is.True, "Test setup: they can't get on.");
        });
        await Heard("the horn of what they ride", quad, viewer, 3f, WGSuspicion.Word, () => server.WaitAssertion(() =>
        {
            var horn = em.GetComponent<VehicleComponent>(quad).HornActionEntity;
            Assert.That(horn != null && actions.TryGetActionData(horn, out _), Is.True, "Test setup: it has no horn.");
            actions.TryGetActionData(horn, out var action);
            actions.PerformAction(viewer, null, horn!.Value, action!, action!.BaseEvent, server.ResolveDependency<IGameTiming>().CurTime, false);
        }));
        await server.WaitAssertion(() => Assert.That(em.System<SharedBuckleSystem>().TryUnbuckle(viewer, viewer), Is.True));

        EntityUid ship = default, console = default;
        await server.WaitPost(() =>
        {
            var hull = maps.CreateGridEntity(em.GetComponent<TransformComponent>(watch.Ground).MapID);
            ship = hull;
            for (var x = 0; x < 3; x++)
            {
                maps.SetTile(hull, new Vector2i(x, 0), new Tile(1));
            }

            console = em.SpawnAttachedTo("ComputerShuttle", new EntityCoordinates(ship, new Vector2(0.5f, 0.5f)));
            watch.Transform.SetCoordinates(viewer, new EntityCoordinates(ship, new Vector2(2.5f, 0.5f)));
        });
        await Heard("the horn of a ship", ship, viewer, WGSuspicion.EngineReach + 10f, WGSuspicion.Scream, () => server.WaitPost(() =>
        {
            var ask = new ShipHornRequestMessage { Actor = viewer, Entity = em.GetNetEntity(console), UiKey = ShuttleConsoleUiKey.Key };
            em.EventBus.RaiseLocalEvent(console, (object) ask, true);
        }));

        EntityUid vehicle = default;
        await server.WaitAssertion(() =>
        {
            watch.Put(viewer, watch.At(men[0]) + new Vector2(6f, 0f));
            vehicle = em.SpawnAttachedTo(Vehicle, new EntityCoordinates(watch.Ground, watch.Centre + watch.At(viewer) + new Vector2(1f, 0f)));
            em.EnsureComponent<VehicleSoundComponent>(vehicle).HornSound = new SoundPathSpecifier("/Audio/Effects/Vehicle/carhorn.ogg");
            Assert.That(em.System<VehicleInteriorSystem>().TryNpcEnter(vehicle, viewer), Is.True, "Test setup: its door doesn't open.");
        });
        Assert.That(await watch.Until(() => em.HasComponent<VehicleInteriorOccupantComponent>(viewer) && em.HasComponent<WGCathedralVisitorComponent>(vehicle), 8), Is.True, "Test setup: they never got in.");
        await server.WaitAssertion(() =>
            Assert.That(em.System<RMCVehicleSystem>().TrySetOperator((vehicle, em.GetComponent<RMCVehicleComponent>(vehicle)), viewer), Is.True, "Test setup: they can't drive it."));
        await Heard("the horn of a vehicle", vehicle, vehicle, WGSuspicion.ScreamReach + 8f, WGSuspicion.Scream, async () =>
        {
            var ask = new VehicleHornRequestEvent(em.GetNetEntity(vehicle));
            await pair.Client.WaitPost(() => pair.Client.EntMan.EntityNetManager!.SendSystemNetworkMessage(ask));
            await pair.RunTicksSync(5);
        });
        Assert.That(wrong, Is.Empty);
        await pair.CleanReturnAsync();

        Task Heard(string what, EntityUid from, EntityUid who, float tiles, float amount, Func<Task> how, int times = 1) =>
            CathedralHornTest.Heard(pair, watch, men[0], wrong, what, from, who, tiles, amount, how, times);
    }

    [Test]
    public async Task WhatIsAVoiceAndWhatIsNot()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 5);
        var em = watch.Ent;
        var (viewer, men, _) = await watch.MeetSquad();
        var chat = em.System<ChatSystem>();
        var wrong = new List<string>();
        await server.WaitPost(() => em.System<SharedGodmodeSystem>().EnableGodmode(viewer));

        await Heard("what is signed", 3f, 0f, () => chat.TrySendInGameICMessage(viewer, "Hello there.", InGameICChatType.Speak, ChatTransmitRange.Normal,
            ignoreActionBlocker: true, languageOverride: server.ProtoMan.Index<LanguagePrototype>("Sign")), 0);
        await Heard("a word through a suit's megaphone", WGSuspicion.WordReach + 8f, WGSuspicion.Word, () =>
        {
            em.EnsureComponent<ModLoudspeakerActiveComponent>(viewer);
            watch.Speak(viewer, "Hello there.");
            em.RemoveComponent<ModLoudspeakerActiveComponent>(viewer);
        });
        // A second line so soon isn't said again.
        await Heard("the same word without one", WGSuspicion.WordReach + 8f, 0f, () => watch.Speak(viewer, "Hello there."), null);
        await Heard("a Rodentia's alarm", WGSuspicion.ScreamReach - 1f, WGSuspicion.Scream, () =>
            Assert.That(em.System<WGAlarmSqueakSystem>().TrySqueak((viewer, As<WGAlarmSqueakComponent>("MobRodentia"))), Is.True, "Test setup: they can't squeak."));
        await Heard("a Resomi's alarm", WGSuspicion.ScreamReach - 1f, WGSuspicion.Scream, () =>
            Assert.That(em.System<WGAlarmCallSystem>().TryCall((viewer, As<WGAlarmCallComponent>("MobResomi")),
                em.GetComponent<TransformComponent>(viewer).Coordinates.Offset(new Vector2(4f, 0f))), Is.True, "Test setup: they can't call."));
        await Heard("a knock on a shell", WGSuspicion.WordReach - 1f, WGSuspicion.Word, () =>
        {
            // A player's typed words need somebody behind them.
            var minds = em.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(server.PlayerMan.Sessions.Single().UserId), viewer);
            em.System<LanguageSystem>().AddLanguage(viewer, "Chittin");
            Assert.That(em.System<WGShellKnockSystem>().TryKnock((viewer, As<WGShellKnockComponent>("MobChitinid")), "hello there"), Is.True, "Test setup: they can't knock.");
        });
        await Heard("what a Harpy says back", WGSuspicion.WordReach - 1f, WGSuspicion.Word, () =>
            chat.WgSayBack(viewer, "Hello there.", server.ProtoMan.Index<LanguagePrototype>("TauCetiBasic"), "somebody"), 0);
        await Heard("what an IPC reads out", WGSuspicion.WordReach - 1f, WGSuspicion.Word, () => chat.WgSayReading(viewer, "Hello there."), 0);
        Assert.That(wrong, Is.Empty);
        await pair.CleanReturnAsync();

        // Gives the player what a race can do, with its sound and its reach.
        T As<T>(string race) where T : IComponent, new()
        {
            var name = em.ComponentFactory.GetComponentName<T>();
            em.AddComponents(viewer, new ComponentRegistry { [name] = server.ProtoMan.Index<EntityPrototype>(race).Components[name] });
            return em.GetComponent<T>(viewer);
        }

        Task Heard(string what, float tiles, float amount, Action how, int? times = 1) =>
            CathedralHornTest.Heard(pair, watch, men[0], wrong, what, viewer, viewer, tiles, amount, () => server.WaitAssertion(how), times);
    }

    /// <summary>Puts what makes the sound so many tiles from a beadle who makes nothing of its owner yet, and notes it if they don't mind it as they should.</summary>
    private static async Task Heard(TestPair pair, CathedralNewsTest.Watch watch, EntityUid man, List<string> wrong, string what, EntityUid from, EntityUid who, float tiles,
        float amount, Func<Task> how, int? times)
    {
        // One in 3 s counts, and on the stroke everything is louder.
        await PlanetFixture.RunWorldSeconds(pair, 3.2f);
        Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) is > 1 and < 60, 20), Is.True);
        var canon = watch.Ent.System<WGCathedralCanonSystem>();
        var waits = 0;
        await pair.Server.WaitPost(() =>
        {
            watch.Put(from, watch.At(man) + new Vector2(tiles, 0f));
            watch.News.Forgive(who);
            waits = canon.Waiting;
        });
        await how();
        await pair.Server.WaitPost(() =>
        {
            var (heard, again) = (watch.News.Suspicion(man, who), canon.Waiting - waits);
            if (Math.Abs(heard - amount) > 1f || times != null && again != times)
                wrong.Add($"{what}: they make {heard} of it and not {amount}, and it is heard again {again} times");
        });
    }
}
