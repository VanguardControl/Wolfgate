#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Bench;
using Content.Server._WG.Psionics;
using Content.Server._WG.Psionics.Academy;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Lab;
using Content.Server._WG.Psionics.Persistence;
using Content.Server.Database;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.Bench;
using Content.Shared._WG.Psionics.Academy;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>
/// The Espers' register: who gets on it, what a Handler may sign, how the Envoy has a certificate taken back, what a
/// judge or a doctor is told, and what is left of it all the next shift.
/// </summary>
[TestFixture]
[TestOf(typeof(WGEsperRegisterSystem))]
public sealed class WGEsperRegisterTest
{
    private const string Hush = "WGPsionicHush";

    /// <summary>A server whose register has been read, with nobody on it that this test cares about.</summary>
    private static async Task<(TestPair Pair, WGEsperRegisterSystem Register, TestMapData Map)> Begin()
    {
        var pair = await PoolManager.GetServerClient();
        var register = pair.Server.System<WGEsperRegisterSystem>();
        for (var i = 0; i < 100 && !register.Ready; i++)
        {
            await pair.RunTicksSync(1);
        }

        Assert.That(register.Ready, "The register was never read.");
        return (pair, register, await pair.CreateTestMap());
    }

    /// <summary>
    /// Somebody aboard with a saved character. The numbers are ones no other test uses, and no real character has. The
    /// ticks are for the name they show, which the game only works out on the next one.
    /// </summary>
    private static async Task<EntityUid> Person(TestPair pair, TestMapData map, int character, int level = 0, string? card = null)
    {
        var server = pair.Server;
        var body = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            body = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            if (level > 0)
                server.System<WGPsionicsSystem>().MakePsion(body, level, Hush);
            server.System<WGPsionicPersistenceSystem>().SetCharacter(body, character);
            if (card == null)
                return;

            var id = server.EntMan.SpawnAttachedTo(card, map.GridCoords);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(body, id, checkActionBlocker: false, animate: false));
        });
        await pair.RunTicksSync(2);
        return body;
    }

    [Test]
    public async Task OnlyAReadingOpensAFileAndOnlyAHandlerSignsIt()
    {
        var (pair, register, map) = await Begin();
        await using var _ = pair;
        var server = pair.Server;
        var esper = await Person(pair, map, 90101, 2);
        var latent = await Person(pair, map, 90102);
        var handler = await Person(pair, map, 90103, 3, "WGAsfHandlerIDCard");
        var medic = await Person(pair, map, 90104, 0, "WGAsfMedicIDCard");
        await server.WaitAssertion(() =>
        {

            Assert.That(register.Saw(latent, WGEsperProof.Reading), Is.EqualTo(WGEsperSeenResult.Nothing), "Somebody who isn't an Esper was put on file.");
            Assert.That(register.Saw(esper, WGEsperProof.Stillness), Is.EqualTo(WGEsperSeenResult.Nothing));
            Assert.That(register.Find(esper), Is.Null, "A trial opened a file by itself, which tells people who is an Esper.");
            Assert.That(register.Saw(esper, WGEsperProof.Reading), Is.EqualTo(WGEsperSeenResult.Opened));
            var file = register.Find(esper)!;
            Assert.That(file.Number, Is.Positive);
            Assert.That(file.Seen.Keys, Is.EquivalentTo(new[] { WGEsperProof.Reading, WGEsperProof.Stillness }), "What was seen before the reading was lost.");
            Assert.That(register.Saw(esper, WGEsperProof.Reading), Is.EqualTo(WGEsperSeenResult.Nothing));

            Assert.That(register.Next(file), Is.EqualTo(WGEsperCertificate.Spark));
            Assert.That(register.Sign(file, medic, esper), Is.False, "A medic signed.");
            Assert.That(register.Sign(file, handler, null), Is.False, "Somebody who wasn't there was signed for.");
            Assert.That(register.Sign(file, handler, esper));
            Assert.That(file.Certificate, Is.EqualTo(WGEsperCertificate.Spark));
            Assert.That(register.Sign(file, handler, esper), Is.False, "The same certificate was signed twice.");

            // A Handler who is an Esper earns theirs from somebody else.
            register.Saw(handler, WGEsperProof.Reading);
            register.Saw(handler, WGEsperProof.Stillness);
            Assert.That(register.Sign(register.Find(handler)!, handler, handler), Is.False, "A Handler signed for themselves.");

            // A blackout puts off everything above a Spark until the next shift.
            register.Saw(esper, WGEsperProof.BlindPlate);
            register.Saw(esper, WGEsperProof.ControlledCast);
            var blackout = new WGPsionicBlackoutEvent(esper);
            server.EntMan.EventBus.RaiseEvent(EventSource.Local, ref blackout);
            Assert.That(register.Next(file), Is.EqualTo(WGEsperCertificate.Luminary));
            Assert.That(register.Sign(file, handler, esper), Is.False, "Somebody who blacked out was signed for.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheEnvoyHasToAgreeBeforeACertificateGoes()
    {
        var (pair, register, map) = await Begin();
        await using var _ = pair;
        var server = pair.Server;
        var esper = await Person(pair, map, 90201, 2);
        var handler = await Person(pair, map, 90202, 0, "WGAsfHandlerIDCard");
        var envoy = await Person(pair, map, 90203, 0, "WGAsfEnvoyIDCard");
        await server.WaitAssertion(() =>
        {
            register.Saw(esper, WGEsperProof.Reading);
            register.Saw(esper, WGEsperProof.Stillness);
            var file = register.Find(esper)!;
            Assert.That(register.Sign(file, handler, esper));
            Assert.That(register.Standing(esper), Is.Not.Null.And.Not.Empty);

            Assert.That(register.Ask(file, envoy, "Because."), Is.False, "Only a Handler asks.");
            Assert.That(register.Ask(file, handler, "  "), Is.False, "A certificate was asked for with no reason.");
            Assert.That(register.Ask(file, handler, "They put a door through a wall."));
            Assert.That(file.Certificate, Is.EqualTo(WGEsperCertificate.Spark), "Asking was enough.");
            Assert.That(register.Answer(file, handler, true), Is.False, "The Handler agreed with themselves.");
            Assert.That(register.Answer(file, esper, false), Is.False, "Anybody can answer.");

            Assert.That(register.Answer(file, envoy, false));
            Assert.That(file.Certificate, Is.EqualTo(WGEsperCertificate.Spark), "It went although the Envoy said no.");
            Assert.That(register.Ask(file, handler, "They did it again."));
            Assert.That(register.Answer(file, handler, false), "Whoever asks can think better of it.");
            Assert.That(register.Ask(file, handler, "And again."));

            var card = server.System<WGEsperCertificateSystem>().Print(file, map.GridCoords);
            Assert.That(server.System<WGEsperCertificateSystem>().Check(card), "A good card was refused.");
            var before = register.Standing(esper);
            Assert.That(register.Answer(file, envoy, true));
            Assert.Multiple(() =>
            {
                Assert.That(file.Certificate, Is.EqualTo(WGEsperCertificate.None));
                Assert.That(file.Seen.Keys, Is.EquivalentTo(new[] { WGEsperProof.Reading }), "They would keep their trials.");
                Assert.That(register.Standing(esper), Is.Not.Null.And.Not.EqualTo(before));
                Assert.That(card.Comp.Page.Withdrawn, Is.Empty, "A card changed in somebody's pocket.");
                Assert.That(server.System<WGEsperCertificateSystem>().Check(card), Is.False);
                Assert.That(card.Comp.Page.Withdrawn, Does.Contain(file.Withdrawn!.With));
                Assert.That(register.Sign(file, handler, esper), Is.False, "They could be signed for again at once.");
            });

            // The way back is the trials again.
            register.Saw(esper, WGEsperProof.Stillness);
            Assert.That(register.Sign(file, handler, esper));
            Assert.That(file.Withdrawn, Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NobodyIsGivenAwayByAScanOrACharge()
    {
        var (pair, register, map) = await Begin();
        await using var _ = pair;
        var server = pair.Server;
        var hidden = await Person(pair, map, 90301, 4);
        var ordinary = await Person(pair, map, 90302);
        var medic = await Person(pair, map, 90303, 0, "WGAsfMedicIDCard");
        var handler = await Person(pair, map, 90304, 0, "WGAsfHandlerIDCard");
        await server.WaitAssertion(() =>
        {
            Assert.That(register.Standing(hidden), Is.Null, "A hidden Esper was given away.");
            Assert.That(register.Standing(ordinary), Is.Null);

            var number = 90300;
            foreach (var body in new[] { hidden, ordinary })
            {
                var ticket = new WGBenchTicket { Number = ++number, Body = body };
                var issued = new WGBenchTicketIssuedEvent(ticket, new List<WGBenchChargeRequest> { new() { Law = "WGLawUnsanctionedPractice" } });
                server.EntMan.EventBus.RaiseEvent(EventSource.Local, ref issued);
                Assert.That(register.Standing(body), Is.Not.Null, "A charge left nothing on the register.");
            }

            Assert.That(register.Standing(hidden), Is.EqualTo(register.Standing(ordinary)), "The same charge reads differently for an Esper.");
            Assert.That(register.Find(hidden)!.Number, Is.Zero);

            var pardoned = new WGBenchTicketPardonedEvent(new WGBenchTicket { Number = 90301, Body = hidden });
            server.EntMan.EventBus.RaiseEvent(EventSource.Local, ref pardoned);
            Assert.That(register.Find(hidden), Is.Null, "A pardon left a file with nothing in it.");
            Assert.That(register.Find(ordinary), Is.Not.Null);

            var other = new WGBenchTicketIssuedEvent(new WGBenchTicket { Number = 90309, Body = hidden }, new List<WGBenchChargeRequest> { new() { Law = "WGLawAssault" } });
            server.EntMan.EventBus.RaiseEvent(EventSource.Local, ref other);
            Assert.That(register.Find(hidden), Is.Null, "Another charge put somebody on the Espers' register.");

            // Nobody who was never an Esper stays on it for good: a Handler can strike the charge out.
            var file = register.Find(ordinary)!;
            Assert.That(register.Strike(file, medic), Is.False, "A medic struck a charge out.");
            Assert.That(register.Strike(file, handler));
            Assert.That(register.Find(ordinary), Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A Rogue is somebody charged as one. A withdrawn certificate alone doesn't make one.</summary>
    [Test]
    public async Task OnlyAChargeSaysRogue()
    {
        var (pair, register, map) = await Begin();
        await using var _ = pair;
        var server = pair.Server;
        var esper = await Person(pair, map, 90311, 2);
        var handler = await Person(pair, map, 90312, 0, "WGAsfHandlerIDCard");
        await server.WaitAssertion(() =>
        {
            var rogue = server.ResolveDependency<ILocalizationManager>().GetString("wg-esper-standing-rogue");
            var number = 90320;

            int Charge(string law)
            {
                var issued = new WGBenchTicketIssuedEvent(new WGBenchTicket { Number = ++number, Body = esper }, new List<WGBenchChargeRequest> { new() { Law = law } });
                server.EntMan.EventBus.RaiseEvent(EventSource.Local, ref issued);
                return number;
            }

            Charge("WGLawUnsanctionedPractice");
            var writtenUp = register.Standing(esper);
            Assert.That(writtenUp, Is.Not.Null.And.Not.EqualTo(rogue), "Practising without a certificate made somebody a Rogue.");

            var ticket = Charge("WGLawRogueEsper");
            Assert.That(register.Standing(esper), Is.EqualTo(rogue));

            var pardoned = new WGBenchTicketPardonedEvent(new WGBenchTicket { Number = ticket, Body = esper });
            server.EntMan.EventBus.RaiseEvent(EventSource.Local, ref pardoned);
            Assert.That(register.Standing(esper), Is.EqualTo(writtenUp), "A pardon for one charge took the other with it, or left it standing.");

            // Struck out, and written up again for less: the old word doesn't come back.
            Charge("WGLawRogueEsper");
            Assert.That(register.Strike(register.Find(esper)!, handler));
            Assert.That(register.Standing(esper), Is.Null);
            Charge("WGLawUnsanctionedPractice");
            Assert.That(register.Standing(esper), Is.EqualTo(writtenUp));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SomebodyWithACertificateComesAboardWithTheirCard()
    {
        var (pair, register, map) = await Begin();
        await using var _ = pair;
        var server = pair.Server;
        var esper = await Person(pair, map, 90401, 2);
        var handler = await Person(pair, map, 90402, 0, "WGAsfHandlerIDCard");
        await server.WaitAssertion(() =>
        {
            var cards = server.EntMan.EntityQuery<WGEsperCertificateComponent>;
            register.Saw(esper, WGEsperProof.Reading);
            register.Saw(esper, WGEsperProof.Stillness);
            Assert.That(register.Sign(register.Find(esper)!, handler, esper));
            Assert.That(cards(false).Count(c => c.ProfileId == 90401), Is.Zero);

            // The next shift: another body, dressed for anything.
            var body = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var clothes = server.EntMan.SpawnAttachedTo("ClothingUniformJumpsuitColorGrey", map.GridCoords);
            var inventory = server.System<InventorySystem>();
            Assert.That(inventory.TryEquip(body, clothes, "jumpsuit", force: true));
            server.System<WGPsionicPersistenceSystem>().SetCharacter(body, 90401);
            Assert.That(inventory.TryGetSlotEntity(body, "pocket1", out var pocket), "They came aboard without it.");
            var card = server.EntMan.GetComponent<WGEsperCertificateComponent>(pocket!.Value);
            Assert.That(card.Page.Certificate, Is.EqualTo(WGEsperCertificate.Spark));
            Assert.That(card.Page.Signer, Is.EqualTo(server.EntMan.GetComponent<MetaDataComponent>(handler).EntityName));

            // A new body in the middle of a shift is the same person, and their card is wherever they left it.
            var clone = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.System<WGPsionicPersistenceSystem>().Move(clone, 90401);
            Assert.That(cards(false).Count(c => c.ProfileId == 90401), Is.EqualTo(1), "A clone came with a card of its own.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AnAstralIsOnTheRegisterWithoutASignature()
    {
        var (pair, register, map) = await Begin();
        await using var _ = pair;
        var server = pair.Server;
        var esper = await Person(pair, map, 90501, 6);
        var signed = await Person(pair, map, 90503, 6);
        var handler = await Person(pair, map, 90502, 0, "WGAsfHandlerIDCard");
        await server.WaitAssertion(() =>
        {
            var psionics = server.System<WGPsionicsSystem>();
            var psion = (esper, server.EntMan.GetComponent<Content.Shared._WG.Psionics.WGPsionComponent>(esper));
            psionics.SetAstral(psion, true);
            var file = register.Find(esper);
            Assert.That(file?.Certificate, Is.EqualTo(WGEsperCertificate.Astral));
            Assert.That(register.Ask(file!, handler, "No."), Is.False, "A Handler can ask for a pin back.");
            psionics.SetAstral(psion, false);
            Assert.That(register.Find(esper)!.Certificate, Is.EqualTo(WGEsperCertificate.None));

            // The pin puts an end to a request made before it, and leaves what was signed for as it was.
            register.Saw(signed, WGEsperProof.Reading);
            register.Saw(signed, WGEsperProof.Stillness);
            file = register.Find(signed)!;
            Assert.That(register.Sign(file, handler, signed));
            Assert.That(register.Ask(file, handler, "They put a door through a wall."));
            psion = (signed, server.EntMan.GetComponent<Content.Shared._WG.Psionics.WGPsionComponent>(signed));
            psionics.SetAstral(psion, true);
            Assert.That(file.Asked, Is.Null, "A request made before the pin can still be agreed to.");
            psionics.SetAstral(psion, false);
            Assert.That(file.Certificate, Is.EqualTo(WGEsperCertificate.Spark));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheConsoleSeesWhoeverStandsAtItAndCutsACardThatDoesntStand()
    {
        var (pair, register, map) = await Begin();
        await using var _ = pair;
        var server = pair.Server;
        var desk = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            desk = server.EntMan.SpawnAttachedTo("WGEsperLabControl", map.GridCoords);
            server.System<PowerReceiverSystem>().SetNeedsPower(desk, false);
        });
        await pair.RunTicksSync((int) server.Timing.TickRate); // The power net only settles a few times a second.
        var esper = await Person(pair, map, 90601, 2);
        var handler = await Person(pair, map, 90602, 0, "WGAsfHandlerIDCard");
        await server.WaitAssertion(() =>
        {
            register.Saw(esper, WGEsperProof.Reading);
            register.Saw(esper, WGEsperProof.Stillness);
            var file = register.Find(esper)!;
            var xforms = server.System<SharedTransformSystem>();
            xforms.SetCoordinates(esper, new EntityCoordinates(map.MapUid, 40f, 0f));
            server.EntMan.EventBus.RaiseLocalEvent(desk, new WGEsperRegisterSignMessage(90601) { Actor = handler });
            Assert.That(file.Certificate, Is.EqualTo(WGEsperCertificate.None), "Somebody who wasn't there was signed for.");

            xforms.SetCoordinates(esper, map.GridCoords);
            server.EntMan.EventBus.RaiseLocalEvent(desk, new WGEsperRegisterSignMessage(90601) { Actor = handler });
            Assert.That(file.Certificate, Is.EqualTo(WGEsperCertificate.Spark));

            var card = EntityUid.Invalid;
            var cards = server.EntMan.EntityQueryEnumerator<WGEsperCertificateComponent>();
            while (cards.MoveNext(out var uid, out var comp))
            {
                if (comp.ProfileId == 90601)
                    card = uid;
            }

            Assert.That(card.Valid, "Nothing was printed when it was signed.");
            var page = server.EntMan.GetComponent<WGEsperCertificateComponent>(card);
            var use = new InteractUsingEvent(handler, card, desk, map.GridCoords);
            server.EntMan.EventBus.RaiseLocalEvent(desk, use);
            Assert.That(use.Handled, "The console took no notice of a card laid on it.");
            Assert.That(page.Page.Withdrawn, Is.Empty);

            // A card for somebody the register no longer knows.
            Assert.That(register.Forget(90601));
            use = new InteractUsingEvent(handler, card, desk, map.GridCoords);
            server.EntMan.EventBus.RaiseLocalEvent(desk, use);
            Assert.That(page.Page.Withdrawn, Is.Not.Empty);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AHandlerWritesInACardAndTheNextOneSaysItToo()
    {
        var (pair, register, map) = await Begin();
        await using var _ = pair;
        var server = pair.Server;
        var esper = await Person(pair, map, 90701, 2);
        var handler = await Person(pair, map, 90702, 0, "WGAsfHandlerIDCard");
        var other = await Person(pair, map, 90703, 2, "WGAsfHandlerIDCard");
        var medic = await Person(pair, map, 90704, 0, "WGAsfMedicIDCard");
        var envoy = await Person(pair, map, 90705, 0, "WGAsfEnvoyIDCard");
        await server.WaitAssertion(() =>
        {
            const string words = "Steady hands.\nAsk before you touch their shoulder.";
            var cards = server.System<WGEsperCertificateSystem>();
            var hands = server.System<SharedHandsSystem>();
            var pen = server.EntMan.SpawnAttachedTo("Pen", map.GridCoords);

            // Their ID card is in the other hand while they write.
            var free = hands.EnumerateHands(handler).First(hand => hand.IsEmpty);
            Assert.That(hands.TryPickup(handler, pen, free, checkActionBlocker: false, animate: false));
            Assert.That(hands.TrySetActiveHand(handler, free.Name));

            void Write(EntityUid who, EntityUid card, string text, bool withPen = true)
            {
                if (withPen)
                {
                    var use = new InteractUsingEvent(who, pen, card, map.GridCoords);
                    server.EntMan.EventBus.RaiseLocalEvent(card, use);
                    Assert.That(use.Handled, "The card took no notice of a pen.");
                }

                server.EntMan.EventBus.RaiseLocalEvent(card, new WGEsperCertificateEntryMessage(text) { Actor = who, UiKey = WGEsperCertificateUiKey.Key });
            }

            foreach (var body in new[] { esper, other })
            {
                register.Saw(body, WGEsperProof.Reading);
                register.Saw(body, WGEsperProof.Stillness);
                Assert.That(register.Sign(register.Find(body)!, handler, body));
            }

            var file = register.Find(esper)!;
            Assert.That(WGEsperCertificates.Number(file.Number), Does.Contain($"{file.Number:0000}"));
            var card = cards.Print(file, map.GridCoords);
            Write(medic, card, words);
            Write(esper, card, words);
            Write(handler, card, words, false);
            Assert.That(card.Comp.Page.Entry, Is.Empty, "Somebody wrote in it who isn't a Handler, or who had no pen.");
            Write(other, cards.Print(register.Find(other)!, map.GridCoords), words);
            Assert.That(register.Find(other)!.Entry, Is.Empty, "A Handler wrote in their own.");

            Write(other, card, "Watch them.");
            Write(handler, card, words);
            Assert.Multiple(() =>
            {
                Assert.That(card.Comp.Page.Entry, Is.EqualTo(words));
                Assert.That(card.Comp.Page.EntryBy, Is.EqualTo(server.EntMan.GetComponent<MetaDataComponent>(handler).EntityName));
                Assert.That(cards.Print(file, map.GridCoords).Comp.Page.Entry, Is.EqualTo(words), "The next card doesn't say it.");
            });

            // The next certificate keeps it. Taking the certificate back doesn't, and whatever is written on paper after that is only ink.
            register.Saw(esper, WGEsperProof.BlindPlate);
            register.Saw(esper, WGEsperProof.ControlledCast);
            Assert.That(register.Sign(file, handler, esper));
            Assert.That(file.Entry, Is.EqualTo(words));
            Assert.That(register.Ask(file, handler, "They put a door through a wall."));
            Assert.That(register.Answer(file, envoy, true));
            Assert.That(file.Entry, Is.Empty);
            Write(handler, card, "Too late.");
            Assert.That(card.Comp.Page.Entry, Is.EqualTo("Too late."), "The paper gave away what only the desk knows.");
            Assert.That(file.Entry, Is.Empty);
            Assert.That(cards.Check(card), Is.False);
            Write(handler, card, words);
            Assert.That(card.Comp.Page.Entry, Is.EqualTo("Too late."), "Somebody wrote in a card without its seal.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AFileIsWrittenReadOverwrittenAndForgotten()
    {
        await using var pair = await PoolManager.GetServerClient();
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var user = new NetUserId(Guid.NewGuid());
        await db.InitPrefsAsync(user, HumanoidCharacterProfile.DefaultWithSpecies("Human"), default);
        var id = (await db.GetProfileIdsAsync(user.UserId))[0];

        var file = new WGEsperFile(id)
        {
            Number = 137,
            Name = "Iri Vale",
            Species = "Moyo",
            Signed = WGEsperCertificate.Luminary,
            Signer = "Ophelia Crane",
            SignedAt = new DateTime(2026, 12, 25, 0, 0, 0, DateTimeKind.Utc),
            Asked = new WGEsperRequest(4, "Ophelia Crane", "They know why."),
            Entry = "Steady hands.\nAsk first.",
            EntryBy = "Rowan Hale",
        };
        file.Seen[WGEsperProof.Reading] = new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc);
        file.Seen[WGEsperProof.Taught] = new DateTime(2026, 12, 25, 0, 0, 0, DateTimeKind.Utc);
        Assert.That(await db.SaveEsperFileAsync(file.Row()), "A file for a real character wasn't written.");
        var read = WGEsperFile.From((await db.GetEsperFilesAsync()).Single(r => r.ProfileId == id));
        Assert.Multiple(() =>
        {
            Assert.That(read.Number, Is.EqualTo(137));
            Assert.That(read.Name, Is.EqualTo("Iri Vale"));
            Assert.That(read.Species, Is.EqualTo("Moyo"));
            Assert.That(read.Certificate, Is.EqualTo(WGEsperCertificate.Luminary));
            Assert.That(read.Signer, Is.EqualTo("Ophelia Crane"));
            Assert.That(read.SignedAt, Is.EqualTo(file.SignedAt));
            Assert.That(read.Asked, Is.EqualTo(file.Asked));
            Assert.That(read.Entry, Is.EqualTo(file.Entry));
            Assert.That(read.EntryBy, Is.EqualTo(file.EntryBy));
            Assert.That(read.Seen, Is.EquivalentTo(file.Seen));
            Assert.That(read.Withdrawn, Is.Null);
        });

        file.Asked = null;
        file.Entry = file.EntryBy = string.Empty;
        file.Withdrawn = new WGEsperWithdrawal(new DateTime(2026, 12, 26, 0, 0, 0, DateTimeKind.Utc), "Ophelia Crane", "Rowan Hale");
        file.Seen[WGEsperProof.Pin] = file.Withdrawn.At;
        Assert.That(await db.SaveEsperFileAsync(file.Row()));
        read = WGEsperFile.From((await db.GetEsperFilesAsync()).Single(r => r.ProfileId == id));
        Assert.Multiple(() =>
        {
            Assert.That(read.Asked, Is.Null);
            Assert.That(read.Entry, Is.Empty);
            Assert.That(read.Withdrawn, Is.EqualTo(file.Withdrawn));
            Assert.That(read.Certificate, Is.EqualTo(WGEsperCertificate.Astral));
        });

        Assert.That(await db.SaveEsperFileAsync(new WolfgateEsperFile { ProfileId = int.MaxValue - 9 }), Is.False, "A file was written for nobody.");
        await db.DeleteEsperFileAsync(id);
        Assert.That((await db.GetEsperFilesAsync()).Any(r => r.ProfileId == id), Is.False, "A forgotten file is still there.");
        await pair.CleanReturnAsync();
    }
}
