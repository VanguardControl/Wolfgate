#nullable enable
using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._DV.Mail.Components;
using Content.Server._NF.SectorServices;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Strange;
using Content.Server._WG.Lattice;
using Content.Server.Access.Systems;
using Content.Server.Chat.Systems;
using Content.Server.Power.EntitySystems;
using Content.Server.Speech.Components;
using Content.Shared._EstacaoPirata.Cards.Stack;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Strange;
using Content.Shared._WG.Lattice;
using Content.Shared.Access.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Paper;
using Robust.Server.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Cathedral;

/// <summary>The small things that are wrong about the Shard, and that there is never more than one of them at a time.</summary>
[TestFixture]
[TestOf(typeof(WGCathedralUncannySystem))]
[TestOf(typeof(WGCathedralLetterSystem))]
public sealed class CathedralMannersTest
{
    /// <summary>The small oddities: none for two breaths, then at most one a breath.</summary>
    [Test]
    public async Task OneThingABreath()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var watch = await CathedralNewsTest.Build(pair, 3);
        var ent = watch.Ent;
        var uncanny = ent.System<WGCathedralUncannySystem>();
        var drift = ent.System<WGDriftMindSystem>();
        var chat = ent.System<ChatSystem>();
        // Where nobody comes by: across from both roads.
        var viewer = await PlanetFixture.AttachViewer(pair, watch.Ground, watch.Centre + new Vector2(88f, 0f));
        var pilgrim = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            pilgrim = ent.System<WGTimetableSystem>().MakePilgrim((watch.Ground, watch.Table), 7, ent.GetComponent<TransformComponent>(viewer).Coordinates.Offset(new Vector2(2f, 0f)));
        });
        await PlanetFixture.RunWorldSeconds(pair, 3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.HasComponent<WGCathedralVisitorComponent>(viewer), Is.True);
            Assert.That(uncanny.CanSpend(viewer), Is.False, "There is something for them already.");
            watch.News.Vouch(pilgrim, viewer, watch.Now + TimeSpan.FromMinutes(20));
        });
        // The first thing for them is that they aren't as many as they were.
        await PlanetFixture.RunWorldSeconds(pair, (float) WGCathedralBreath.Length * 2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(ent.HasComponent<WGCathedralCompanyComponent>(viewer), Is.True, "Nobody has come along.");
            Assert.That(uncanny.CanSpend(viewer), Is.False, "It wasn't counted.");
        });
        await PlanetFixture.RunWorldSeconds(pair, (float) WGCathedralBreath.Length);
        // Not while the bell sounds, and the pilgrim may have walked off meanwhile.
        Assert.That(await watch.Until(() => !ent.System<WGCathedralStrokeSystem>().Held, 10), Is.True);
        await server.WaitAssertion(() =>
        {
            watch.Put(pilgrim, watch.At(viewer) + new Vector2(2f, 0f));
            Assert.That(uncanny.CanSpend(viewer), Is.True, "There is never anything for them.");
            drift.Add(viewer, 65f, WGDriftFlavour.Unmooring);
            watch.Speak(viewer, "Is anybody there?");
            Assert.That(uncanny.CanSpend(viewer), Is.True, "Their words are said with them already.");
            drift.Add(viewer, 10f, WGDriftFlavour.Unmooring);
            // To a call they have something else to say, and they know one with a lisp.
            ent.AddComponent<LizardAccentComponent>(viewer);
            watch.Speak(viewer, "Who keeps the lamp?");
            ent.RemoveComponent<LizardAccentComponent>(viewer);
            Assert.That(uncanny.CanSpend(viewer), Is.True, "A call is said with them.");
            watch.Speak(viewer, "Is anybody there?");
            Assert.That(uncanny.CanSpend(viewer), Is.False, "Nobody says it with them.");
            Assert.That(uncanny.TrySpend(viewer), Is.False);

            var cards = ent.SpawnAttachedTo("CardDeckBlack", ent.GetComponent<TransformComponent>(viewer).Coordinates);
            var pack = ent.GetComponent<CardStackComponent>(cards);
            Assert.That(pack.Cards, Has.Count.GreaterThan(10));
            ent.System<CardStackSystem>().ShuffleCards(cards, pack);
            Assert.That(pack.Cards.Select(card => ent.GetNetEntity(card).Id), Is.Ordered);

            var thrown = new WGThrownAtRandomEvent(viewer);
            ent.EventBus.RaiseEvent(EventSource.Local, ref thrown);
            Assert.That(thrown.To, Is.Not.Null);
            var there = watch.Transform.ToMapCoordinates(thrown.To!.Value).Position - watch.Centre;
            Assert.That((there + watch.At(viewer)).Length(), Is.LessThan(4f), $"They land at {there}.");
        });
        await PlanetFixture.RunWorldSeconds(pair, (float) WGCathedralBreath.Length + 1f);
        await server.WaitAssertion(() =>
        {
            Assert.That(uncanny.CanSpend(viewer), Is.True, "One thing was all there was.");
            watch.Put(pilgrim, watch.At(viewer) + new Vector2(2f, 0f));
            uncanny.GiveBack(viewer, "Laugh");
            Assert.That(uncanny.CanSpend(viewer), Is.False, "Nobody laughs with them.");
        });

        // Nothing stops what they said from coming back to them, and it is one of those as well.
        await PlanetFixture.RunWorldSeconds(pair, (float) WGCathedralBreath.Length + 1f);
        Assert.That(await watch.Until(() => WGCathedralBreath.At(watch.Now) is > 3 and < 60, 20), Is.True);
        await server.WaitAssertion(() =>
        {
            var waits = ent.System<WGCathedralCanonSystem>().Waiting;
            watch.Speak(viewer, "Is anybody there?");
            Assert.That(ent.System<WGCathedralCanonSystem>().Waiting, Is.EqualTo(waits + 1));
            watch.Put(viewer, -watch.At(viewer));
        });
        await PlanetFixture.RunWorldSeconds(pair, (float) WGCathedralBreath.Length - 1.5f);
        await server.WaitPost(() =>
        {
            var one = CathedralTestGround.Bring(ent, watch.Ground, watch.Transform.GetWorldPosition(viewer) + new Vector2(3f, 0f), watch.Now);
            ent.System<WGTimetableSystem>().Stand(one, watch.Now, 3);
        });
        Assert.That(await watch.Until(() => ent.System<WGCathedralHintSystem>().Knows(viewer, WGCathedralHint.Again), 6), Is.True, "They don't notice whose words those are.");
        await server.WaitAssertion(() => Assert.That(uncanny.CanSpend(viewer), Is.False, "Their own words come back to them, and that isn't enough."));
        await pair.CleanReturnAsync();
    }

    /// <summary>The letter comes with the ordinary mail, to the reader's own address, and speaks to somebody else.</summary>
    [Test]
    public async Task TheLetter()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var ent = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var letters = ent.System<WGCathedralLetterSystem>();
            var at = new EntityCoordinates(map.MapUid, 0.5f, 0.5f);
            var viewer = ent.SpawnAttachedTo("MobHuman", at);
            server.PlayerMan.SetAttachedEntity(pair.Player!, viewer);
            if (!ent.System<SectorServiceSystem>().GetServiceEntity().IsValid())
                ent.AddComponent<StationSectorServiceHostComponent>(ent.SpawnAttachedTo(null, at));
            Assert.That(letters.Send(pair.Player!.UserId, "Isolde Brandt"), Is.Null, "It went to somebody without an address.");

            var card = ent.SpawnAttachedTo("PassengerIDCard", at);
            ent.System<IdCardSystem>().TryChangeFullName(card, "Somebody Else", ent.GetComponent<IdCardComponent>(card));
            Assert.That(ent.System<SharedHandsSystem>().TryPickupAnyHand(viewer, card), Is.True);
            var office = ent.SpawnAttachedTo("MailTeleporter", at);
            ent.System<PowerReceiverSystem>().SetNeedsPower(office, false);
        });
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            var parcel = ent.System<WGCathedralLetterSystem>().Send(pair.Player!.UserId, "Isolde Brandt");
            Assert.That(parcel, Is.Not.Null, "It never comes.");
            Assert.That(ent.System<ContainerSystem>().TryGetContainer(parcel!.Value, "contents", out var contents), Is.True);
            var paper = contents!.ContainedEntities.Where(ent.HasComponent<PaperComponent>).Select(one => ent.GetComponent<PaperComponent>(one).Content).Single();
            Assert.That(paper, Does.Contain("Isolde Brandt"));
            Assert.That(ent.GetComponent<MailComponent>(parcel.Value).Recipient, Is.EqualTo("Somebody Else"));
            Assert.That(contents.ContainedEntities, Has.Count.EqualTo(2), "There is a cup with it.");
        });
        await pair.CleanReturnAsync();
    }
}
