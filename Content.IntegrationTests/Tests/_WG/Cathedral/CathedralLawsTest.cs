#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.ChatFormatting;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Procession;
using Content.Server._WG.Cathedral.Rooms;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Numob;
using Content.Server.Administration.Systems;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared.Clock;
using Content.Shared.Damage;
using Content.Shared.Destructible;
using Content.Shared.Dice;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Movement.Components;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The laws of the Shard as they fall on a visitor: what they say comes back, their light goes over, and the statues walk.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralCanonSystem))]
public sealed class CathedralLawsTest
{
    [Test]
    public async Task EverythingAgrees()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var entMan = watch.Ent;
        var breath = TimeSpan.FromSeconds(WGCathedralBreath.Length);
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + new Vector2(0.5f, -60f));
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);

        // Everything there has the same time, and a die has the number of the breath.
        EntityUid clock = default, die = default;
        var elsewhere = MapId.Nullspace;
        await server.WaitPost(() =>
        {
            entMan.System<SharedMapSystem>().CreateMap(out elsewhere);
            clock = entMan.SpawnAttachedTo("Wristwatch", entMan.GetComponent<TransformComponent>(viewer).Coordinates);
            die = entMan.SpawnAttachedTo("d6Dice", entMan.GetComponent<TransformComponent>(viewer).Coordinates);
        });
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ClockComponent>(clock).StuckTime, Is.Not.Null, "A watch goes on the Shard.");
            var use = new UseInHandEvent(viewer);
            entMan.EventBus.RaiseLocalEvent(die, use);
            Assert.That(entMan.GetComponent<DiceComponent>(die).CurrentValue, Is.EqualTo(WGCathedralChanceSystem.Side(6, watch.Now)));
            entMan.System<SharedTransformSystem>().SetMapCoordinates(clock, new MapCoordinates(Vector2.Zero, elsewhere));
        });
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() => Assert.That(entMan.GetComponent<ClockComponent>(clock).StuckTime, Is.Null, "It never goes again."));

        // What a visitor says is said again a breath later, straight across the world, by whoever walks there then.
        const string line = "Has anybody seen the way out";
        var canon = entMan.System<WGCathedralCanonSystem>();
        var again = new List<EntityUid>();
        var heard = new List<(EntityUid Who, string Words)>();
        var there = Vector2.Zero;

        // Who walks far enough out a breath from now, with time to go there first. There may be nobody for a while.
        IEnumerable<Vector2> Walking() => Enumerable.Range(0, watch.Table.Table!.Beadles)
            .Select(one => watch.Table.Table.Lines[one].Where(watch.Now + breath)).Where(place => place.Doing == WGDoing.Walk && place.At.Length() is > 78f and < 105f)
            .Select(place => place.At);
        Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) is > 3 and < 50 && Walking().Any(), (int) WGTimetableLine.Turn), Is.True, "Nobody walks that far out.");
        await server.WaitAssertion(() =>
        {
            entMan.System<WGChatStyleObserver>().Spoke = said =>
            {
                heard.Add((said.Source, said.Message));
                // What is said is heard on the levels above and below as well, from nobody.
                if (entMan.HasComponent<WGPilgrimComponent>(said.Source) && said.Message.Contains(line))
                    again.Add(said.Source);
            };
            there = Walking().First();
            watch.Put(viewer, -there);
            watch.Speak(viewer, line);
            Assert.That(canon.Waiting, Is.EqualTo(1));
            // And so is a window that breaks.
            var pane = entMan.SpawnAttachedTo("WGCathedralWindow", new EntityCoordinates(watch.Ground, watch.Centre + CathedralLawsTest.Quiet(watch)));
            entMan.System<SharedDestructibleSystem>().DestroyEntity(pane);
            Assert.That(canon.Waiting, Is.EqualTo(2), "It breaks once.");
            watch.Put(viewer, there + Vector2.Normalize(new Vector2(-there.Y, there.X)) * 9f);
        });
        await PlanetFixture.RunWorldSeconds(pair, (float) WGCathedralBreath.Length - 2f);
        Assert.That(again, Is.Empty, "It is said again too soon.");
        await PlanetFixture.RunWorldSeconds(pair, 4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(again, Has.Count.EqualTo(1), "Nobody says it again.");
            Assert.That((watch.At(again[0]) - there).Length(), Is.LessThan(21f));
            Assert.That(canon.Waiting, Is.Zero, "It will be said a third time.");

            // The word comes out whole, and they answer to it. They have read whatever they were told before.
            heard.Clear();
            entMan.System<WGCathedralHintSystem>().Forget();
            watch.Put(viewer, watch.At(again[0]) + new Vector2(2f, 0f));
            watch.Speak(viewer, "This is the Coda.");
            Assert.That(heard, Has.Some.Matches<(EntityUid Who, string Words)>(said => said.Who == viewer && said.Words.Contains("Coda")));
            Assert.That(entMan.System<WGCathedralHintSystem>().Knows(viewer, WGCathedralHint.Word), Is.True, "They don't notice that it came out whole.");
        });
        await pair.RunTicksSync(1);
        await server.WaitAssertion(() =>
        {
            var answered = heard.Where(said => entMan.HasComponent<WGPilgrimComponent>(said.Who) && said.Words == Loc.GetString("wg-cathedral-word-here")).Select(said => said.Who).ToList();
            Assert.That(answered, Does.Contain(again[0]), "Nobody answers to it.");
            Assert.That(entMan.GetComponent<WGTimetableWalkerComponent>(again[0]).StandsUntil, Is.GreaterThan(watch.Now), "They say it as they walk on.");
            entMan.System<WGChatStyleObserver>().Spoke = null;
        });

        // The light that somebody brought goes the colour of the lamps at a bell, once they have been there long enough.
        EntityUid lamp = default, walks = default, strikes = default, watched = default;
        var lights = entMan.System<WGCathedralLightSystem>();
        var points = entMan.System<PointLightSystem>();
        EntityUid speaker = default;
        await server.WaitAssertion(() =>
        {
            var free = Quiet(watch);
            watch.Put(viewer, free);
            entMan.System<SharedTransformSystem>().SetWorldRotation(viewer, Angle.Zero);
            // Nobody stops a penitent, statues included, and a chapel may have marked them by now.
            entMan.RemoveComponent<WGPenitentComponent>(viewer);
            typeof(WGCathedralVisitorComponent).GetField(nameof(WGCathedralVisitorComponent.Came))!
                .SetValue(entMan.GetComponent<WGCathedralVisitorComponent>(viewer), watch.Now - breath * 5);
            lamp = entMan.SpawnAttachedTo("FlashlightLantern", entMan.GetComponent<TransformComponent>(viewer).Coordinates);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(viewer, lamp), Is.True);
            points.SetEnabled(lamp, true);

            // One behind them, one at their back and one that they look at. A blow turns whoever takes it the way they fly.
            walks = entMan.SpawnAttachedTo("WGCathedralStrokeWatcherLeft", new EntityCoordinates(watch.Ground, watch.Centre + free + new Vector2(0f, 6f)));
            strikes = entMan.SpawnAttachedTo("WGCathedralStrokeWatcherLeft", new EntityCoordinates(watch.Ground, watch.Centre + free + new Vector2(0f, 1.2f)));
            // On the chest. A blow to the head knocks them out, and then the other has nobody to go after.
            entMan.EnsureComponent<TargetingComponent>(strikes).Target = TargetBodyPart.Torso;
            watched = entMan.SpawnAttachedTo("WGCathedralStrokeWatcherRight", new EntityCoordinates(watch.Ground, watch.Centre + free + new Vector2(0f, -6f)));
        });
        Vector2 from = default, looked = default;
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(lights.ShowsOwn(viewer), Is.True);
            // Whatever grows here may stand between them.
            foreach (var one in entMan.System<EntityLookupSystem>().GetEntitiesInRange<OccluderComponent>(entMan.GetComponent<TransformComponent>(viewer).Coordinates, 15f))
            {
                entMan.DeleteEntity(one);
            }

            (from, looked) = (watch.At(walks), watch.At(watched));

            // The widest of screens counts, whichever way round they have it.
            var eyes = entMan.System<WGCathedralEyesSystem>();
            var mover = entMan.GetComponent<InputMoverComponent>(viewer);
            Assert.That(eyes.IsUnseen(viewer, new Vector2(15f, 5f)), Is.False, "Somebody can come out of nothing at the side of a wide screen.");
            Assert.That(eyes.IsUnseen(viewer, new Vector2(5f, 15f)), Is.True);
            Assert.That(eyes.IsUnseen(viewer, new Vector2(0f, 12f)), Is.False, "Somebody can come out of nothing three tiles above it.");
            watch.Put(watched, looked + new Vector2(0f, -7f));
            Assert.That(eyes.On(watched), Is.False, "It is looked at from below the screen.");
            mover.RelativeRotation = Angle.FromDegrees(90);
            Assert.That(eyes.On(watched), Is.True, "It could walk at the side of a wide screen.");
            Assert.That(eyes.IsUnseen(viewer, new Vector2(15f, 5f)), Is.True);
            Assert.That(eyes.IsUnseen(viewer, new Vector2(5f, 15f)), Is.False);
            mover.RelativeRotation = Angle.Zero;
            watch.Put(watched, looked);
        });
        Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) > WGCathedralBreath.Stroke - 1.5, 75), Is.True);
        await server.WaitAssertion(() =>
        {
            Assert.That((watch.At(walks) - from).Length(), Is.LessThan(0.1f), "It walks while the world does.");
            Assert.That(entMan.GetComponent<DamageableComponent>(viewer).TotalDamage.Float(), Is.Zero);
        });
        await PlanetFixture.RunWorldSeconds(pair, 4.5f);
        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<WGStrokeWatcherComponent>(walks);
            var why = $"It doesn't walk on the stroke. At {WGCathedralBreath.At(watch.Now):0.0}, held {entMan.System<WGCathedralStrokeSystem>().Held}, after {entMan.ToPrettyString(comp.After)}, "
                      + $"looked at {entMan.System<WGCathedralEyesSystem>().On(walks)}, they stand at {watch.At(viewer) - from} from it, facing {entMan.System<SharedTransformSystem>().GetWorldRotation(viewer)}.";
            var worlds = entMan.System<WGCathedralWorldSystem>();
            why += $" A visitor {worlds.Visitors().Any(visitor => visitor.Mob == viewer)}, of the Choir {worlds.Belongs(viewer)}, penitent {entMan.System<WGPenitentSystem>().OnTheWay(viewer)}, "
                   + $"under a hymn {entMan.System<WGCathedralProcessionSystem>().Covers(viewer)}, seen {entMan.System<MobSensesSystem>().CanSeeEntity(walks, viewer, comp.Sees)}, "
                   + $"at {watch.At(viewer)} with {string.Join(", ", entMan.System<EntityLookupSystem>().GetEntitiesInRange<OccluderComponent>(entMan.GetComponent<TransformComponent>(viewer).Coordinates, 7f).Select(one => $"{entMan.ToPrettyString(one)} {one.Comp.Enabled} {watch.At(one) - watch.At(viewer)}"))}.";
            Assert.That((watch.At(walks) - from).Length(), Is.InRange(1.5f, 4.5f), why);
            Assert.That((watch.At(watched) - looked).Length(), Is.LessThan(0.1f), $"It walks while it is looked at. {why}");
            Assert.That(entMan.GetComponent<DamageableComponent>(viewer).TotalDamage.Float(), Is.InRange(15f, 40f), "One blow, from the one beside them.");

            // A blow can break the hand that holds it.
            entMan.System<RejuvenateSystem>().PerformRejuvenate(viewer);
            foreach (var statue in new[] { walks, strikes, watched })
            {
                entMan.DeleteEntity(statue);
            }
        });
        await PlanetFixture.RunWorldSeconds(pair, 0.5f);
        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            Assert.That(hands.IsHolding(viewer, lamp) || hands.TryPickupAnyHand(viewer, lamp, checkActionBlocker: false), Is.True, "They can't hold their light any more.");
            points.SetEnabled(lamp, true);
            // Nothing else is said over their head at the bell.
            var hints = entMan.System<WGCathedralHintSystem>();
            hints.Forget();
            foreach (var hint in Enum.GetValues<WGCathedralHint>().Where(hint => hint != WGCathedralHint.Light))
            {
                hints.Learn(viewer, hint);
            }
        });
        // At this bell, or at the next if it was out of their hand by then.
        Assert.That(await watch.Until(() => lights.Agrees(viewer), 75), Is.True, "Their light never goes over.");
        await PlanetFixture.RunWorldSeconds(pair, 1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<PointLightComponent>(lamp).Color, Is.EqualTo(WGAgreedLightComponent.Amber));
            Assert.That(entMan.System<WGCathedralHintSystem>().Knows(viewer, WGCathedralHint.Light), Is.True, "They don't notice their light.");

            // Somebody makes something of them, and it is their own again.
            speaker = entMan.SpawnAttachedTo("WGMobPilgrim", entMan.GetComponent<TransformComponent>(viewer).Coordinates.Offset(new Vector2(-3f, 0f)));
            watch.News.Raise(speaker, (viewer, entMan.GetComponent<WGCathedralVisitorComponent>(viewer)), 60f);
        });
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(lights.ShowsOwn(viewer), Is.True, $"Nobody can tell that they have been noticed: {entMan.GetComponent<WGCathedralVisitorComponent>(viewer).Worst}, with the light in hand {entMan.System<SharedHandsSystem>().IsHolding(viewer, lamp)}.");
            Assert.That(entMan.GetComponent<PointLightComponent>(lamp).Color, Is.Not.EqualTo(WGAgreedLightComponent.Amber));
            entMan.System<SharedHandsSystem>().TryDrop(viewer, lamp);
        });
        await PlanetFixture.RunWorldSeconds(pair, 1.5f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<PointLightComponent>(lamp).Color, Is.Not.EqualTo(WGAgreedLightComponent.Amber), "It goes over as soon as they put it down.");
            entMan.DeleteEntity(clock);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A place on open ground with nothing planned for eight tiles up and down it, too far from a chapel to be marked by it.</summary>
    internal static Vector2 Quiet(CathedralNewsTest.Watch watch)
    {
        var plan = watch.Ent.GetComponent<WGCathedralLandComponent>(watch.Ground).Plan!;
        foreach (var (turn, far) in Enumerable.Range(0, 432).Select(step => (step % 72 * 5, 80f + step / 72 * 6f)))
        {
            var at = (Angle.FromDegrees(turn).ToVec() * far).Floored();
            // Not where the song doesn't reach: a light keeps its own colour there.
            var clear = plan.Chapels.All(chapel => ((Vector2) (chapel.Centre - at)).Length() > 20f)
                        && !plan.Sites.Any(site => site.Kind is WGCathedralSiteKind.Marsh or WGCathedralSiteKind.Torn && site.Bounds.Contains(at));
            for (var x = -3; x <= 3 && clear; x++)
            for (var y = -8; y <= 8 && clear; y++)
            {
                clear = !plan.Cells.ContainsKey(at + new Vector2i(x, y));
            }

            if (clear)
                return at + new Vector2(0.5f, 0.5f);
        }

        Assert.Fail("There is no open ground.");
        return default;
    }
}
