#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.Music;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.Cathedral.Sight;
using Content.Server._WG.Cathedral.Strange;
using Content.Server._WG.Cathedral.World;
using Content.Server.Body.Components;
using Content.Server.Chat.Systems;
using Content.Server.Instruments;
using Content.Server.Power.Components;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Music;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared.Chat;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Clock;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Projectiles;
using Robust.Client.GameObjects;
using Robust.Shared.Audio.Midi;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The places on the Shard where the song doesn't carry, and what is different there.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralQuietSystem))]
public sealed class CathedralQuietTest
{
    /// <summary>Leeches sit on whoever wades in the marsh and drink until they are full, and the radio there has somebody to talk to.</summary>
    [Test]
    public async Task LeechesAndARadio()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var ent = server.EntMan;
        var leeches = ent.System<WGLeechSystem>();
        var transform = ent.System<SharedTransformSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 3);
        var land = ent.GetComponent<WGCathedralLandComponent>(ground);
        var viewer = await PlanetFixture.AttachViewer(pair, ground, ent.GetComponent<WGCathedralLayerComponent>(ground).Centre + new Vector2(0.5f, -66f));
        await PlanetFixture.RunWorldSeconds(pair, 2f);

        EntityUid radio = default, first = default;
        var full = 0f;
        await server.WaitAssertion(() =>
        {
            Assert.That(leeches.Wades(viewer), Is.False, "There is no water here.");
            var tile = transform.GetWorldPosition(viewer).Floored() - land.Origin;
            var cells = land.Plan!.Cells;
            for (var x = -2; x <= 2; x++)
            for (var y = -2; y <= 2; y++)
                cells[tile + new Vector2i(x, y)] = WGCathedralCell.Marsh;

            Assert.That(leeches.Wades(viewer), Is.True);
            full = Blood();
            while (Sitting().Count < WGLeechSystem.Most)
                Assert.That(leeches.Take(viewer), Is.True);
            Assert.That(leeches.Take(viewer), Is.False, "There is no end to them.");
            // One of them has nearly had enough.
            var drunk = typeof(WGLeechComponent).GetField(nameof(WGLeechComponent.Drunk))!;
            drunk.SetValue(ent.GetComponent<WGLeechComponent>(Sitting()[0]), 11.5f);
            first = Sitting()[0];

            radio = ent.SpawnAttachedTo("WGCathedralHutRadio", new EntityCoordinates(ground, transform.GetWorldPosition(viewer) + new Vector2(1f, 0f)));
        });
        await PlanetFixture.RunWorldSeconds(pair, 10f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.EntityExists(first), Is.False, "It is full and sits there still.");
            Assert.That(Blood(), Is.LessThan(full), "They don't drink.");
            Assert.That(ent.GetComponent<WGHutRadioComponent>(radio).Said, Is.EqualTo(1), "Nobody says anything on the radio.");
            ent.System<ChatSystem>().TrySendInGameICMessage(viewer, "Who is this?", InGameICChatType.Speak, false);
        });
        await PlanetFixture.RunWorldSeconds(pair, 5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.GetComponent<WGHutRadioComponent>(radio).Said, Is.EqualTo(2), "It doesn't answer.");
        });

        // Pulled off by the one it sits on, it is in their hand and not on them as well.
        var hands = ent.System<SharedHandsSystem>();
        var pulled = Sitting()[0];
        var seen = pair.ToClientUid(pulled);
        await pair.Client.WaitAssertion(() => Assert.That(pair.Client.EntMan.GetComponent<SpriteComponent>(seen).ContainerOccluded, Is.False, "Nobody sees it on them."));
        await server.WaitPost(() => ent.EventBus.RaiseLocalEvent(pulled, new InteractHandEvent(viewer, pulled)));
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() => Assert.That(hands.IsHolding(viewer, pulled), Is.True, "They don't have it in their hand."));
        await pair.Client.WaitAssertion(() => Assert.That(pair.Client.EntMan.GetComponent<SpriteComponent>(seen).ContainerOccluded, Is.True, "It is still drawn on them."));

        await server.WaitPost(() =>
        {
            foreach (var leech in Sitting())
                ent.DeleteEntity(leech);
            ent.DeleteEntity(pulled);
            ent.DeleteEntity(radio);
        });
        await pair.CleanReturnAsync();
        return;

        float Blood()
        {
            var blood = ent.GetComponent<BloodstreamComponent>(viewer);
            Assert.That(ent.System<SharedSolutionContainerSystem>().TryGetSolution(viewer, blood.BloodSolutionName, out _, out var solution), Is.True);
            return solution!.Volume.Float();
        }

        List<EntityUid> Sitting()
        {
            return ent.TryGetComponent<EmbeddedContainerComponent>(viewer, out var sits) ? sits.EmbeddedObjects.Where(ent.HasComponent<WGLeechComponent>).ToList() : new List<EntityUid>();
        }
    }

    /// <summary>Round a relay that works, in the marsh, in a hiding place under the ground and aboard a steadied hull it is only a place.</summary>
    [Test]
    public async Task WhereItDoesntCarry()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var ent = server.EntMan;
        var quiet = ent.System<WGCathedralQuietSystem>();
        var sight = ent.System<WGCathedralSightSystem>();
        var worlds = ent.System<WGCathedralWorldSystem>();
        var transform = ent.System<SharedTransformSystem>();
        var (_, ground) = await CathedralWorldTest.Build(pair, 3);
        var land = ent.GetComponent<WGCathedralLandComponent>(ground);
        var plan = land.Plan!;
        var viewer = await PlanetFixture.AttachViewer(pair, ground, ent.GetComponent<WGCathedralLayerComponent>(ground).Centre + new Vector2(0.5f, -66f));
        await PlanetFixture.RunWorldSeconds(pair, 2f);

        EntityUid relay = default, clock = default, guitar = default, pilgrim = default;
        await server.WaitAssertion(() =>
        {
            var beside = new EntityCoordinates(ground, transform.GetWorldPosition(viewer) + new Vector2(-1.5f, 0f));
            (clock, guitar) = (ent.SpawnAttachedTo("Wristwatch", beside), ent.SpawnAttachedTo("AcousticGuitarInstrument", beside));
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            pilgrim = CathedralTestGround.Bring(ent, ground, beside.Position, now);
            ent.System<WGTimetableSystem>().Stand(pilgrim, now, 10);

            ent.EventBus.RaiseLocalEvent(viewer, new WGCathedralShutEyesActionEvent { Performer = viewer });
            Assert.That(quiet.IsQuiet(viewer), Is.False);
            Assert.That(sight.Of(viewer), Is.EqualTo(1f));
            Assert.That(worlds.Agrees(viewer), Is.True);
            Assert.That(Free(viewer), Is.False);

            // One that needs no wire and settles at once.
            relay = ent.SpawnAttachedTo("WGLatticeRelayAnchor", new EntityCoordinates(ground, transform.GetWorldPosition(viewer) + new Vector2(3f, 0f)));
            ent.RemoveComponent<ApcPowerReceiverComponent>(relay);
            var works = ent.GetComponent<WGLatticeRelayComponent>(relay);
            (works.Fuel, works.SettleSeconds) = (600f, 1f);
        });
        await PlanetFixture.RunWorldSeconds(pair, 5f);
        await server.WaitAssertion(() =>
        {
            var at = transform.GetWorldPosition(relay);
            Assert.That(ent.GetComponent<WGLatticeAnchorComponent>(relay).Active, Is.True, "The relay doesn't work here.");
            Assert.That(quiet.IsQuiet(viewer), Is.True);
            Assert.That(quiet.IsPlain(viewer), Is.True);
            Assert.That(sight.Of(viewer), Is.Zero, "They see it as it is sung, and it isn't.");
            Assert.That(worlds.Agrees(viewer), Is.False, "The Coda is no other here than anywhere.");
            Assert.That(Free(viewer), Is.True, "A die counts.");
            Assert.That(ent.GetComponent<WGShutEyesComponent>(viewer).Quiet, Is.True);
            Assert.That(ent.GetComponent<WGCathedralVisitorComponent>(viewer).Quiet, Is.True);
            Assert.That(ent.System<WGCathedralHintSystem>().Knows(viewer, WGCathedralHint.Quiet), Is.True, "They hear nothing and think nothing of it.");
            Assert.That(quiet.IsQuiet(ground, at + new Vector2(0f, -WGCathedralQuietSystem.Relay + 0.5f)), Is.True);
            Assert.That(quiet.IsQuiet(ground, at + new Vector2(0f, -WGCathedralQuietSystem.Relay - 0.5f)), Is.False);
            Assert.That(quiet.IsQuiet(land.Below!.Value, at), Is.False, "It is heard through the ground.");
            Assert.That(Laws(), Is.Empty, "Some of its laws hold where the song doesn't carry.");
        });
        Assert.That(await MarksAfterARun(), Is.EqualTo(1), "A chapel knows that somebody runs where the song doesn't carry.");
        await server.WaitPost(() => ent.DeleteEntity(relay));
        await PlanetFixture.RunWorldSeconds(pair, 3.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(quiet.IsQuiet(viewer), Is.False, "The relay is gone and it is quiet still.");
            Assert.That(ent.GetComponent<WGShutEyesComponent>(viewer).Quiet, Is.False);
            Assert.That(sight.Of(viewer), Is.EqualTo(1f));
            Assert.That(Laws(), Is.EquivalentTo(new[] { "canon", "clock", "book", "chance", "pulse", "tune", "call" }), "The relay is gone, and not all of them hold again.");
        });
        Assert.That(await MarksAfterARun(), Is.Zero, "They run, and it costs them nothing.");
        await server.WaitAssertion(() =>
        {
            // The marsh is wherever its water is.
            var tile = transform.GetWorldPosition(viewer).Floored() - land.Origin;
            var was = plan.Cells.TryGetValue(tile, out var cell) ? cell : (WGCathedralCell?) null;
            foreach (var (kind, is_) in new[] { (WGCathedralCell.Marsh, true), (WGCathedralCell.Reeds, true), (WGCathedralCell.Bridge, true), (WGCathedralCell.OpenGrave, false) })
            {
                plan.Cells[tile] = kind;
                Assert.That(quiet.IsQuiet(viewer), Is.EqualTo(is_), kind.ToString());
            }

            if (was is { } old)
                plan.Cells[tile] = old;
            else
                plan.Cells.Remove(tile);

            // Somebody hides from it under the ground.
            var hides = plan.CryptSites.Where(site => site.Kind == WGCathedralSiteKind.Hide).ToList();
            Assert.That(hides, Is.Not.Empty, "Nobody hides in the crypts.");
            Assert.That(quiet.IsQuiet(land.Below!.Value, land.Origin + hides[0].Bounds.Center), Is.True);
            Assert.That(quiet.IsQuiet(ground, land.Origin + hides[0].Bounds.Center), Is.False);

            // A crew's own ship is its own ground while it is steadied.
            var hull = ent.System<SharedMapSystem>().CreateGridEntity(ent.GetComponent<MapComponent>(ground).MapId);
            transform.SetWorldPosition(hull, transform.GetWorldPosition(viewer) + new Vector2(0f, -8f));
            ent.System<SharedMapSystem>().SetTile(hull, Vector2i.Zero, new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId));
            transform.SetCoordinates(viewer, new EntityCoordinates(hull, new Vector2(0.5f, 0.5f)));
            Assert.That(quiet.IsQuiet(viewer), Is.False);
            var shelter = ent.EnsureComponent<WGLatticeShelterComponent>(hull);
            Assert.That(quiet.IsPlain(viewer), Is.True);
            shelter.StopsTaking = false;
            Assert.That(quiet.IsPlain(viewer), Is.False);
            transform.SetCoordinates(viewer, new EntityCoordinates(ground, transform.GetWorldPosition(viewer)));
            ent.DeleteEntity(hull);

            // With all six chapels gone nobody sings.
            ent.GetComponent<WGCathedralLayerComponent>(ground).Lapsed = 0b111111;
            Assert.That(quiet.IsQuiet(viewer), Is.True);
        });
        await pair.CleanReturnAsync();
        return;

        bool Free(EntityUid thing)
        {
            var ev = new WGLeftToChanceEvent(thing);
            ent.EventBus.RaiseEvent(EventSource.Local, ref ev);
            return ev.Free;
        }

        // Which of these happen as they do wherever the song carries.
        List<string> Laws()
        {
            var laws = new List<string>();
            var canon = ent.System<WGCathedralCanonSystem>();
            var waits = canon.Waiting;
            canon.Bang(transform.GetMapCoordinates(viewer));
            Holds("canon", canon.Waiting > waits);
            Holds("clock", ent.GetComponent<ClockComponent>(clock).StuckTime != null);

            var books = ent.System<WGOpenBookSystem>();
            books.Clear();
            var sheet = ent.SpawnAttachedTo("Paper", ent.GetComponent<TransformComponent>(viewer).Coordinates);
            ent.EventBus.RaiseLocalEvent(sheet, new PaperComponent.PaperInputTextMessage("Go at the stroke") { Actor = viewer });
            Holds("book", books.Clear() > 0);

            var thrown = new WGThrownAtRandomEvent(viewer);
            ent.EventBus.RaiseEvent(EventSource.Local, ref thrown);
            Holds("chance", thrown.To != null);

            var listened = new WGListenedEvent(pilgrim);
            ent.EventBus.RaiseEvent(EventSource.Local, ref listened);
            Holds("pulse", listened.Heard != null);

            var played = new WGNotesPlayedEvent(guitar, viewer, new[] { RobustMidiEvent.NoteOn(0, 60, 90, 0) });
            ent.EventBus.RaiseEvent(EventSource.Local, ref played);
            Holds("tune", ent.GetComponentOrNull<WGCathedralMusicComponent>(ground)?.Echoes.Count > 0);

            ent.System<WGCathedralNewsSystem>().Forgive(viewer);
            ent.System<ChatSystem>().TrySendInGameICMessage(viewer, Loc.GetString($"wg-cathedral-call-{WGTimetableSystem.Missing}"), InGameICChatType.Speak, false, ignoreActionBlocker: true);
            Holds("call", ent.System<WGTimetableSystem>().AsksWhoIsMissing(viewer, 1f));
            return laws;

            void Holds(string law, bool holds)
            {
                if (holds)
                    laws.Add(law);
            }
        }

        // How many of its marks somebody has left who has one and runs up and down.
        async Task<int> MarksAfterARun()
        {
            WGPenitentComponent way = default!;
            await server.WaitPost(() =>
            {
                way = ent.EnsureComponent<WGPenitentComponent>(viewer);
                ent.System<WGPenitentSystem>().Mark((viewer, way), WGCathedralChapelKind.Belfry);
                // One they have only just been given isn't lost at once.
                typeof(WGPenitentComponent).GetField(nameof(WGPenitentComponent.NextLoss))!.SetValue(way, System.TimeSpan.Zero);
            });
            for (var i = 0; i < 5; i++)
            {
                await server.WaitPost(() => CathedralTestGround.Hold(ent, viewer, i % 2 == 0 ? Vector2.UnitY : -Vector2.UnitY));
                await PlanetFixture.RunWorldSeconds(pair, 0.4f);
            }

            await server.WaitPost(() => CathedralTestGround.Hold(ent, viewer));
            return way.Marks.Count;
        }
    }
}
