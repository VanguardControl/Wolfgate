#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Client._WG.Cathedral.People;
using Content.IntegrationTests.Tests._WG.ChatFormatting;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Lattice;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The line that is kept for a visitor: they can walk it, others speak to them there, and somebody else walks it once they have stayed.</summary>
[TestFixture]
[TestOf(typeof(WGOwnLineSystem))]
public sealed class CathedralOwnLineTest
{
    /// <summary>Whether a line is out on a road, away from the church and from the edge.</summary>
    private static bool IsOut(WGTimetablePlace place)
    {
        return place.Doing == WGDoing.Walk && place.At.Length() is > 60f and < CathedralWorldTest.Radius - 10f;
    }

    /// <summary>Their own client is told the line and sees who walks it. In their place they are taken for whoever it is kept for, and all the way round the song asks them.</summary>
    [Test]
    public async Task WalkedByItsOwner()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var (server, client) = (pair.Server, pair.Client);
        var watch = await CathedralNewsTest.Build(pair, 3);
        var ent = watch.Ent;
        var people = ent.System<WGTimetableSystem>();
        var table = watch.Table.Table!;
        WGTimetablePlace At(int kept, float ahead = 0f) => people.Where(watch.Table, table.Stays + kept, watch.Now + TimeSpan.FromSeconds(ahead));

        var line = -1;
        // Nobody walks on the stroke, so it isn't to fall into the time they are on it.
        Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) < WGCathedralBreath.Stroke - 18 && (line = Enumerable.Range(0, table.Kept.Length).FirstOrDefault(kept => Enumerable.Range(0, 18).All(ahead => IsOut(At(kept, ahead))), -1)) >= 0,
            (int) WGTimetableLine.Turn), Is.True, "None of them is ever out for long.");
        var beside = Vector2.Zero;
        await server.WaitPost(() => beside = At(line, 2f).At + new Vector2(-At(line, 2f).Facing.Y, At(line, 2f).Facing.X) * 5f);
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + beside);
        Assert.That(await watch.Until(() => ent.HasComponent<WGShutEyesComponent>(viewer), 3), Is.True, "They can't shut their eyes.");
        await server.WaitPost(() =>
        {
            watch.Table.KeptFor.Remove(viewer);
            watch.Table.KeptFor.TryAdd(viewer, line);
            ent.EventBus.RaiseLocalEvent(viewer, new WGCathedralShutEyesActionEvent { Performer = viewer });
        });
        await PlanetFixture.RunWorldSeconds(pair, 2f);

        // The same place on both sides, and somebody there for whoever has their eyes shut.
        var figure = client.System<WGOwnFigureSystem>();
        await client.WaitPost(() => { });
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.System<WGCathedralSightSystem>().IsShut(viewer), Is.True);
            var own = client.EntMan.GetComponent<WGOwnLineComponent>(client.EntMan.GetEntity(ent.GetNetEntity(viewer)));
            Assert.That(own.Line, Is.EqualTo(line));
            var told = new WGTimetableLine(0, own.Way, own.Stops, own.Offset, own.Side, kept: true);
            foreach (var ahead in new[] { 0f, 7f, 90f })
            {
                Assert.That((told.WhereWalked(own.Clock.Walked(watch.Now + TimeSpan.FromSeconds(ahead))).At - At(line, ahead).At).Length(), Is.LessThan(0.01f), $"In {ahead} s they are in two places.");
            }

            Assert.That(figure.Figure, Is.Not.Null, "Nobody is to be seen on it.");
            Assert.That(client.EntMan.AllEntities<WGStandInComponent>().Select(one => client.EntMan.GetComponent<MetaDataComponent>(one).EntityName),
                Does.Contain(ent.GetComponent<MetaDataComponent>(viewer).EntityName), "It isn't called what they are.");
            Assert.That((figure.Figure!.Value.At - At(line).At).Length(), Is.LessThan(1f));
            Assert.That(figure.Figure.Value.Amount, Is.GreaterThan(0.5f));
            Assert.That(ent.GetComponent<WGCathedralVisitorComponent>(viewer).Conduct & WGConduct.InLine, Is.EqualTo(WGConduct.None));
            ent.EventBus.RaiseLocalEvent(viewer, new WGCathedralShutEyesActionEvent { Performer = viewer });
        });

        // Once they walk it themselves nobody else does.
        var began = 0f;
        await server.WaitPost(() => began = ent.GetComponentOrNull<WGDriftComponent>(viewer)?.Mind ?? 0f);
        async Task Walk(float seconds)
        {
            for (var tick = pair.SecondsToTicks(seconds); tick > 0; tick--)
            {
                await server.WaitPost(() => watch.Put(viewer, people.PlaceOf(viewer, watch.Now)!.Value.At));
                await pair.RunTicksSync(1);
            }
        }

        await Walk(10f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.GetComponent<WGCathedralVisitorComponent>(viewer).Conduct & WGConduct.InLine, Is.EqualTo(WGConduct.InLine), "Nobody takes them for whoever it is kept for.");
            Assert.That(ent.GetComponentOrNull<WGDriftComponent>(viewer)?.Mind ?? 0f, Is.GreaterThan(began + 0.75f), "It costs them nothing.");
            Assert.That(figure.Figure?.Amount ?? 0f, Is.LessThan(0.05f), "They walk beside themselves.");
            Assert.That(ent.HasComponent<WGChoirOfferComponent>(viewer), Is.False, "They are asked at once.");
            // They began a whole turn ago.
            typeof(WGInOwnPlaceComponent).GetField(nameof(WGInOwnPlaceComponent.Since))!
                .SetValue(ent.GetComponent<WGInOwnPlaceComponent>(viewer), watch.Now - TimeSpan.FromSeconds(WGTimetableLine.Turn));
        });
        await Walk(1.5f);
        await server.WaitAssertion(() => Assert.That(ent.HasComponent<WGChoirOfferComponent>(viewer), Is.True, "They have been all the way round, and nobody asks them."));
        await pair.CleanReturnAsync();
    }

    /// <summary>Those who pass it say good evening to whoever it is kept for, there or not. Whoever dies on the world walks it from the next bell on.</summary>
    [Test]
    public async Task GreetedAndTakenUp()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var ent = watch.Ent;
        var people = ent.System<WGTimetableSystem>();
        var loc = server.ResolveDependency<ILocalizationManager>();
        var table = watch.Table.Table!;

        // Somebody who passes one of the lines soon, is too far off to have a body yet, and doesn't come in over the edge of the world beside it.
        WGTimetableMeet greet = default;
        double Wait(WGTimetableMeet meet) => (meet.At - WGTimetableSystem.Walked(watch.Table, watch.Now) + WGTimetableLine.Moving) % WGTimetableLine.Moving;
        Assert.That(await watch.Until(() =>
        {
            greet = table.Greets.FirstOrDefault(one => Wait(one) is > 12 and < 40 && WGCathedralBreath.At(watch.Now) + Wait(one) < WGCathedralBreath.Stroke - 2
                                                      && IsOut(table.Kept[one.Answerer].WhereWalked(one.At))
                                                      && (table.Lines[one.Caller].WhereWalked(one.At - 11).At - table.Lines[one.Caller].WhereWalked(one.At).At).Length() is > WGTimetableSystem.Near and < 40f);
            return greet != default;
        }, (int) WGTimetableLine.Turn), Is.True, "Nobody passes any of them.");
        var viewer = EntityUid.Invalid;
        var meets = Vector2.Zero;
        var name = string.Empty;
        await server.WaitPost(() => meets = table.Kept[greet.Answerer].WhereWalked(greet.At).At);
        viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + meets);
        await server.WaitPost(() =>
        {
            watch.Table.KeptFor.Remove(viewer);
            watch.Table.KeptFor.TryAdd(viewer, greet.Answerer);
        });
        var heard = new List<(EntityUid Who, string Words)>();
        await server.WaitPost(() => ent.System<WGChatStyleObserver>().Spoke = said => heard.Add((said.Source, said.Message)));
        Assert.That(await watch.Until(() => Wait(greet) < 2, 45), Is.True);
        for (var tick = pair.SecondsToTicks(4f); tick > 0; tick--)
        {
            await server.WaitPost(() => watch.Put(viewer, people.PlaceOf(viewer, watch.Now)!.Value.At));
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            ent.System<WGChatStyleObserver>().Spoke = null;
            name = ent.GetComponent<WGPlaceKeptComponent>(viewer).Name;
            Assert.That(name, Is.Not.Empty);
            var calls = Enumerable.Range(1, 12).Select(call => (Call: call, Words: loc.GetString("wg-cathedral-kept-greets", ("name", name), ("call", loc.GetString($"wg-cathedral-call-{call}"))))).ToArray();
            var said = heard.Where(one => calls.Any(call => call.Words == one.Words)).ToArray();
            Assert.That(said, Has.Length.EqualTo(1), $"Nobody greets {name}: {string.Join("; ", heard)}.");
            Assert.That(ent.GetComponent<WGTimetableWalkerComponent>(said[0].Who).Line, Is.EqualTo(greet.Caller));
            Assert.That(ent.GetComponent<WGCathedralVisitorComponent>(viewer).Asked, Is.EqualTo(calls.First(call => call.Words == said[0].Words).Call), "They don't wait for an answer.");

            // They stay.
            name = ent.GetComponent<MetaDataComponent>(viewer).EntityName;
            ent.System<MobStateSystem>().ChangeMobState(viewer, MobState.Dead);
            Assert.That(watch.Table.Stayed.ContainsKey(greet.Answerer), Is.True, "Nobody takes up their line.");
            Assert.That(watch.Table.Gone[table.Stays + greet.Answerer], Is.True, "They have set out already.");
            Assert.That(watch.Table.KeptFor.ContainsKey(viewer), Is.False);
        });

        Assert.That(await watch.Until(() => !watch.Table.Gone[table.Stays + greet.Answerer], (int) WGCathedralBreath.Length + 3), Is.True, "They never set out.");
        Assert.That(WGCathedralBreath.At(watch.Now), Is.GreaterThan(WGCathedralBreath.Stroke).Or.LessThan(4), "They don't set out with the bell.");

        // Somebody comes to where they will pass. They have to walk up to it: over the edge of the world they would come in too near to be seen coming.
        int? wait = null;
        Assert.That(await watch.Until(() => (wait = Enumerable.Range(14, 20).Cast<int?>().FirstOrDefault(ahead => IsOut(Then(ahead!.Value))
            && (Then(ahead.Value).At - Then(0).At).Length() > WGTimetableSystem.Near
            && Enumerable.Range(0, ahead.Value).All(on => (Then(ahead.Value).At - Then(on).At).Length() < 60f))) != null, (int) WGTimetableLine.Turn), Is.True, "They are never on the road.");
        WGTimetablePlace Then(int ahead) => people.Where(watch.Table, table.Stays + greet.Answerer, watch.Now + TimeSpan.FromSeconds(ahead));
        await server.WaitPost(() => meets = Then(wait!.Value).At);
        await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + meets + new Vector2(0f, 3f));
        Assert.That(await watch.Until(() => watch.Table.Bodies[table.Stays + greet.Answerer] is { } body && ent.TryGetComponent<WGStayedComponent>(body, out var stayed) && stayed.Name == name, wait!.Value + 8),
            Is.True, "Nobody walks it, or it isn't them.");
        await pair.CleanReturnAsync();
    }

    /// <summary>There is room for two more in a file. Whoever walks there is taken for one of it, and it is minded when they leave.</summary>
    [Test]
    public async Task TheGapInAFile()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var ent = watch.Ent;
        var table = watch.Table.Table!;
        var gap = table.Gaps[0];
        Vector2 At(double ahead = 0) => gap.WhereWalked((WGTimetableSystem.Walked(watch.Table, watch.Now) + ahead) % WGTimetableLine.Moving).At;
        bool Out(double ahead) => gap.WhereWalked((WGTimetableSystem.Walked(watch.Table, watch.Now) + ahead) % WGTimetableLine.Moving) is var place && IsOut(place);

        // They have to come from out of sight, and there has to be road left once they are here.
        Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) < WGCathedralBreath.Stroke - 35 && Enumerable.Range(0, 30).All(ahead => Out(ahead)), (int) WGTimetableLine.Turn), Is.True, "The file is never on the road.");
        var ahead = Vector2.Zero;
        await server.WaitPost(() => ahead = At(16));
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + ahead);
        await PlanetFixture.RunWorldSeconds(pair, 14f);
        for (var tick = pair.SecondsToTicks(6f); tick > 0; tick--)
        {
            await server.WaitPost(() => watch.Put(viewer, At()));
            await pair.RunTicksSync(1);
        }

        var heard = new List<(EntityUid Who, string Words)>();
        await server.WaitAssertion(() =>
        {
            var file = Enumerable.Range(table.Files, WGTimetableBuilder.FilePairs * 2).Select(line => watch.Table.Bodies[line]).Where(body => body != null).ToArray();
            Assert.That(file, Has.Length.GreaterThan(8), "Hardly anybody walks in it.");
            Assert.That(file.Min(body => (watch.At(body!.Value) - At()).Length()), Is.GreaterThan(0.8f), "Somebody walks where nobody should.");
            Assert.That(ent.GetComponent<WGCathedralVisitorComponent>(viewer).Conduct & WGConduct.InLine, Is.EqualTo(WGConduct.InLine), "They aren't taken for one of the file.");
            ent.System<WGChatStyleObserver>().Spoke = said => heard.Add((said.Source, said.Message));
            var place = gap.WhereWalked(WGTimetableSystem.Walked(watch.Table, watch.Now));
            watch.Put(viewer, place.At + new Vector2(place.Facing.Y, -place.Facing.X) * 5f);
        });
        await PlanetFixture.RunWorldSeconds(pair, 2f);
        await server.WaitAssertion(() =>
        {
            ent.System<WGChatStyleObserver>().Spoke = null;
            var says = server.ResolveDependency<ILocalizationManager>().GetString("wg-cathedral-file-step");
            Assert.That(heard.Select(one => one.Words), Does.Contain(says), $"Nobody minds: {string.Join("; ", heard)}.");
            var line = ent.GetComponent<WGTimetableWalkerComponent>(heard.First(one => one.Words == says).Who).Line;
            Assert.That(line, Is.EqualTo(table.Files + WGTimetableBuilder.FileGap * 2), "It is somebody else who says it.");
        });
        await pair.CleanReturnAsync();
    }
}
