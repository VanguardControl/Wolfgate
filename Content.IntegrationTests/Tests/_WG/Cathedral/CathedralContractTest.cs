#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Contracts;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Relics;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Crypts;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Prisoners;
using Content.Server._WG.Cathedral.Procession;
using Content.Server._WG.Contracts;
using Content.Server._WG.Numob;
using Content.Server._WG.Photography;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The work that is posted before the Shard rises: what goes up, and that each job is done by what it asks for.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class CathedralContractTest
{
    [Test]
    public async Task TheWorkIsThereToDo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var proto = server.ProtoMan;
        var contracts = entMan.System<WGContractSystem>();
        var transform = entMan.System<SharedTransformSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 3);
        var map = await pair.CreateTestMap();

        EntityUid central = default, sevastopol = default, lab = default, helios = default, board = default, mob = default, stranger = default;
        await server.WaitAssertion(() =>
        {
            central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            sevastopol = ContractFlowTest.Station(server, map, new Vector2(4000f, 0f), "Sevastopol");
            lab = ContractFlowTest.Station(server, map, new Vector2(0f, -4000f), "AnomalousLab");
            helios = ContractFlowTest.Station(server, map, new Vector2(-3000f, 3000f), "HeliosFortress");
            ContractFlowTest.Station(server, map, new Vector2(-600f, 0f), "TSFMCIndustry");
            ContractFlowTest.Station(server, map, new Vector2(600f, 2000f), "TSFMCHalcyon");
            board = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            stranger = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ContractFlowTest.Largest(server, central), 3.5f, 2.5f));
            // There is no air on these stations.
            foreach (var body in new[] { mob, stranger })
            {
                entMan.RemoveComponent<BarotraumaComponent>(body);
                entMan.RemoveComponent<RespiratorComponent>(body);
            }

            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Test Pilgrim").Owner, mob);
        });

        void Go(EntityUid uid, EntityUid station) => transform.SetCoordinates(uid, new EntityCoordinates(ContractFlowTest.Largest(server, station), 2.5f, 2.5f));

        // Contracts are looked at once in a while.
        async Task Checked() => await PlanetFixture.RunWorldSeconds(pair, 4f);

        string Where(params EntityUid[] who) => string.Join("; ", who.Select(uid => $"{entMan.ToPrettyString(uid)} {(entMan.EntityExists(uid) ? $"on {entMan.ToPrettyString(entMan.GetComponent<TransformComponent>(uid).GridUid)} at {transform.GetMapCoordinates(uid)}, {entMan.GetComponentOrNull<Content.Shared.Mobs.Components.MobStateComponent>(uid)?.CurrentState}, station {entMan.System<Content.Server.Station.Systems.StationSystem>().GetOwningStation(uid)}" : "gone")}"));

        // Never more than two alike, no two about the same thing, and each says what there is to do.
        await server.WaitAssertion(() =>
        {
            // Nobody is in the Cells, and no ship was lost: until one is, nobody asks for her recorder.
            var shard = proto.EnumeratePrototypes<WGContractPrototype>().Where(one => one.Objective is WGContractShard and not WGContractBringHome { Kind: WGContractCaptiveKind.Player or WGContractCaptiveKind.Dead }).ToList();
            Assert.That(contracts.PostOffer("WGContractShardPlayer"), Is.Null);
            Assert.That(contracts.PostOffer("WGContractShardDead"), Is.Null);
            Assert.That(contracts.PostOffer("WGContractShardRecorder"), Is.Null);
            var recorder = entMan.SpawnAttachedTo("WGCryptRecorderShip", entMan.GetComponent<TransformComponent>(board).Coordinates);
            var box = entMan.GetComponent<WGRecorderComponent>(recorder);
            typeof(WGRecorderComponent).GetField(nameof(WGRecorderComponent.Kind))!.SetValue(box, WGRecorderKind.Ship);
            typeof(WGRecorderComponent).GetField(nameof(WGRecorderComponent.Whose))!.SetValue(box, "Mudlark");
            typeof(WGRecorderComponent).GetField(nameof(WGRecorderComponent.Stands))!.SetValue(box, (Vector2i?) Vector2i.Zero);
            Assert.That(shard, Has.Count.GreaterThanOrEqualTo(7));
            var few = contracts.PostShard(3);
            Assert.That(few, Has.Count.EqualTo(3));
            var all = few.Concat(contracts.PostShard(40)).ToList();
            Assert.That(all.Select(one => one.Prototype.Id).Distinct(), Is.EquivalentTo(shard.Select(one => one.ID)), "Some of it can't be posted.");
            Assert.That(all.Where(one => one.Shard!.Relic != null).Select(one => one.Shard!.Relic), Is.Unique);
            Assert.Multiple(() =>
            {
                foreach (var offer in all)
                {
                    var view = contracts.View(offer);
                    Assert.That(view.Objectives, Is.Not.Empty, offer.Prototype.Id);
                    Assert.That(view.Objectives.Select(line => line.Text), Has.None.Contains("wg-contract"), offer.Prototype.Id);
                    Assert.That(view.Title + view.Briefing + view.Location, Does.Not.Contain("wg-contract").And.Not.Contain("{"), offer.Prototype.Id);
                    Assert.That(contracts.Withdraw(offer.Id), Is.True);
                }
            });
        });

        bool Held()
        {
            var held = new WGPlayerImprisonedEvent(stranger, true);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref held);
            return held.Sought;
        }

        WGContract Take(string id)
        {
            var offer = contracts.PostOffer(id);
            Assert.That(offer, Is.Not.Null, $"{id} can't be posted.");
            Assert.That(contracts.ForceAccept(mob, offer!.Id, board), Is.True, $"{id} didn't start.");
            return offer;
        }

        // Somebody waits in a cell. They come along with whoever was sent, and with nobody else.
        WGContract job = default!;
        EntityUid taken = default;
        await server.WaitAssertion(() =>
        {
            job = Take("WGContractShardPrisoner");
            var captive = taken = job.Shard!.Captive!.Value;
            var cells = entMan.GetComponent<WGCathedralChapelsComponent>(ground).Chapels.First(chapel => chapel.Kind == WGCathedralChapelKind.Cells);
            Assert.That((transform.GetWorldPosition(captive) - transform.ToMapCoordinates(cells.Centre).Position).Length(), Is.InRange(5f, 16f), "They aren't in a cell.");
            Assert.That(entMan.GetComponent<MetaDataComponent>(captive).EntityName, Is.EqualTo(job.Shard.Look!.Name));
            Assert.That(contracts.View(job).Title, Does.Contain(job.Shard.Look.Name));
            Assert.That(entMan.System<MobCommandSystem>().Kind(captive), Is.EqualTo(MobCommandKind.Hold), "They won't be found where they were left.");
            var orders = entMan.System<MobOrdersSystem>();
            Assert.That(orders.AnswersTo(captive, mob), Is.True);
            Assert.That(orders.AnswersTo(captive, stranger), Is.False);
            Go(captive, sevastopol);
            // Told to wait here now: from here there is no way back to where they were told to before, and they would stroll off.
            entMan.System<MobCommandSystem>().Command(captive, MobCommand.Hold(entMan.GetComponent<TransformComponent>(captive).Coordinates, issuer: MobOrdersSystem.OrderIssuer));
        });
        await Checked();
        await server.WaitAssertion(() =>
        {
            Assert.That(job.Status, Is.EqualTo(WGContractStatus.Active), "They came home without the crew.");
            Go(mob, sevastopol);
        });
        await Checked();
        await server.WaitAssertion(() =>
        {
            Assert.That(job.Status, Is.EqualTo(WGContractStatus.Completed), Where(mob, taken));

            // Two likenesses of one altar, which have to differ.
            job = Take("WGContractShardTwice");
            Shoot(job.Shard!.Chapel!.Value, false);
            Shoot(job.Shard!.Chapel!.Value, false);
        });

        void Shoot(WGCathedralChapelKind kind, bool sung)
        {
            var altar = entMan.AllEntities<WGChapelAltarComponent>().First(one => one.Comp.Kind == kind);
            var photo = entMan.SpawnAttachedTo("WGPhoto", entMan.GetComponent<TransformComponent>(mob).Coordinates);
            var ev = new WGPhotoTakenEvent(EntityUid.Invalid, mob, transform.GetMapCoordinates(altar), 5, photo);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            var likeness = entMan.GetComponent<WGChapelLikenessComponent>(photo);
            Assert.That(likeness.Chapel, Is.EqualTo(kind));
            typeof(WGChapelLikenessComponent).GetField(nameof(WGChapelLikenessComponent.Sung))!.SetValue(likeness, sung);
        }

        await Checked();
        await server.WaitAssertion(() =>
        {
            Assert.That((job.Delivered, job.Shard!.Plain, job.Shard.Sung), Is.EqualTo((1, true, false)), "Two that are alike are taken for two.");
            Shoot(job.Shard.Chapel!.Value, true);
        });
        await Checked();

        void Falls(WGCathedralChapel chapel)
        {
            var ev = new WGCathedralChapelEvent((ground, entMan.GetComponent<WGCathedralLandComponent>(ground)), chapel, WGChapelState.Stands, null);
            var was = chapel.State;
            chapel.State = WGChapelState.Broken;
            entMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            chapel.State = was;
        }

        // A chapel falls silent, with nobody of the crew there and then with somebody. Done by others, there is nothing left to do.
        WGCathedralChapel silent = default!;
        EntityUid vehicle = default;
        var interiors = entMan.System<VehicleInteriorSystem>();
        await server.WaitAssertion(() =>
        {
            Assert.That(job.Status, Is.EqualTo(WGContractStatus.Completed));
            var here = entMan.GetComponent<WGCathedralChapelsComponent>(ground);
            foreach (var there in new[] { false, true })
            {
                job = Take("WGContractShardSilence");
                var chapel = here.Chapels.First(one => one.Kind == job.Shard!.Chapel);
                if (there)
                    transform.SetCoordinates(mob, chapel.Centre);

                Falls(chapel);
                Assert.That(job.Status, Is.EqualTo(there ? WGContractStatus.Completed : WGContractStatus.Void), there ? "Their work isn't paid." : "Somebody else's work is paid, or still to be done.");
            }

            // And once more with all of them in a vehicle.
            job = Take("WGContractShardSilence");
            silent = here.Chapels.First(one => one.Kind == job.Shard!.Chapel);
            transform.SetCoordinates(mob, silent.Centre.Offset(Vector2.UnitX));
            vehicle = entMan.SpawnAttachedTo("WGNpcTargetTestVehicle", silent.Centre);
            Assert.That(interiors.TryNpcEnter(vehicle, mob), Is.True, "Test setup: the door doesn't open.");
        });
        await CathedralTestGround.Done(pair, () => entMan.HasComponent<VehicleInteriorOccupantComponent>(mob));
        await server.WaitAssertion(() =>
        {
            Falls(silent);
            Assert.That(job.Status, Is.EqualTo(WGContractStatus.Completed), "The work of a crew in a vehicle isn't paid.");
            Assert.That(interiors.TryExitVehicle(vehicle, mob), Is.True, "Test setup: they can't get out.");
            entMan.DeleteEntity(vehicle);

            // A relic, at the lab and in somebody's hands. One in stasis is still there to be brought.
            var relics = entMan.AllEntities<WGRelicComponent>().Select(one => one.Owner).ToList();
            var wanted = contracts.PostOffer("WGContractShardRelic");
            relics.ForEach(relic => entMan.System<MetaDataSystem>().SetEntityPaused(relic, true));
            Assert.That(contracts.ForceAccept(mob, wanted!.Id, board), Is.True, "A relic in stasis is taken for one that is gone.");
            relics.ForEach(relic => entMan.System<MetaDataSystem>().SetEntityPaused(relic, false));
            job = wanted;
            Go(mob, lab);
            entMan.SpawnAttachedTo(job.Shard!.Relic!.Value, new EntityCoordinates(ContractFlowTest.Largest(server, sevastopol), 2.5f, 2.5f));
        });
        await Checked();
        await server.WaitAssertion(() =>
        {
            Assert.That(job.Status, Is.EqualTo(WGContractStatus.Active));
            entMan.SpawnAttachedTo(job.Shard!.Relic!.Value, entMan.GetComponent<TransformComponent>(mob).Coordinates);
        });
        await Checked();

        await server.WaitAssertion(() =>
        {
            Assert.That(job.Status, Is.EqualTo(WGContractStatus.Completed));

            // The recorder of the ship it names. This one never stood in the crypts, and has been taken for one that was carried off.
            var shelved = entMan.EntityQuery<WGRecorderComponent>().Single(box => box.Whose == "Mudlark");
            Assert.That(shelved.Stands, Is.Null);
            typeof(WGRecorderComponent).GetField(nameof(WGRecorderComponent.Stands))!.SetValue(shelved, (Vector2i?) Vector2i.Zero);
            job = Take("WGContractShardRecorder");
            Assert.That(contracts.View(job).Title, Does.Contain("Mudlark"));
            Go(mob, central);
            transform.SetCoordinates(entMan.AllEntities<WGRecorderComponent>().Single(one => one.Comp.Whose == "Mudlark"), entMan.GetComponent<TransformComponent>(mob).Coordinates);
        });
        await Checked();
        await server.WaitAssertion(() =>
        {
            Assert.That(job.Status, Is.EqualTo(WGContractStatus.Completed));

            // Ten who follow, in two parties. Somebody else's don't count.
            job = Take("WGContractShardProcession");
            Assert.That(job.Items, Has.Count.EqualTo(1), "No icon is lent.");
            foreach (var (by, count) in new[] { (stranger, 10), (mob, 6), (mob, 7) })
            {
                Assert.That(job.Delivered, Is.LessThan(10));
                var ev = new WGProcessionBroughtEvent(by, count);
                entMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            }

            Assert.That(job.Delivered, Is.EqualTo(10));
        });
        await Checked();

        // Nobody pays for being late: it is called off.
        await server.WaitAssertion(() =>
        {
            Assert.That(job.Status, Is.EqualTo(WGContractStatus.Completed));
            job = Take("WGContractShardDissenter");
            Assert.That(entMan.GetComponent<TransformComponent>(job.Shard!.Captive!.Value).MapUid, Is.EqualTo(entMan.GetComponent<WGCathedralLandComponent>(ground).Below), "They don't hide in the crypts.");
            job.Deadline = TimeSpan.Zero;
        });
        await Checked();
        await server.WaitAssertion(() =>
        {
            Assert.That(job.Status, Is.EqualTo(WGContractStatus.Void));

            // Somebody who is played is in the Cells: it goes up with their name on it, once.
            var kept = entMan.GetComponent<WGCathedralCellsComponent>(ground).Cells[0];
            transform.SetCoordinates(stranger, kept.Inside);
            entMan.System<WGCathedralCellSystem>().Imprison(stranger, kept, false);
            Assert.That(Held(), Is.True, "Nobody is sent for them.");
            Assert.That(Held(), Is.False);
            job = contracts.All.Single(one => one.Shard?.Player != null);
            Assert.That(contracts.View(job).Title, Does.Contain(entMan.GetComponent<MetaDataComponent>(stranger).EntityName));
            Assert.That(contracts.ForceAccept(mob, job.Id, board), Is.True);
            Go(stranger, sevastopol);
        });
        await Checked();
        await server.WaitAssertion(() =>
        {
            Assert.That(job.Status, Is.EqualTo(WGContractStatus.Active), "They came home without the crew.");
            Go(mob, sevastopol);
        });
        await Checked();
        await server.WaitAssertion(() =>
        {
            Assert.That(job.Status, Is.EqualTo(WGContractStatus.Completed));
            Assert.That(entMan.Deleted(stranger), Is.False);

            // They go back, and this time they die there.
            var field = entMan.GetComponent<WGCathedralLandComponent>(ground);
            transform.SetCoordinates(stranger, new EntityCoordinates(ground, field.Origin + (Vector2) CathedralDissenterTest.Field(field.Plan!)));
            entMan.EnsureComponent<WGPlaceKeptComponent>(stranger);
            Assert.That(contracts.PostOffer("WGContractShardDead"), Is.Null, "Somebody who is alive has a burial paid for.");
            entMan.System<MobStateSystem>().ChangeMobState(stranger, MobState.Dead);
            job = Take("WGContractShardDead");
            Assert.That(contracts.View(job).Title, Does.Contain(entMan.GetComponent<MetaDataComponent>(stranger).EntityName));
            Go(stranger, sevastopol);
        });
        await Checked();
        await server.WaitAssertion(() =>
        {
            Assert.That(job.Status, Is.EqualTo(WGContractStatus.Active), "They are left on the floor of the station.");
            var drawer = entMan.SpawnAttachedTo("Morgue", new EntityCoordinates(ContractFlowTest.Largest(server, sevastopol), 3.5f, 3.5f));
            Assert.That(entMan.System<SharedEntityStorageSystem>().Insert(stranger, drawer), Is.True);
        });
        await Checked();
        await server.WaitAssertion(() => Assert.That(job.Status, Is.EqualTo(WGContractStatus.Completed), Where(mob, stranger)));
        await pair.CleanReturnAsync();
    }
}
