#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral;
using Content.Server._WG.Cathedral.Crypts;
using Content.Server._WG.Cathedral.Dissenters;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Memory;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Sight;
using Content.Server._WG.Lattice;
using Content.Server._WG.Numob;
using Content.Server.Chat.Systems;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Lattice;
using Content.Shared.Chat;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The recorders in the crypts: which there are, and what taking or playing one does.</summary>
[TestFixture]
[TestOf(typeof(WGCryptBoxSystem))]
[TestOf(typeof(WGLastRecorderSystem))]
public sealed class CathedralCryptsTest
{
    [Test]
    public async Task TheRecorders()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var transform = em.System<SharedTransformSystem>();
        var chat = em.System<ChatSystem>();
        var boxes = em.System<WGCryptBoxSystem>();
        var tables = em.System<WGTimetableSystem>();
        var sight = em.System<WGCathedralSightSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 3);
        var land = em.GetComponent<WGCathedralLandComponent>(ground);
        var table = em.GetComponent<WGTimetableComponent>(ground);
        var below = land.Below!.Value;
        var middle = land.Origin + new Vector2(0.5f, 0.5f);
        var viewer = await PlanetFixture.AttachViewer(pair, below, middle + land.Plan!.RoundRoom + new Vector2(2f, 0f));
        await PlanetFixture.RunWorldSeconds(pair, 2.5f);

        List<Entity<WGRecorderComponent>> All() => em.AllEntities<WGRecorderComponent>().ToList();
        void Says(EntityUid who, string line, bool whisper = false) => chat.TrySendInGameICMessage(who, line, whisper ? InGameICChatType.Whisper : InGameICChatType.Speak, false, ignoreActionBlocker: true);

        // Six from the roads, each on a passage's floor beside a shelf, well apart, and with a name and three lines on it.
        Entity<WGRecorderComponent> first = default, second = default;
        await server.WaitAssertion(() =>
        {
            var all = All();
            Assert.That(all, Has.Count.EqualTo(WGCryptBoxSystem.Pilgrims));
            Assert.That(all.Select(box => box.Comp.Set), Is.Unique);
            Assert.That(all.Select(box => box.Comp.Walks), Is.Unique);
            foreach (var box in all)
            {
                Assert.That(box.Comp.Lines, Has.Count.EqualTo(3));
                Assert.That(box.Comp.Whose, Is.Not.Empty);
                Assert.That(land.Plan.Crypts[box.Comp.Stands!.Value - land.Origin], Is.EqualTo(WGCathedralCell.Passage));
                Assert.That(all.Where(other => other.Owner != box.Owner).Min(other => (other.Comp.Stands!.Value - box.Comp.Stands.Value).Length), Is.GreaterThanOrEqualTo(12f));
            }

            Assert.That(em.GetComponent<WGCryptGapsComponent>(below).Gaps, Is.Empty);
            (first, second) = (all[0], all[1]);
        });

        // Where one is taken the shelves are quiet, until another is put there.
        var gap = first.Comp!.Stands!.Value;
        await server.WaitAssertion(() => Assert.That(em.System<SharedHandsSystem>().TryPickupAnyHand(viewer, first, checkActionBlocker: false), Is.True));
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        await server.WaitPost(() =>
        {
            Assert.That(em.GetComponent<WGCryptGapsComponent>(below).Gaps, Is.EqualTo(new[] { gap }));
            transform.SetCoordinates(second, new EntityCoordinates(below, gap + new Vector2(1.5f, 0.5f)));
        });
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        await server.WaitAssertion(() =>
        {
            // The one that was put there has left a gap of its own.
            Assert.That(em.GetComponent<WGCryptGapsComponent>(below).Gaps, Has.Count.EqualTo(1).And.Not.Contain(gap));
        });

        // Beside somebody else it is only a box. Beside whoever is on it, twice in a row, it wakes them.
        var place = new EntityCoordinates(ground, middle + new Vector2(0f, -75f));
        EntityUid owner = default, other = default;
        await server.WaitPost(() =>
        {
            transform.SetCoordinates(viewer, place);
            owner = tables.Bring((ground, table), first.Comp.Walks, place)!.Value;
            other = tables.Bring((ground, table), second.Comp!.Walks, place)!.Value;
        });
        async Task Play(int walks)
        {
            await server.WaitAssertion(() =>
            {
                // Whoever nobody is near is put away, so they are brought back to the road each time.
                tables.Bring((ground, table), walks, place);
                transform.SetCoordinates(viewer, place);
                Assert.That(boxes.Play(first, viewer), Is.True, "It doesn't play.");
                Assert.That(boxes.Play(first, viewer), Is.False, "It talks over itself.");
            });
            await PlanetFixture.RunWorldSeconds(pair, 4.2f);
        }

        await server.WaitPost(() => transform.SetCoordinates(owner, new EntityCoordinates(ground, middle + new Vector2(20f, -75f))));
        await Play(second.Comp!.Walks);
        await Play(second.Comp.Walks);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<WGDissenterComponent>(other) || em.HasComponent<WGDissenterComponent>(owner), Is.False));

        var walks = first.Comp.Walks;
        await Play(walks);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGDissenterComponent>(owner), Is.False, "Once is enough.");
            Assert.That(em.HasComponent<WGTimetableWalkerComponent>(owner), Is.True);
        });
        await Play(walks);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(em.HasComponent<WGDissenterComponent>(owner), Is.True, "They don't know themselves.");
                Assert.That(em.HasComponent<WGTimetableWalkerComponent>(owner), Is.False);
                Assert.That(em.HasComponent<WGWatcherComponent>(owner), Is.False);
                Assert.That(em.GetComponent<WGPilgrimComponent>(owner).EyesOpen, Is.True);
                Assert.That(em.GetComponent<MetaDataComponent>(owner).EntityName, Is.EqualTo(first.Comp.Whose));
                Assert.That(table.Gone[walks], Is.True, "Somebody walks in their place.");
                Assert.That(em.System<MobOrdersSystem>().AnswersTo(owner, viewer), Is.True);
            });
            Assert.That(em.System<MobCommandSystem>().TryGetCommand(owner, out var kind, out _), Is.True);
            Assert.That(kind, Is.EqualTo(MobCommandKind.Follow));

            // Home.
            var maps = em.System<SharedMapSystem>();
            maps.CreateMap(out var id);
            var station = maps.CreateGridEntity(id);
            maps.SetTile(station, Vector2i.Zero, new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId));
            em.EnsureComponent<StationMemberComponent>(station);
            transform.SetCoordinates(owner, new EntityCoordinates(station, new Vector2(0.5f, 0.5f)));
        });
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        await server.WaitAssertion(() => Assert.That(em.GetComponent<WGDissenterComponent>(owner).Ashore, Is.Not.Null, "They never come home."));

        // The one that is recording keeps the last five things, whoever said them, and nothing that was whispered.
        await server.WaitPost(() => transform.SetCoordinates(viewer, new EntityCoordinates(below, middle + land.Plan.RoundRoom + new Vector2(2f, 0f))));
        for (var i = 1; i <= 7; i++)
        {
            var line = $"Line number {i}.";
            await server.WaitPost(() => Says(viewer, line, whisper: line.Contains('7')));
            await pair.RunTicksSync(2);
        }

        await server.WaitAssertion(() =>
        {
            var last = em.System<WGLastRecorderSystem>();
            Assert.That(em.AllEntities<WGLastRecorderComponent>().Count(), Is.EqualTo(1));
            Assert.That(last.Heard.Select(said => said.Line), Is.EqualTo(Enumerable.Range(2, 5).Select(i => $"Line number {i}.")));
            Assert.That(em.System<WGCathedralMemorySystem>().Now()!.Said?.Line, Is.EqualTo("Line number 6."));

            // Whoever joins has a box of what they said before that.
            em.System<WGChoirSystem>().Join(viewer);
            Says(viewer, "We are all here.");
        });
        await PlanetFixture.RunWorldSeconds(pair, 2f);

        // Early in a breath, so that what follows is all in the same one.
        var timing = server.ResolveDependency<IGameTiming>();
        await CathedralTestGround.Done(pair, () => WGCathedralBreath.At(timing.CurTime) is > 1 and < 40, 10);
        var breath = WGCathedralBreath.Count(timing.CurTime);
        await server.WaitAssertion(() =>
        {
            var name = em.GetComponent<MetaDataComponent>(viewer).EntityName;
            var theirs = All().Where(box => box.Comp.Kind == WGRecorderKind.Joined).ToList();
            Assert.That(theirs, Has.Count.EqualTo(1),
                $"They have no box: joined are {string.Join(", ", em.System<WGCathedralSystem>().Joined.Select(voice => $"{voice.Name} with {voice.Lines.Count} lines"))}, "
                + $"they are {name}, and there are {string.Join(", ", All().Select(box => $"{box.Comp.Kind} {box.Comp.Whose}"))}.");
            Assert.That(theirs[0].Comp.Whose, Is.EqualTo(name));
            Assert.That(theirs[0].Comp.Lines.Select(said => said.Line), Is.EqualTo(Enumerable.Range(2, 5).Select(i => $"Line number {i}.")));

            // For as long as it plays beside them they see the world as it is.
            Assert.That(sight.IsShut(viewer), Is.True);
            transform.SetCoordinates(theirs[0], em.GetComponent<TransformComponent>(viewer).Coordinates);
            Assert.That(boxes.Play(theirs[0], viewer), Is.True);
            Assert.That(sight.IsShut(viewer), Is.False, "It means nothing to them.");
        });
        await PlanetFixture.RunWorldSeconds(pair, 6f);
        async Task Again(bool shut, string wrong)
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(sight.IsShut(viewer), Is.True, "They never shut their eyes again.");
                Assert.That(boxes.Play(All().Single(box => box.Comp.Kind == WGRecorderKind.Joined), viewer), Is.True);
                Assert.That(sight.IsShut(viewer), Is.EqualTo(shut), wrong);
            });
        }

        // Only once a breath, whoever holds it.
        await Again(true, "Somebody can hold their eyes open with it.");
        await CathedralTestGround.Done(pair, () => WGCathedralBreath.Count(timing.CurTime) > breath && WGCathedralBreath.At(timing.CurTime) > 1, 10);
        await Again(false, "It has done all it ever will.");
        await PlanetFixture.RunWorldSeconds(pair, 6f);
        await server.WaitAssertion(() =>
        {
            var name = em.GetComponent<MetaDataComponent>(viewer).EntityName;
            Assert.That(boxes.Clear(name), Is.EqualTo(1));
            Assert.That(All().Single(box => box.Comp.Kind == WGRecorderKind.Joined).Comp.Lines, Is.Empty);

            // One that was wiped doesn't cost the next to join theirs.
            em.RemoveComponent<WGChoirMemberComponent>(viewer);
            em.System<MetaDataSystem>().SetEntityName(viewer, "Ada Marsh");
            Says(viewer, "Somebody else.");
            em.System<WGChoirSystem>().Join(viewer);
        });
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() =>
        {
            var name = em.GetComponent<MetaDataComponent>(viewer).EntityName;
            Assert.That(All().Where(box => box.Comp.Kind == WGRecorderKind.Joined).Select(box => box.Comp.Whose), Has.Member(name).And.Exactly(2).Items);
        });

        await pair.CleanReturnAsync();
    }
}
