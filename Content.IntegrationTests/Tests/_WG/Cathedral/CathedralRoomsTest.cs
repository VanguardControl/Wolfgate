#nullable enable
using System;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.Lattice;
using Content.Server._WG.Shipyard;
using Content.Server.Chat.Systems;
using Content.Server.Forensics;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._Mono.Ships.Components;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Rooms;
using Content.Shared._WG.Lattice;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.Chat;
using Content.Shared.Doors;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Paper;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>What the church's rooms do for somebody who comes to them.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralFontSystem))]
public sealed class CathedralRoomsTest
{
    [Test]
    public async Task TheRooms()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var transform = em.System<SharedTransformSystem>();
        var chat = em.System<ChatSystem>();
        var news = em.System<WGCathedralNewsSystem>();
        var way = em.System<WGPenitentSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 3);
        var centre = em.GetComponent<WGCathedralLayerComponent>(ground).Centre;
        var chapel = em.GetComponent<WGCathedralChapelsComponent>(ground).Chapels[0];
        EntityCoordinates At(Vector2 at) => new(ground, centre + at);
        var viewer = await PlanetFixture.AttachViewer(pair, ground, centre + new Vector2(0.5f, -56.5f));
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);

        // The Vestry's racks: a robe and a hood on each.
        await server.WaitAssertion(() =>
        {
            var racks = em.AllEntities<WGRobeRackComponent>().ToList();
            Assert.That(racks, Has.Count.EqualTo(8));
            Assert.That(racks.SelectMany(rack => rack.Comp.Hung).Count(em.EntityExists), Is.EqualTo(16));
            var taken = racks[0].Comp.Hung[0];
            transform.SetCoordinates(taken, At(new Vector2(0.5f, -56.5f)));
            em.System<WGCathedralVestrySystem>().Fill(racks[0]);
            Assert.That(racks[0].Comp.Hung[0], Is.Not.EqualTo(taken), "The rack stays empty.");
            em.DeleteEntity(taken);
        });

        // The font: no Drift, no name, and little to be made of whoever washed there, until they say who they are.
        var pilgrim = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            em.System<WGDriftMindSystem>().Add(viewer, 40f, WGDriftFlavour.Unmooring);
            pilgrim = em.System<WGTimetableSystem>().MakePilgrim((ground, em.GetComponent<WGTimetableComponent>(ground)), 5, At(new Vector2(0.5f, -53.5f)));
            news.Put(pilgrim, viewer, 60f);
            em.System<WGCathedralFontSystem>().Wash(viewer, TimeSpan.FromMinutes(10));
            Assert.That(em.GetComponent<WGDriftComponent>(viewer).Mind, Is.Zero);
            Assert.That(news.Suspicion(pilgrim, viewer), Is.Zero);
            var name = new TransformSpeakerNameEvent(viewer, "Somebody Real");
            em.EventBus.RaiseLocalEvent(viewer, name);
            Assert.That(name.VoiceName, Is.EqualTo(Robust.Shared.Localization.Loc.GetString("wg-cathedral-font-someone")));
        });
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() =>
        {
            var name = em.GetComponent<MetaDataComponent>(viewer).EntityName;
            Assert.That(Identity.Name(viewer, em), Is.Not.EqualTo(name), "They are known by their face.");
            Assert.That(em.GetComponent<WGCathedralVisitorComponent>(viewer).Kept, Is.Empty, "A place is still kept for them.");
            news.Put(pilgrim, viewer, 60f);
        });
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(news.Suspicion(pilgrim, viewer), Is.LessThanOrEqualTo(WGSuspicion.NamelessMost));
            em.DeleteEntity(pilgrim);
            chat.TrySendInGameICMessage(viewer, $"I am {em.GetComponent<MetaDataComponent>(viewer).EntityName}.", InGameICChatType.Speak, ChatTransmitRange.Normal, ignoreActionBlocker: true);
        });
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGNamelessComponent>(viewer), Is.False, "Saying their name doesn't give it back.");
            Assert.That(em.GetComponent<WGCathedralVisitorComponent>(viewer).Kept, Is.Not.Empty);

            // On the evening everybody goes by their own name, it leaves them theirs.
            var feasts = em.System<WGCathedralFeastSystem>();
            feasts.Keep("WGFeastNames");
            em.System<WGCathedralFontSystem>().Wash(viewer, TimeSpan.FromMinutes(10));
            Assert.That(em.HasComponent<WGNamelessComponent>(viewer), Is.False, "It takes their name all the same.");
            feasts.Keep(null);
        });

        // Lost property: it lies through two breaths with nobody by, and then it is in the porch. None of them goes where the Sultan's hymn is sung.
        EntityUid lost = default, icon = default;
        var breath = 0L;
        var hands = em.System<SharedHandsSystem>();
        var lostProperty = em.System<WGLostPropertySystem>();
        var elsewhere = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            lost = em.SpawnAttachedTo("FlashlightLantern", em.GetComponent<TransformComponent>(viewer).Coordinates);
            em.EnsureComponent<ForensicsComponent>(lost).Fingerprints.Add("somebody's");
            Assert.That(hands.TryPickupAnyHand(viewer, lost, checkActionBlocker: false), Is.True);
            Assert.That(hands.TryDrop(viewer, lost, checkActionBlocker: false), Is.True);
            breath = WGCathedralBreath.Count(server.ResolveDependency<IGameTiming>().CurTime);
            Assert.That(lostProperty.Gather(breath + 3), Is.Zero, "It is taken from under their nose.");
            transform.SetCoordinates(viewer, chapel.Centre);
            Assert.That(lostProperty.Gather(breath + 1), Is.Zero, "It is taken too soon.");
            icon = CathedralTestGround.Icon(em, At(new Vector2(0.5f, -56.5f)));
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(lostProperty.Gather(breath + 3), Is.Zero, "Somebody has gone where the song doesn't carry for it.");
            em.DeleteEntity(icon);
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(lostProperty.Gather(breath + 3), Is.EqualTo(1));
            Assert.That(em.GetComponent<TransformComponent>(lost).ParentUid, Is.EqualTo(em.AllEntities<WGPigeonholesComponent>().First().Owner).Or.Not.EqualTo(ground));
            Assert.That(em.HasComponent<ForensicsComponent>(lost), Is.False, "It has been handled and not wiped.");
            Assert.That(lostProperty.Take(viewer, viewer), Is.EqualTo(1));
            Assert.That(em.GetComponent<TransformComponent>(lost).ParentUid, Is.EqualTo(ground));

            // Lost again, it waits for as long as they are there. Once they have gone it is the Reliquary's.
            transform.SetCoordinates(viewer, At(new Vector2(0.5f, -58.5f)));
            transform.SetCoordinates(lost, At(new Vector2(0.5f, -58.5f)));
            Assert.That(hands.TryPickupAnyHand(viewer, lost, checkActionBlocker: false) && hands.TryDrop(viewer, lost, checkActionBlocker: false), Is.True);
            transform.SetCoordinates(viewer, chapel.Centre);
            Assert.That(lostProperty.Gather(breath + 3), Is.EqualTo(1));
            lostProperty.GiveUp();
            Assert.That(em.GetComponent<TransformComponent>(lost).ParentUid, Is.Not.EqualTo(ground), "It is given away under their nose.");
            transform.SetCoordinates(viewer, elsewhere.GridCoords);
            lostProperty.GiveUp();
            Assert.That(em.HasComponent<WGCathedralReliquaryComponent>(em.GetComponent<TransformComponent>(lost).ParentUid), Is.True, "It isn't in the Reliquary.");
            transform.SetCoordinates(viewer, chapel.Centre);
            Assert.That(lostProperty.Take(viewer, viewer), Is.Zero);
        });

        // The Penitent's Way: standing still in a chapel marks them, and with all six the doors open for them alone.
        await PlanetFixture.RunWorldSeconds(pair, 18f);
        await server.WaitAssertion(() =>
        {
            var marked = em.GetComponent<WGPenitentComponent>(viewer);
            Assert.That(marked.Marks, Is.EqualTo(new[] { chapel.Kind }), "Standing in it for a while does nothing.");
            Assert.That(em.GetComponent<WGCathedralVisitorComponent>(viewer).Cap, Is.EqualTo(WGSuspicion.PenitentMost));
            Assert.That(way.IsPenitent(viewer), Is.False);
            var stranger = em.SpawnAttachedTo("MobHuman", At(new Vector2(0.5f, -52.5f)));
            transform.SetCoordinates(viewer, At(new Vector2(0.5f, -52.5f)));
            var door = em.AllEntities<WGOneWayDoorComponent>().First(one => one.Comp.Toll).Owner;
            bool Opens(EntityUid who)
            {
                var opened = new BeforeDoorOpenedEvent { User = who };
                em.EventBus.RaiseLocalEvent(door, opened);
                return !opened.Cancelled;
            }

            Assert.That(Opens(viewer), Is.False);
            foreach (var kind in Enum.GetValues<WGCathedralChapelKind>())
                way.Mark((viewer, marked), kind);
            Assert.That(way.IsPenitent(viewer), Is.True);
            Assert.That(Opens(viewer), Is.True, "The doors stay shut for a penitent.");
            Assert.That(Opens(stranger), Is.False, "They open for somebody who walked none of it.");
            em.DeleteEntity(stranger);

            // One shot, and they have walked none of it either.
            news.Heard(viewer, WGSuspicion.Word, WGSuspicion.WordReach);
            Assert.That(way.IsPenitent(viewer), Is.True, "It takes no more than a word.");
            news.Heard(viewer, WGSuspicion.Shot, WGSuspicion.ShotReach);
            Assert.That(way.OnTheWay(viewer), Is.False, "They are a penitent with a gun.");
            Assert.That(marked.Shunned, Is.GreaterThan(server.ResolveDependency<IGameTiming>().CurTime + WGPenitentSystem.Shuns / 2));
            news.Forgive(viewer);
        });

        // A ship whose crew died: what they said is heard in the chapel, and what they whispered isn't.
        var maps = em.System<SharedMapSystem>();
        var logs = em.System<WGCathedralShipLogSystem>();
        await server.WaitAssertion(() =>
        {
            var ship = maps.CreateGridEntity(em.GetComponent<TransformComponent>(ground).MapID);
            transform.SetWorldPosition(ship, centre + new Vector2(0f, 900f));
            for (var x = 0; x < 4; x++)
                maps.SetTile(ship, new Vector2i(x, 0), new Tile(1));
            em.EnsureComponent<VesselComponent>(ship).VesselId = "Guppy";
            em.System<MetaDataSystem>().SetEntityName(ship, "ISV Late Supper");
            transform.SetCoordinates(viewer, new EntityCoordinates(ship, new Vector2(1.5f, 0.5f)));
            chat.TrySendInGameICMessage(viewer, "Close the hatch.", InGameICChatType.Speak, ChatTransmitRange.Normal, ignoreActionBlocker: true);
            chat.TrySendInGameICMessage(viewer, "I hate this.", InGameICChatType.Whisper, ChatTransmitRange.Normal, ignoreActionBlocker: true);
            em.System<MobStateSystem>().ChangeMobState(viewer, MobState.Dead);
            Assert.That(logs.Lost(), Is.Empty);
            transform.SetCoordinates(viewer, At(new Vector2(0.5f, -56.5f)));
            em.DeleteEntity(ship);
            em.System<MobStateSystem>().ChangeMobState(viewer, MobState.Alive);
            var gone = logs.Lost();
            Assert.That(gone, Has.Count.EqualTo(1));
            Assert.That(gone[0].Name, Is.EqualTo("ISV Late Supper"));
            Assert.That(gone[0].Last.Select(line => line.Line), Is.EqualTo(new[] { "Close the hatch." }));

            // One that was sold, with a death aboard or without, hangs nowhere.
            var sold = maps.CreateGridEntity(em.GetComponent<TransformComponent>(ground).MapID);
            transform.SetWorldPosition(sold, centre + new Vector2(0f, 900f));
            maps.SetTile(sold, new Vector2i(1, 0), new Tile(1));
            em.EnsureComponent<VesselComponent>(sold).VesselId = "Guppy";
            transform.SetCoordinates(viewer, new EntityCoordinates(sold, new Vector2(1.5f, 0.5f)));
            chat.TrySendInGameICMessage(viewer, "She was a good ship.", InGameICChatType.Speak, ChatTransmitRange.Normal, ignoreActionBlocker: true);
            em.System<MobStateSystem>().ChangeMobState(viewer, MobState.Dead);
            transform.SetCoordinates(viewer, At(new Vector2(0.5f, -56.5f)));
            var sale = new ShipSoldEvent(sold, ground, ground, 0);
            em.EventBus.RaiseEvent(EventSource.Local, ref sale);
            em.DeleteEntity(sold);
            em.System<MobStateSystem>().ChangeMobState(viewer, MobState.Alive);
            Assert.That(logs.Lost(), Has.Count.EqualTo(1), "A ship that was sold is lost.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Two sleep in the Vestry through somebody who walks past them, and not through somebody who talks. Others sit there after the next rise.</summary>
    [Test]
    public async Task AsleepInTheVestry()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var watch = await CathedralNewsTest.Build(pair, 3);
        var (server, em) = (pair.Server, watch.Ent);
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + new Vector2(-13.5f, 27.5f));
        EntityUid[] Seated() => em.AllEntities<WGDozerSeatComponent>().Select(seat => seat.Comp.Who).OfType<EntityUid>().ToArray();
        var first = Array.Empty<EntityUid>();
        await server.WaitAssertion(() =>
        {
            first = Seated();
            Assert.That(first, Has.Length.EqualTo(2));
            foreach (var one in first)
            {
                Assert.That(em.HasComponent<SleepingComponent>(one), Is.True, "They are awake.");
                Assert.That(em.GetComponent<BuckleComponent>(one).Buckled, Is.True, "They have slid off.");
            }
        });

        await server.WaitPost(() => CathedralTestGround.Hold(em, viewer, -Vector2.UnitX, walks: true));
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitPost(() => CathedralTestGround.Hold(em, viewer));
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(first.All(em.HasComponent<SleepingComponent>), Is.True, "Somebody who walks past wakes them.");
            Assert.That(first.Select(one => watch.News.Suspicion(one, viewer)), Has.All.Zero, "They notice somebody in their sleep.");
            watch.Speak(viewer, "Is this the right door?");
        });
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() =>
        {
            foreach (var one in first)
            {
                Assert.That(em.HasComponent<SleepingComponent>(one) || em.HasComponent<WGDozerComponent>(one), Is.False, "They sleep on.");
                Assert.That(em.GetComponent<BuckleComponent>(one).Buckled, Is.False);
                Assert.That(em.GetComponent<HTNComponent>(one).SleepPlayerCheckRangeOverride, Is.Not.EqualTo(NPCSystem.ManualSleepRange), "They never think again.");
            }

            Assert.That(em.System<WGCathedralGarrisonSystem>().Heard(5).Any(one => (one.At - watch.Centre - new Vector2(-17.5f, 29.5f)).Length() < 5f), Is.True, "Nobody hears them ask.");
        });

        await server.WaitPost(() => watch.Put(viewer, new Vector2(0.5f, -56.5f)));
        Assert.That(await watch.Until(() => first.All(one => !em.EntityExists(one)), 60), Is.True, "They never go home.");
        await pair.CleanReturnAsync();
    }

    /// <summary>What is written on the ground is in the open book a breath later, fair and under the kept name. Nothing else gets in.</summary>
    [Test]
    public async Task TheOpenBook()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var transform = em.System<SharedTransformSystem>();
        var books = em.System<WGOpenBookSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 3);
        var centre = em.GetComponent<WGCathedralLayerComponent>(ground).Centre;
        var viewer = await PlanetFixture.AttachViewer(pair, ground, centre + new Vector2(0.5f, -56.5f));
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);

        void Write(EntityUid sheet, string text)
        {
            em.EventBus.RaiseLocalEvent(sheet, new PaperComponent.PaperInputTextMessage(text) { Actor = viewer });
        }

        var book = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            book = em.AllEntities<WGOpenBookComponent>().Single();
            Assert.That(em.GetComponent<PaperComponent>(book).EditingDisabled, Is.True);
            books.Clear();

            var sheet = em.SpawnAttachedTo("Paper", em.GetComponent<TransformComponent>(viewer).Coordinates);
            Write(sheet, "The lock is [bold]four one nine[/bold]");
            Write(sheet, em.GetComponent<PaperComponent>(sheet).Content + "\nGo at the stroke");

            var signed = em.SpawnAttachedTo("Paper", em.GetComponent<TransformComponent>(viewer).Coordinates);
            em.System<PaperSystem>().TryStamp((signed, em.GetComponent<PaperComponent>(signed)), new StampDisplayInfo { StampedName = "Somebody" }, string.Empty);
            Write(signed, "A form");
            Assert.That(books.Read(), Is.Empty, "It is there at once.");
        });
        await PlanetFixture.RunWorldSeconds(pair, (float) WGCathedralBreath.Length + 1f);
        await server.WaitAssertion(() =>
        {
            var lines = books.Read().ToList();
            var kept = em.GetComponent<WGCathedralVisitorComponent>(viewer).Kept;
            Assert.That(lines, Has.Count.EqualTo(2), string.Join(" / ", lines));
            Assert.That(lines[0], Does.Contain("The lock is four one nine").And.Contain(kept));
            Assert.That(lines[1], Does.Contain("Go at the stroke").And.Not.Contain("four one nine"));
            Assert.That(em.GetComponent<PaperComponent>(book).Content, Does.Contain("Go at the stroke"));

            // Carried off, it is only a book.
            var sheet = em.SpawnAttachedTo("Paper", em.GetComponent<TransformComponent>(viewer).Coordinates);
            transform.SetCoordinates(book, new EntityCoordinates(ground, centre + new Vector2(0.5f, -56.5f)));
            Write(sheet, "Where is it");
        });
        await PlanetFixture.RunWorldSeconds(pair, (float) WGCathedralBreath.Length + 1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(books.Read().Count(), Is.EqualTo(2), "It is written in wherever it lies.");
            Assert.That(books.Clear(), Is.EqualTo(2));
            Assert.That(em.GetComponent<PaperComponent>(book).Content, Is.Empty);
        });
        await pair.CleanReturnAsync();
    }
}
