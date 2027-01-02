#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.ChatFormatting;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server.Chat.Systems;
using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Chat;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using ClientFeastSystem = Content.Client._WG.Cathedral.Feasts.WGCathedralFeastSystem;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The Shard's feasts: that each does what its warning says, and that a robe alone fools nobody on the evenings when it shouldn't.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralFeastSystem))]
public sealed class CathedralFeastTest
{
    /// <summary>What each number of a feast is read by. One that nothing reads does nothing, and has no place there.</summary>
    private static readonly Dictionary<string, string> Read = new()
    {
        ["Name"] = "the command", ["Announce"] = "the warning", ["Arrive"] = "the feasts", ["Colour"] = "the windows", ["First"] = "the choice",
        ["Worn"] = "what they carry", ["Mute"] = "the bell, the song and whoever talks", ["Word"] = "suspicion", ["WordReach"] = "suspicion", ["Dark"] = "the lamps",
        ["Sky"] = "the light", ["StonesUp"] = "the stones", ["AshStays"] = "the wind and the prints", ["Weather"] = "the weather", ["Patrols"] = "the garrison",
        ["Fades"] = "suspicion", ["Answers"] = "suspicion", ["Sight"] = "suspicion", ["LightSeen"] = "suspicion", ["TollFree"] = "the doors", ["MaskIsRobe"] = "conduct",
        ["Challenge"] = "the beadles", ["NamesLit"] = "the stones and the murmurs", ["Gifts"] = "the lamps", ["WornSung"] = "what they carry", ["AshSung"] = "the wind",
        ["Table"] = "the lamps", ["AllFaces"] = "the portraits", ["DeadWalk"] = "the graveyards and the crypts",
    };

    private sealed class Scene(TestPair pair, EntityUid ground, EntityUid pilgrim, EntityUid viewer)
    {
        public readonly EntityUid Pilgrim = pilgrim, Viewer = viewer, Ground = ground;
        public IEntityManager Ent => pair.Server.EntMan;
        public WGCathedralFeastSystem Feasts => Ent.System<WGCathedralFeastSystem>();
        public WGCathedralNewsSystem News => Ent.System<WGCathedralNewsSystem>();
        public WGCathedralVisitorComponent Visitor => Ent.GetComponent<WGCathedralVisitorComponent>(Viewer);
        public float Suspicion => News.Suspicion(Pilgrim, Viewer);

        public Task Do(Action what) => pair.Server.WaitAssertion(what);
        public Task Wait(float seconds) => PlanetFixture.RunWorldSeconds(pair, seconds);
        public Task Keep(string? feast) => Do(() => Feasts.Keep(feast));

        /// <summary>Whether what the pilgrim makes of the viewer goes up from here over two seconds, or goes down. The viewer walks: nobody minds who stands still.</summary>
        public async Task<bool> Doubts()
        {
            var here = EntityCoordinates.Invalid;
            await Do(() =>
            {
                here = Ent.GetComponent<TransformComponent>(Viewer).Coordinates;
                CathedralTestGround.Hold(Ent, Viewer, Vector2.UnitX, walks: true);
            });
            await Wait(0.5f);
            await Do(() => News.Put(Pilgrim, Viewer, 20f));
            for (var i = 0; i < 8; i++)
            {
                await Do(() =>
                {
                    // Eyes shut again once there is little left to mind, and nobody stands where they were put.
                    Ent.System<SharedTransformSystem>().SetCoordinates(Viewer, here);
                    Ent.System<SharedTransformSystem>().SetCoordinates(Pilgrim, here.Offset(new Vector2(0f, 3f)));
                    Ent.GetComponent<WGPilgrimComponent>(Pilgrim).EyesOpen = true;
                });
                await Wait(0.25f);
            }

            var after = 0f;
            await Do(() =>
            {
                after = Suspicion;
                CathedralTestGround.Hold(Ent, Viewer);
            });
            Assert.That(after, Is.Not.EqualTo(20f), "The pilgrim makes nothing of them at all.");
            return after > 20f;
        }

        public EntityUid Hold(string proto)
        {
            var item = Ent.SpawnAttachedTo(proto, Ent.GetComponent<TransformComponent>(Viewer).Coordinates);
            Assert.That(Ent.System<SharedHandsSystem>().TryPickupAnyHand(Viewer, item, checkActionBlocker: false), Is.True);
            return item;
        }

        public void Wear(string proto, string slot)
        {
            var item = Ent.SpawnAttachedTo(proto, Ent.GetComponent<TransformComponent>(Viewer).Coordinates);
            Assert.That(Ent.System<InventorySystem>().TryEquip(Viewer, item, slot, silent: true, force: true), Is.True, proto);
        }

        /// <summary>Whether the pilgrim, or somebody else of theirs, is heard to say something when something has them do it.</summary>
        public bool Says(EntityUid? who = null)
        {
            var heard = false;
            var ears = Ent.System<WGChatStyleObserver>();
            ears.Spoke = said => heard |= said.Source == (who ?? Pilgrim);
            Ent.System<WGTimetableSystem>().Say(who ?? Pilgrim, "Good evening.");
            ears.Spoke = null;
            return heard;
        }

        public void Speak(string text) => Ent.System<ChatSystem>().TrySendInGameICMessage(Viewer, text, InGameICChatType.Speak, ChatTransmitRange.Normal, ignoreActionBlocker: true);
    }

    private static async Task<Scene> Build(TestPair pair, int seed)
    {
        var (_, ground) = await CathedralWorldTest.Build(pair, seed);
        var entMan = pair.Server.EntMan;
        var layer = entMan.GetComponent<WGCathedralLayerComponent>(ground);
        // Beside the way the files go in and out: on it they would be taken for one of them.
        var at = layer.Centre + new Vector2(10.5f, -56.5f);
        var viewer = await PlanetFixture.AttachViewer(pair, ground, at);
        var pilgrim = EntityUid.Invalid;
        await pair.Server.WaitPost(() =>
        {
            pilgrim = entMan.System<WGTimetableSystem>().MakePilgrim((ground, entMan.GetComponent<WGTimetableComponent>(ground)), 5, new EntityCoordinates(ground, at + new Vector2(0f, 3f)));
            entMan.GetComponent<WGPilgrimComponent>(pilgrim).EyesOpen = true;
        });
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        return new Scene(pair, ground, pilgrim, viewer);
    }

    /// <summary>Every number that a feast can set is read by something.</summary>
    [Test]
    public void EveryNumberIsRead()
    {
        var fields = typeof(WGCathedralFeastPrototype).GetFields(BindingFlags.Public | BindingFlags.Instance).Select(field => field.Name);
        Assert.That(fields, Is.EquivalentTo(Read.Keys));
    }

    /// <summary>On three evenings somebody in a robe has to have with them what everybody has.</summary>
    [Test]
    public async Task WornCounts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var scene = await Build(pair, 3);
        await scene.Do(() =>
        {
            scene.Wear("WGCathedralRobe", "outerClothing");
            scene.Wear("WGCathedralHood", "head");
        });
        await scene.Wait(1f);
        Assert.That(await scene.Doubts(), Is.False, "On an ordinary evening a robe is enough.");

        await scene.Keep("WGFeastSilence");
        Assert.That(await scene.Doubts(), Is.True, "Nobody misses the hand.");
        await scene.Do(() => scene.Ent.System<ChatSystem>().TryEmoteWithoutChat(scene.Viewer, "WGHush"));
        await scene.Do(() => Assert.That(scene.Ent.HasComponent<WGHushedComponent>(scene.Viewer), Is.True));
        Assert.That(await scene.Doubts(), Is.False, "The hand isn't seen.");
        await scene.Do(() => scene.Speak("Is anybody there?"));
        await scene.Wait(0.5f);
        await scene.Do(() => Assert.That(scene.Ent.HasComponent<WGHushedComponent>(scene.Viewer), Is.False, "They speak through it."));

        await scene.Keep("WGFeastAlms");
        Assert.That(await scene.Doubts(), Is.True, "Nobody misses the light.");
        await scene.Do(() => scene.Hold("WGBeadleLantern"));
        Assert.That(await scene.Doubts(), Is.False, "The light isn't seen.");

        await scene.Keep("WGFeastMasks");
        Assert.That(await scene.Doubts(), Is.True, "Nobody misses the face.");
        await scene.Do(() => scene.Wear("ClothingMaskGas", "mask"));
        Assert.That(await scene.Doubts(), Is.False, "The face isn't seen.");
        await scene.Keep(null);
        await pair.CleanReturnAsync();
    }

    /// <summary>What the warning says of each evening, on that evening.</summary>
    [Test]
    public async Task WhatEachDoes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var scene = await Build(pair, 4);
        var client = pair.Client;
        var server = pair.Server;
        await client.WaitAssertion(() => Assert.That(client.EntMan.System<ClientFeastSystem>().On, Is.Null));

        // One word aloud, and they are wondered about from much further off than on any other evening.
        await scene.Keep("WGFeastSilence");
        await scene.Wait(1f);
        await scene.Do(() =>
        {
            scene.News.Put(scene.Pilgrim, scene.Viewer, 0f);
            var xform = scene.Ent.System<SharedTransformSystem>();
            xform.SetCoordinates(scene.Pilgrim, scene.Ent.GetComponent<TransformComponent>(scene.Viewer).Coordinates.Offset(new Vector2(0f, 11f)));
            scene.Speak("Hello?");
            Assert.That(scene.Suspicion, Is.GreaterThanOrEqualTo(40f), "A word is nothing.");
            Assert.That(scene.Says(), Is.False, "One of them says something themselves.");
            Assert.That(scene.Says(scene.Ent.AllEntities<WGPrecentorComponent>().Single()), Is.False, "The Precentor says something.");
            scene.Ent.AddComponent<WGDissenterComponent>(scene.Pilgrim);
            Assert.That(scene.Says(), Is.True, "Whoever has left them keeps the feast.");
            scene.Ent.RemoveComponent<WGDissenterComponent>(scene.Pilgrim);
            xform.SetCoordinates(scene.Pilgrim, scene.Ent.GetComponent<TransformComponent>(scene.Viewer).Coordinates.Offset(new Vector2(0f, 3f)));
        });

        await scene.Keep("WGFeastLampsOut");
        await scene.Wait(1f);
        await client.WaitAssertion(() => Assert.That(client.EntMan.System<ClientFeastSystem>().Dark, Is.True, "The lamps are lit."));
        await scene.Do(() =>
        {
            Assert.That(scene.Says(), Is.True, "Nobody says anything on the next evening either.");
            Assert.That(scene.Says(scene.Ent.AllEntities<WGPrecentorComponent>().Single()), Is.True, "The Precentor has nothing to say on the next evening either.");
        });

        // A mask counts as a robe, and whoever looks at one of theirs learns who is ashore.
        await scene.Keep("WGFeastMasks");
        await scene.Do(() => scene.Wear("ClothingMaskGas", "mask"));
        await scene.Wait(1f);
        await scene.Do(() =>
        {
            Assert.That(scene.Visitor.Conduct & WGConduct.Robed, Is.EqualTo(WGConduct.Robed));
            var said = scene.Ent.System<ExamineSystemShared>().GetExamineText(scene.Pilgrim, scene.Viewer).ToString();
            Assert.That(said, Does.Contain(server.ResolveDependency<Robust.Shared.Localization.ILocalizationManager>().GetString("wg-cathedral-feast-mask-you")));
        });

        // Everybody is called by their own name, and gives it.
        await scene.Keep("WGFeastNames");
        await scene.Do(() =>
        {
            var name = scene.Ent.GetComponent<MetaDataComponent>(scene.Viewer).EntityName;
            Assert.That(scene.Visitor.Kept, Is.EqualTo(name.Split(' ')[^1]));
            Assert.That(scene.Visitor.Own, Is.True);
        });

        // Half the squads, and no more than that.
        await scene.Keep("WGFeastOpenGraves");
        await client.WaitAssertion(() => { });
        await scene.Wait(1f);
        await client.WaitAssertion(() => Assert.That(client.EntMan.System<ClientFeastSystem>().On?.StonesUp, Is.True));

        await scene.Keep("WGFeastAlms");
        var gift = EntityUid.Invalid;
        await scene.Do(() =>
        {
            var gifts = new List<EntityUid>();
            var query = scene.Ent.EntityQueryEnumerator<WGFeastGiftComponent>();
            while (query.MoveNext(out var uid, out _))
                gifts.Add(uid);
            Assert.That(gifts, Has.Count.GreaterThan(1), "Nothing is left by the lamps.");
            gift = gifts[0];

            // Something given is worth a good turn.
            scene.News.Put(scene.Pilgrim, scene.Viewer, 45f);
            var bread = scene.Hold("FoodBreadBun");
            var used = new InteractUsingEvent(scene.Viewer, bread, scene.Pilgrim, scene.Ent.GetComponent<TransformComponent>(scene.Pilgrim).Coordinates);
            scene.Ent.EventBus.RaiseLocalEvent(scene.Pilgrim, used);
            Assert.That(used.Handled, Is.True, "They won't take it.");
            Assert.That(scene.Suspicion, Is.Zero);
            Assert.That(scene.Ent.System<SharedHandsSystem>().IsHolding(scene.Viewer, bread), Is.False);
        });

        // Whoever is after them is sent the wrong way for it, but only once they are out of sight.
        await scene.Do(() =>
        {
            var table = scene.Ent.GetComponent<WGTimetableComponent>(scene.Ground);
            var squad = scene.Ent.GetComponent<WGCathedralGarrisonComponent>(scene.Ground).Squads.First(one => one is { Errand: null, Order: null });
            var line = table.Table!.LineOf(squad.Index);
            var xform = scene.Ent.System<SharedTransformSystem>();
            var here = scene.Ent.GetComponent<TransformComponent>(scene.Viewer).Coordinates;
            var beadle = table.Bodies[line] ?? scene.Ent.System<WGTimetableSystem>().Bring((scene.Ground, table), line, here.Offset(new Vector2(4f, 0f)))!.Value;
            xform.SetCoordinates(beadle, here.Offset(new Vector2(4f, 0f)));
            scene.News.Put(beadle, scene.Viewer, WGSuspicion.Most);
            Give();
            Assert.That(scene.News.Suspicion(beadle, scene.Viewer), Is.EqualTo(WGSuspicion.Most), "They believe it, and are looking at them.");
            Assert.That(squad.Errand, Is.Null);

            xform.SetCoordinates(beadle, here.Offset(new Vector2(17f, 0f)));
            Give();
            Assert.That(scene.News.Suspicion(beadle, scene.Viewer), Is.Zero, "They are still after them.");
            Assert.That(squad.Errand?.Told, Is.True, "They aren't sent anywhere.");
            Assert.That((squad.Errand!.To - xform.GetWorldPosition(scene.Viewer)).Length(), Is.GreaterThan(30f));
            scene.Ent.DeleteEntity(beadle);

            void Give()
            {
                var gives = new InteractUsingEvent(scene.Viewer, scene.Hold("FoodBreadBun"), scene.Pilgrim, scene.Ent.GetComponent<TransformComponent>(scene.Pilgrim).Coordinates);
                scene.Ent.EventBus.RaiseLocalEvent(scene.Pilgrim, gives);
                Assert.That(gives.Handled, Is.True);
            }
        });

        // And something taken is not.
        await scene.Do(() =>
        {
            Assert.That(scene.Ent.System<SharedHandsSystem>().TryPickupAnyHand(scene.Viewer, gift, checkActionBlocker: false), Is.True);
            Assert.That(scene.Suspicion, Is.EqualTo(WGSuspicion.Most), "Nobody minds a thief.");
        });

        // It goes as it came, and what was left lying goes with it.
        await scene.Keep(null);
        await scene.Wait(1f);
        await scene.Do(() =>
        {
            Assert.That(scene.Feasts.On, Is.Null);
            Assert.That(scene.Ent.EntityExists(gift), Is.True, "What somebody took is gone.");
            var left = 0;
            var query = scene.Ent.EntityQueryEnumerator<WGFeastGiftComponent>();
            while (query.MoveNext(out _, out _))
                left++;
            Assert.That(left, Is.Zero);
        });
        await client.WaitAssertion(() => Assert.That(client.EntMan.System<ClientFeastSystem>().On, Is.Null));
        await pair.CleanReturnAsync();
    }
}
