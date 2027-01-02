#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Prisoners;
using Content.Server._WG.Lattice;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Storage.Components;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared.Atmos.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Storage.Components;
using Content.Shared.Traits.Assorted;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The Cells: who is brought there, how they are asked and let go, and that there is always a way out.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralCellSystem))]
public sealed class CathedralCellTest
{
    private const WGCathedralChapelKind Kind = WGCathedralChapelKind.Cells;

    private static List<InteractionVerb> Verbs(IEntityManager ent, EntityUid target, EntityUid user)
    {
        return ent.System<SharedVerbSystem>().GetLocalVerbs(target, user, typeof(InteractionVerb), force: true).OfType<InteractionVerb>().ToList();
    }

    internal static InteractionVerb? Verb(IEntityManager ent, EntityUid target, EntityUid user, string text)
    {
        return Verbs(ent, target, user).FirstOrDefault(verb => verb.Text == Loc.GetString(text));
    }

    /// <summary>Somebody downed in front of a squad wakes in a cell, treated and stripped of their gear, and the squad goes back to its round.</summary>
    [Test]
    public async Task TheDownedAreCarriedOff()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 5);
        var (viewer, _, squad) = await watch.MeetSquad();
        var cells = watch.Ent.System<WGCathedralCellSystem>();
        var mobs = watch.Ent.System<MobStateSystem>();
        var pulling = watch.Ent.System<PullingSystem>();
        EntityUid bag = default, bar = default, chair = default, friend = default;
        await server.WaitAssertion(() =>
        {
            var at = watch.Ent.GetComponent<TransformComponent>(viewer).Coordinates;
            // They can't walk, and have fallen out of their wheelchair.
            watch.Ent.EnsureComponent<LegsParalyzedComponent>(viewer);
            chair = watch.Ent.SpawnAttachedTo("VehicleWheelchair", at);
            bag = watch.Ent.SpawnAttachedTo("ClothingBackpack", at);
            bar = watch.Ent.SpawnAttachedTo("Crowbar", at);
            Assert.That(watch.Ent.System<InventorySystem>().TryEquip(viewer, bag, "back", silent: true, force: true), Is.True);
            Assert.That(watch.Ent.System<SharedHandsSystem>().TryPickupAnyHand(viewer, bar, checkActionBlocker: false), Is.True);
            mobs.ChangeMobState(viewer, MobState.Critical);
            Assert.That(cells.IsDown(viewer), Is.True);
            friend = watch.Ent.SpawnAttachedTo("MobHuman", at);
            watch.Ent.EnsureComponent<WGPlaceKeptComponent>(friend);
        });

        // Nobody is taken out of a friend's hands.
        var byHand = false;
        var robbed = await watch.Until(() =>
        {
            if (!cells.IsDown(viewer))
                mobs.ChangeMobState(viewer, MobState.Critical);
            byHand = pulling.IsPulled(viewer) || pulling.TryStartPull(friend, viewer);
            return !byHand || watch.Garrison.Squads[squad].Taking != null;
        }, 8);
        Assert.That(byHand, Is.True, "Test setup: nobody can take them by the hand.");
        Assert.That(robbed, Is.False, "They are taken out of their friend's hands.");
        await server.WaitPost(() => watch.Ent.DeleteEntity(friend));

        // They may let go of what they hold as they fall, and lie where the squad can't reach at once.
        bool? ledOff = null;
        var held = await watch.Until(() =>
        {
            if (!watch.Ent.HasComponent<WGCathedralPrisonerComponent>(viewer) && !cells.IsDown(viewer))
                mobs.ChangeMobState(viewer, MobState.Critical);
            if (ledOff == null && watch.Garrison.Squads[squad].Taking != null)
            {
                var (men, was) = (watch.Men(squad), watch.Garrison.Squads[squad].Errand);
                var numbers = men.Select(man => watch.News.Suspicion(man, viewer)).ToList();
                men.ForEach(man => watch.News.Put(man, viewer, WGSuspicion.Most));
                watch.Ent.System<WGCathedralGarrisonSystem>().Mislead(viewer, watch.Centre);
                ledOff = watch.Garrison.Squads[squad].Errand != was;
                for (var i = 0; i < men.Count; i++)
                {
                    watch.News.Put(men[i], viewer, numbers[i]);
                }
            }

            return watch.Ent.HasComponent<WGCathedralPrisonerComponent>(viewer);
        }, 90);
        await watch.Until(() => cells.Of(viewer) is { } into && cells.IsShut(into), 5);
        WGCell cell = default!;
        await server.WaitAssertion(() =>
        {
            Assert.That(held, Is.True, $"Nobody came for them: they are {(watch.Garrison.Squads[squad].Taking is { } taking ? $"taken by {taking.By} since {taking.Since}" : "left lying")}.");
            Assert.That(ledOff, Is.False, "They go to look for somebody they have with them.");
            Assert.That(cells.Of(viewer), Is.Not.Null, "They aren't in a cell.");
            cell = cells.Of(viewer)!;
            Assert.Multiple(() =>
            {
                Assert.That(cells.IsShut(cell), Is.True, "Its door stands open.");
                Assert.That(cells.IsLocked(cell), Is.True, "It isn't locked.");
                Assert.That(cells.IsBehind(viewer), Is.True);
                Assert.That(mobs.IsAlive(viewer), Is.True, "Nobody has seen to them.");
                Assert.That(watch.Ent.HasComponent<WGChoirOfferComponent>(viewer), Is.True, "Nobody has asked them.");
                Assert.That(cells.Of(chair), Is.EqualTo(cell), "Their wheelchair is left where they fell.");
                var into = watch.Ent.GetComponent<TransformComponent>(bag).ParentUid;
                Assert.That(watch.Ent.HasComponent<EntityStorageComponent>(into), Is.True, $"Their bag is in {watch.Ent.ToPrettyString(into)}.");
            });
        });

        // Until well after they have gone.
        Assert.That(await watch.Until(() => !cells.IsShut(cell) || !cells.IsLocked(cell) || watch.Men(squad).Exists(man => cells.Of(man) == cell), 12), Is.False,
            "One of those who brought them opens it again.");

        // Where their lines pass next, if they aren't in them already.
        Assert.That(await watch.Until(() => watch.Garrison.Squads[squad] is { Taking: null } mine && (mine.Order == null || mine.FallIn != null), 90), Is.True,
            "The squad never sets off back to its round.");
        await pair.CleanReturnAsync();
    }

    /// <summary>A prisoner is asked twice and let go the third time. The bar works loose, slower the second time, and a bolt shot inside keeps others out.</summary>
    [Test]
    public async Task PrisonersCanSayNo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 5);
        var ent = watch.Ent;
        var cells = ent.System<WGCathedralCellSystem>();
        var doors = ent.System<SharedDoorSystem>();
        WGCell cell = default!;
        EntityUid drain = default;
        await server.WaitAssertion(() =>
        {
            var all = ent.GetComponent<WGCathedralCellsComponent>(watch.Ground);
            Assert.That(all.Cells, Has.Count.EqualTo(12));
            Assert.That(all.Chests, Has.Count.EqualTo(2), "There aren't two chests between the gates.");
            Assert.Multiple(() =>
            {
                foreach (var one in all.Cells)
                {
                    Assert.That(one.Tiles, Has.Count.InRange(5, 8), $"Cell {one.Index} has no floor.");
                    Assert.That(all.Cells.Count(other => other.Part == one.Part), Is.EqualTo(3), $"The bolt of cell {one.Index} doesn't run through three.");
                }
            });

            foreach (var (uid, _) in ent.AllEntities<WGCellDrainComponent>())
            {
                if (cells.Of(uid) is { } with)
                    (drain, cell) = (uid, with);
            }

            Assert.That(drain.IsValid(), Is.True, "No cell has a drain.");
        });

        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, cell.Inside.Position);
        await server.WaitAssertion(() =>
        {
            var door = cell.Door!.Value;
            Assert.That(cells.Of(viewer), Is.EqualTo(cell));
            Assert.That(doors.CanOpen(door, user: viewer), Is.True, "An empty cell is locked.");

            // They are searched, but what they breathe from is left them.
            var at = ent.GetComponent<TransformComponent>(viewer).Coordinates;
            var tank = ent.SpawnAttachedTo("NitrogenTankFilled", at);
            var tool = ent.SpawnAttachedTo("Crowbar", at);
            var hands = ent.System<SharedHandsSystem>();
            Assert.That(ent.System<InventorySystem>().TryEquip(viewer, ent.SpawnAttachedTo("ClothingMaskBreath", at), "mask", silent: true, force: true), Is.True);
            Assert.That(hands.TryPickupAnyHand(viewer, tank, checkActionBlocker: false) && hands.TryPickupAnyHand(viewer, tool, checkActionBlocker: false), Is.True);
            Assert.That(ent.System<GasTankSystem>().ConnectToInternals((tank, ent.GetComponent<GasTankComponent>(tank)), viewer), Is.True);
            cells.Imprison(viewer, cell, true);
            Assert.Multiple(() =>
            {
                Assert.That(hands.EnumerateHeld(viewer), Is.EqualTo(new[] { tank }));
                Assert.That(ent.GetComponent<GasTankComponent>(tank).IsConnected, Is.True, "They can't breathe in there.");
                Assert.That(cells.IsLocked(cell), Is.True);
                Assert.That(doors.CanOpen(door, user: viewer), Is.False, "The door isn't locked.");
                Assert.That(doors.CanOpen(door), Is.False, "The beadles can open it.");
                Assert.That(Verb(ent, drain, viewer, "wg-cathedral-cell-verb-drain"), Is.Not.Null, "There is no way down the drain.");
            });

            // To shut eyes it stands open.
            string Said() => ent.System<ExamineSystemShared>().GetExamineText(door, viewer).ToString();
            var locked = FormattedMessage.RemoveMarkupPermissive(Loc.GetString("wg-cathedral-cell-examine-locked"));
            Assert.That(Said(), Does.Contain(locked));
            var eyes = ent.EnsureComponent<WGShutEyesComponent>(viewer);
            eyes.Shut = true;
            Assert.That(Said(), Does.Contain(Loc.GetString("wg-cathedral-cell-examine-sung")).And.Not.Contain(locked));
            eyes.Shut = false;

            // Just inside it, where they can reach the bars.
            ent.System<SharedTransformSystem>().SetCoordinates(viewer, cell.DoorAt.Offset(cell.DoorAt.Position - cell.Front.Position));
            var bar = Verb(ent, door, viewer, "wg-cathedral-cell-verb-bar");
            Assert.That(bar, Is.Not.Null, "No bar is loose.");
            bar!.Act!();
        });

        var loose = await watch.Until(() => cell.Loosened, 64);
        await server.WaitAssertion(() =>
        {
            var door = cell.Door!.Value;
            Assert.That(loose, Is.True, "The bar never came out.");
            Assert.That(doors.CanOpen(door, user: viewer), Is.True, "It is still locked.");

            // Whoever shoots the bolt on the inside is let be, by everybody.
            cells.Bolt(cell, viewer, true);
            var passer = ent.SpawnAttachedTo("MobHuman", cell.Front);
            Assert.That(doors.CanOpen(door, user: passer), Is.False, "Anybody can open a bolted door.");
            Assert.That(cells.IsBehind(viewer), Is.True);

            // Caught again, the bar has been set fast, and takes longer.
            cells.Imprison(viewer, cell, false);
            Assert.That(doors.CanOpen(door, user: viewer), Is.False, "The door isn't locked again.");
            Assert.That(Verb(ent, door, viewer, "wg-cathedral-cell-verb-bar")?.Message, Is.EqualTo(Loc.GetString("wg-cathedral-cell-verb-bar-tip-fast")), "There is no way out a second time.");
        });

        await PlanetFixture.RunWorldSeconds(pair, 74f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.TryGetComponent<WGCathedralPrisonerComponent>(viewer, out var prisoner), Is.True, "They didn't stay.");
            for (var asked = prisoner!.Asked + 1; asked <= WGCathedralCellSystem.MostAsked; asked++)
            {
                cells.HandOver();
                Assert.That(prisoner.Asked, Is.EqualTo(asked));
                Assert.That(ent.HasComponent<WGChoirOfferComponent>(viewer), Is.True);
            }

            cells.HandOver();
            Assert.That(ent.HasComponent<WGCathedralPrisonerComponent>(viewer), Is.False, "They are never let go.");
            Assert.That(cells.Of(viewer), Is.Null, "They are still in their cell.");
            Assert.That(ent.HasComponent<WGChoirMemberComponent>(viewer), Is.False);
            var robed = ent.System<InventorySystem>().TryGetSlotEntity(viewer, "outerClothing", out var robe);
            Assert.That(robed ? ent.GetComponent<MetaDataComponent>(robe!.Value).EntityPrototype?.ID : null, Is.EqualTo("WGCathedralRobe"));

            // A bolt that goes lets out whoever is behind it. That is held against those outside, and not against them.
            var faces = ent.System<WGCathedralFacesSystem>();
            var chapel = ent.GetComponent<WGCathedralChapelsComponent>(watch.Ground).Chapels.First(one => one.Kind == Kind);
            var bolt = chapel.Parts.First(part => part.Index == cell.Part);
            void Goes()
            {
                bolt.State = WGPartState.Gone;
                var gone = new WGCathedralChapelEvent((watch.Ground, ent.GetComponent<WGCathedralLandComponent>(watch.Ground)), chapel, chapel.State, bolt);
                ent.EventBus.RaiseEvent(EventSource.Local, ref gone);
                bolt.State = WGPartState.Whole;
            }

            faces.Forget();
            // One bolt alone makes nobody known. With this it does.
            faces.Count(viewer, WGFaceTally.Known - WGFaceTally.Freed);
            ent.System<SharedTransformSystem>().SetCoordinates(viewer, cell.Inside);
            cells.Imprison(viewer, cell, false);
            Goes();
            Assert.That(cells.IsLocked(cell), Is.False, "The door is locked with its bolt gone.");
            Assert.That(ent.HasComponent<WGCathedralPrisonerComponent>(viewer), Is.False);
            Assert.That(faces.Worst(), Is.Empty, "It is held against somebody that they were let out.");

            var other = ent.SpawnAttachedTo("MobHuman", cell.Inside);
            cells.Imprison(other, cell, false);
            ent.System<SharedTransformSystem>().SetCoordinates(viewer, cell.Front);
            Goes();
            Assert.That(ent.HasComponent<WGCathedralPrisonerComponent>(other), Is.False);
            Assert.That(faces.Worst(), Has.Count.EqualTo(1), "Nobody minds who let them out.");
            faces.Forget();
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Once the Cells are turned they hold the Choir: one who dies locked in there stays down until somebody lets them out.</summary>
    [Test]
    public async Task ACellHoldsTheChoir()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await CathedralTestGround.NewRound(pair);
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 5);
        var ent = watch.Ent;
        var cells = ent.System<WGCathedralCellSystem>();
        var choir = ent.System<WGChoirSystem>();
        WGCell cell = default!;
        await server.WaitPost(() => cell = ent.GetComponent<WGCathedralCellsComponent>(watch.Ground).Cells[3]);
        var member = await PlanetFixture.AttachViewer(pair, watch.Ground, cell.Inside.Position);
        await server.WaitAssertion(() =>
        {
            var visitor = ent.SpawnAttachedTo("MobHuman", cell.Front);
            choir.Join(member);
            cells.Turn(cell, visitor);
            Assert.That(cell.Locked, Is.False, "A visitor has the keys while the Choir have the place.");
            ent.System<WGCathedralChapelSystem>().TurnFor(Kind, visitor);
            cells.Turn(cell, visitor);
            Assert.Multiple(() =>
            {
                Assert.That(cells.IsLocked(cell), Is.True, "It can't be locked.");
                Assert.That(ent.HasComponent<WGCathedralPrisonerComponent>(member), Is.True);
                Assert.That(ent.System<SharedDoorSystem>().CanOpen(cell.Door!.Value, user: member), Is.False);
            });
            ent.System<MobStateSystem>().ChangeMobState(member, MobState.Dead);
            Assert.That(choir.StaysDead(member), Is.True, "They will get up in there.");
            cells.Turn(cell, visitor);
            Assert.That(choir.StaysDead(member), Is.False, "They stay down once they are let out.");
        });
        await pair.CleanReturnAsync();
    }
}
