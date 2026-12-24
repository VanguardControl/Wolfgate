#nullable enable
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceDiona;
using Content.Server.Administration.Managers;
using Content.Server.Body.Systems;
using Content.Server.Chat.Systems;
using Content.Server.Roles;
using Content.Server.Ghost;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Mind;
using Content.Shared._Common.Consent;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Cuffs;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Content.Shared.UserInterface;
using Content.Shared.Verbs;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>A Diona's body passes between its minds and always finds its way back, with what belongs to its player shut meanwhile.</summary>
[TestFixture]
[TestOf(typeof(WGCouncilSystem))]
public sealed class CouncilTest
{
    private sealed record Table(Entity<WGCouncilComponent> Diona, EntityUid OwnerMind, ICommonSession Owner, ICommonSession Other);

    [Test]
    public async Task ALoanComesBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var council = entMan.System<WGCouncilSystem>();
        var minds = entMan.System<MindSystem>();
        var table = await Sit(pair);
        var diona = table.Diona;

        await server.WaitAssertion(() =>
        {
            var seat = diona.Comp.Seats[WGNymphPart.Stomach];
            Assert.That(table.Other.AttachedEntity, Is.EqualTo(seat));
            Assert.That(council.WhyNotHandOver(diona, seat, false), Is.Null);
            Assert.That(council.Lend(diona, seat, null), Is.True);
            Assert.That(table.Other.AttachedEntity, Is.EqualTo(diona.Owner), "the borrower isn't in the body");
            Assert.That(table.Owner.AttachedEntity, Is.EqualTo(diona.Comp.LenderSeat), "the owner isn't in a seat");
            Assert.That(entMan.GetComponent<MindComponent>(table.OwnerMind).OwnedEntity, Is.EqualTo(diona.Owner), "the owner's mind left its body");

            Assert.That(entMan.HasComponent<BankAccountComponent>(diona), Is.False, "a borrower has the owner's account");
            Assert.That(entMan.HasComponent<WGBorrowedBodyComponent>(diona), Is.True);
            var pda = entMan.SpawnAttachedTo("PassengerPDA", entMan.GetComponent<TransformComponent>(diona).Coordinates);
            var open = new UserOpenActivatableUIAttemptEvent(diona, pda);
            entMan.EventBus.RaiseLocalEvent(diona, open);
            Assert.That(open.Cancelled, Is.True, "a borrower reads the owner's messages");

            // The owner leaves the seat by a way of its own, as an admin's command does.
            minds.UnVisit(table.OwnerMind);
            Assert.That(table.Owner.AttachedEntity, Is.EqualTo(diona.Owner));
            Assert.That(table.Other.AttachedEntity, Is.EqualTo(seat));
            Assert.That(entMan.HasComponent<BankAccountComponent>(diona), Is.True);
            Assert.That(entMan.HasComponent<WGBorrowedBodyComponent>(diona), Is.False);

            // So does the borrower.
            Assert.That(council.Lend(diona, seat, TimeSpan.FromMinutes(5)), Is.True);
            minds.UnVisit(minds.GetMind(seat)!.Value);
            Assert.That(table.Owner.AttachedEntity, Is.EqualTo(diona.Owner));
            Assert.That(table.Other.AttachedEntity, Is.EqualTo(seat));

            // Asking for a ghost gives it back, and no more than that.
            Assert.That(council.Lend(diona, seat, null), Is.True);
            Assert.That(entMan.System<GhostSystem>().OnGhostAttempt(table.OwnerMind, true, true), Is.True);
            Assert.That(table.Owner.AttachedEntity, Is.EqualTo(diona.Owner));

            // Nobody dies someone else's death.
            Assert.That(council.Lend(diona, seat, null), Is.True);
            entMan.System<MobStateSystem>().ChangeMobState(diona, MobState.Dead);
            Assert.That(table.Owner.AttachedEntity, Is.EqualTo(diona.Owner));
            Assert.That(entMan.HasComponent<GhostComponent>(table.Other.AttachedEntity), Is.True, "a seat outlived the body");
            Assert.That(diona.Comp.Seats, Is.Empty);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GivenForGoodAndLeft()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var council = entMan.System<WGCouncilSystem>();
        var minds = entMan.System<MindSystem>();
        var table = await Sit(pair);
        var diona = table.Diona;

        await server.WaitAssertion(() =>
        {
            var seat = diona.Comp.Seats[WGNymphPart.Stomach];
            council.GiveForGood(diona, (seat, entMan.GetComponent<WGCouncilSeatComponent>(seat)));
            Assert.That(table.Other.AttachedEntity, Is.EqualTo(diona.Owner));
            var place = diona.Comp.Seats[WGNymphPart.Stomach];
            Assert.That(table.Owner.AttachedEntity, Is.EqualTo(place));
            Assert.That(entMan.HasComponent<GhostRoleComponent>(place), Is.False, "a ghost could take the owner's seat");
            Assert.That(entMan.HasComponent<BankAccountComponent>(diona), Is.False);
            Assert.That(entMan.System<WGBorrowedBodySystem>().BelongsTo(diona, table.Owner.UserId), Is.True);

            // The new one lends it to the old one, whose it is, and has it back.
            Assert.That(council.WhyNotHandOver(diona, place, false), Is.Null);
            Assert.That(council.Lend(diona, place, null), Is.True);
            Assert.That(entMan.HasComponent<BankAccountComponent>(diona), Is.True);
            minds.UnVisit(minds.GetMind(place)!.Value);
            Assert.That(table.Other.AttachedEntity, Is.EqualTo(diona.Owner));
            Assert.That(entMan.HasComponent<BankAccountComponent>(diona), Is.False);

            // Then the new one is gone.
            minds.TransferTo(minds.GetMind(diona)!.Value, null, createGhost: false);
        });
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(table.Owner.AttachedEntity, Is.EqualTo(diona.Owner), "a body that was left didn't go back");
            Assert.That(entMan.HasComponent<WGBorrowedBodyComponent>(diona), Is.False);
            Assert.That(entMan.HasComponent<BankAccountComponent>(diona), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The offer and its answer as the windows send them, and every reason there is not to.</summary>
    [Test]
    public async Task OffersAndRefusals()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var council = entMan.System<WGCouncilSystem>();
        var roles = entMan.System<SharedRoleSystem>();
        var table = await Sit(pair);
        var diona = table.Diona;

        await server.WaitAssertion(() =>
        {
            var seat = diona.Comp.Seats[WGNymphPart.Stomach];
            Offer(entMan, diona, 7, false);
            Assert.That(diona.Comp.OfferedTo, Is.Null, "lent for a time nobody can pick");
            Offer(entMan, diona, 5, false);
            Assert.That(diona.Comp.OfferedTo, Is.EqualTo(WGNymphPart.Stomach));
            Answer(entMan, seat, false);
            Assert.That(table.Owner.AttachedEntity, Is.EqualTo(diona.Owner), "a no was taken for a yes");

            Offer(entMan, diona, 5, false);
            Answer(entMan, seat, true);
            Assert.That(table.Other.AttachedEntity, Is.EqualTo(diona.Owner));
            Send(entMan, diona, new WGGiveBodyBackMessage(), WGCouncilUiKey.Body);
            Assert.That(table.Owner.AttachedEntity, Is.EqualTo(diona.Owner));

            // Hushed, nothing of it is heard inside or out.
            var spoken = new CheckTargetedSpeechEvent();
            entMan.EventBus.RaiseLocalEvent(seat, spoken);
            Assert.That(spoken.WgSilenced, Is.False);
            Assert.That(spoken.Targets, Does.Contain(diona.Owner));
            Send(entMan, diona, new WGSeatOrderMessage(WGNymphPart.Stomach, WGSeatOrder.Hush), WGCouncilUiKey.Body);
            spoken = new CheckTargetedSpeechEvent();
            entMan.EventBus.RaiseLocalEvent(seat, spoken);
            Assert.That(spoken.WgSilenced, Is.True, "a hushed mind speaks");
            Send(entMan, diona, new WGSeatOrderMessage(WGNymphPart.Stomach, WGSeatOrder.Hush), WGCouncilUiKey.Body);

            var card = entMan.SpawnAttachedTo("PassengerIDCard", entMan.GetComponent<TransformComponent>(diona).Coordinates);
            var hands = entMan.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(diona, card), Is.True);
            Assert.That(council.WhyNotHandOver(diona, seat, false), Is.EqualTo("wg-diona-council-refuse-holding"));
            entMan.DeleteEntity(card);

            roles.MindAddRole(table.OwnerMind, "MindRoleTraitor");
            Assert.That(council.WhyNotHandOver(diona, seat, true), Is.EqualTo("wg-diona-council-refuse-antag"));
            Assert.That(roles.MindRemoveRole<TraitorRoleComponent>(table.OwnerMind), Is.True);
            Assert.That(council.WhyNotHandOver(diona, seat, true), Is.Null);

            var cuffs = entMan.SpawnAttachedTo("Handcuffs", entMan.GetComponent<TransformComponent>(diona).Coordinates);
            var cuffing = entMan.System<SharedCuffableSystem>();
            Assert.That(cuffing.TryAddNewCuffs(diona, diona, cuffs), Is.True);
            Assert.That(council.WhyNotHandOver(diona, seat, false), Is.EqualTo("wg-diona-council-refuse-body"));
            cuffing.Uncuff(diona, null, cuffs);
            Assert.That(council.WhyNotHandOver(diona, seat, false), Is.Null);

            var hurt = new DamageSpecifier();
            hurt.DamageDict["Blunt"] = 5;
            entMan.System<DamageableSystem>().TryChangeDamage(diona, hurt, ignoreResistances: true);
            Assert.That(council.WhyNotHandOver(diona, seat, false), Is.EqualTo("wg-diona-council-refuse-fight"));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever left a body that then died is as dead as one who died in it, and one banned from its job doesn't get it.</summary>
    [Test]
    public async Task TheDeadAndTheBanned()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var council = entMan.System<WGCouncilSystem>();
        var minds = entMan.System<MindSystem>();
        // The connected player borrows here: a ban is kept for one the database knows.
        var table = await Sit(pair, swap: true);
        var diona = table.Diona;

        await server.WaitAssertion(() =>
        {
            entMan.System<SharedRoleSystem>().MindAddJobRole(table.OwnerMind, silent: true, jobPrototype: "Contractor");
            Assert.That(council.WhyNotHandOver(diona, diona.Comp.Seats[WGNymphPart.Stomach], false), Is.Null);
            server.ResolveDependency<IBanManager>().CreateRoleBan(table.Other.UserId, table.Other.Name, null, null, null, "Contractor", 60,
                NoteSeverity.None, "test", DateTimeOffset.Now);
        });
        for (var i = 0; i < 100 && server.ResolveDependency<IBanManager>().GetJobBans(table.Other.UserId) is not { Count: > 0 }; i++)
        {
            await pair.RunTicksSync(5);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(council.WhyNotHandOver(diona, diona.Comp.Seats[WGNymphPart.Stomach], false), Is.EqualTo("wg-diona-council-refuse-banned"));

            var human = entMan.SpawnAttachedTo("MobHuman", entMan.GetComponent<TransformComponent>(diona).Coordinates);
            var mind = minds.CreateMind(table.Other.UserId, "Gone");
            minds.TransferTo(mind, human);
            var ghost = entMan.System<GhostSystem>().SpawnGhost((mind.Owner, mind.Comp), entMan.GetComponent<TransformComponent>(human).Coordinates);
            Assert.That(ghost, Is.Not.Null);
            entMan.System<MobStateSystem>().ChangeMobState(human, MobState.Dead);

            Assert.That(council.TryOpenSeat(diona, WGNymphPart.Lungs), Is.True);
            var seat = diona.Comp.Seats[WGNymphPart.Lungs];
            Assert.That(entMan.System<GhostRoleSystem>().Takeover(table.Other, entMan.GetComponent<GhostRoleComponent>(seat).Identifier), Is.False,
                "came straight back from a death");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A loan ends when either of its players loses their connection, and the owner comes back to their own body.</summary>
    [Test]
    public async Task LostConnectionEndsALoan([Values] bool ownerLeaves)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var table = await Sit(pair, swap: ownerLeaves);
        var diona = table.Diona;
        var seat = diona.Comp.Seats[WGNymphPart.Stomach];

        await server.WaitAssertion(() => Assert.That(entMan.System<WGCouncilSystem>().Lend(diona, seat, null), Is.True));
        await server.RemoveDummySession(ownerLeaves ? table.Owner : table.Other);
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(diona.Comp.LenderSeat, Is.Null, "a loan outlived its players");
            Assert.That(entMan.HasComponent<WGBorrowedBodyComponent>(diona), Is.False);
            if (ownerLeaves)
                Assert.That(table.Other.AttachedEntity, Is.EqualTo(seat));
            else
                Assert.That(table.Owner.AttachedEntity, Is.EqualTo(diona.Owner));
        });
        if (ownerLeaves)
        {
            var back = await Join(pair, table.Owner.Name);
            await server.WaitAssertion(() => Assert.That(back.AttachedEntity, Is.EqualTo(diona.Owner)));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A body that was given away consents to what both players do, and one who isn't here does nothing. It can't be passed on.</summary>
    [Test]
    public async Task ConsentOfAnAbsentOwner()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var council = entMan.System<WGCouncilSystem>();
        var table = await Sit(pair, swap: true);
        var diona = table.Diona;
        var defaults = server.ProtoMan.EnumeratePrototypes<ConsentTogglePrototype>().Count(toggle => toggle.DefaultOn);
        Assert.That(defaults, Is.Not.Zero);

        await server.WaitAssertion(() =>
        {
            var seat = diona.Comp.Seats[WGNymphPart.Stomach];
            council.GiveForGood(diona, (seat, entMan.GetComponent<WGCouncilSeatComponent>(seat)));
            Assert.That(On(entMan, server.ProtoMan, diona), Is.EqualTo(defaults), "two players with nothing set consent to what is on by default");
        });
        await server.RemoveDummySession(table.Owner);
        await server.WaitAssertion(() => Assert.That(On(entMan, server.ProtoMan, diona), Is.Zero, "an owner who left still consents"));
        await Join(pair, table.Owner.Name);
        var third = await Join(pair);
        await server.WaitAssertion(() =>
        {
            Assert.That(On(entMan, server.ProtoMan, diona), Is.EqualTo(defaults));
            var place = diona.Comp.Seats[WGNymphPart.Stomach];
            Send(entMan, diona, new WGSeatOrderMessage(WGNymphPart.Stomach, WGSeatOrder.Empty), WGCouncilUiKey.Body);
            Assert.That(entMan.Deleted(place), Is.False, "the owner was sent away");

            Assert.That(council.TryOpenSeat(diona, WGNymphPart.Lungs), Is.True);
            var other = diona.Comp.Seats[WGNymphPart.Lungs];
            Assert.That(entMan.System<GhostRoleSystem>().Takeover(third, entMan.GetComponent<GhostRoleComponent>(other).Identifier), Is.True);
            Assert.That(council.WhyNotHandOver(diona, other, false), Is.EqualTo("wg-diona-council-refuse-not-yours"));
            Assert.That(council.WhyNotHandOver(diona, place, true), Is.Null);

            // Nobody in it at all is nobody's consent.
            var minds = entMan.System<MindSystem>();
            minds.TransferTo(minds.GetMind(diona)!.Value, null, createGhost: false);
            Assert.That(On(entMan, server.ProtoMan, diona), Is.Zero, "an empty body consents");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>The nymphs of a body go with it: a borrower can throw one and not give it up, and one that is out comes home to whoever has the body for good.</summary>
    [Test]
    public async Task NymphsGoWithTheBody()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var council = entMan.System<WGCouncilSystem>();
        var table = await Sit(pair);
        var diona = table.Diona;

        await server.WaitAssertion(() =>
        {
            var seat = diona.Comp.Seats[WGNymphPart.Stomach];
            var nymph = entMan.System<WGSentNymphSystem>().LetOut((diona, entMan.GetComponent<WGNymphSenderComponent>(diona)), WGNymphPart.Lungs);
            Assert.That(CanGiveUp(entMan, diona), Is.True);
            Assert.That(council.Lend(diona, seat, null), Is.True);
            Assert.That(CanGiveUp(entMan, diona), Is.False, "a borrower can give up the owner's lungs");
            Assert.That(council.IsHandedOver(nymph), Is.True);
            Send(entMan, diona, new WGGiveBodyBackMessage(), WGCouncilUiKey.Body);

            var extra = entMan.SpawnAttachedTo("OrganDionaNymphStomach", entMan.GetComponent<TransformComponent>(diona).Coordinates);
            var spare = entMan.EnsureComponent<WGSpareNymphComponent>(extra);
            spare.Belongs = table.OwnerMind;
            council.GiveForGood(diona, (seat, entMan.GetComponent<WGCouncilSeatComponent>(seat)));
            Assert.That(spare.Belongs, Is.EqualTo(entMan.System<MindSystem>().GetMind(diona)), "an extra nymph has nobody to come home to");
            Assert.That(CanGiveUp(entMan, diona), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    private static bool CanGiveUp(IEntityManager entMan, EntityUid diona)
    {
        return entMan.System<SharedVerbSystem>().GetLocalVerbs(diona, diona, typeof(Verb)).Any(verb => verb.Text == Loc.GetString("wg-diona-throw-verb-forget"));
    }

    /// <summary>A lent Diona that comes apart is its owner's: the head that remembers it carries no mark, and neither does what grows from it.</summary>
    [Test]
    public async Task GibbedWhileLent()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var table = await Sit(pair);
        var diona = table.Diona;

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<WGCouncilSystem>().Lend(diona, diona.Comp.Seats[WGNymphPart.Stomach], null), Is.True);
            entMan.System<BodySystem>().GibBody(diona, gibOrgans: true);
            var head = table.Owner.AttachedEntity;
            Assert.That(entMan.TryGetComponent<WGGestaltMemoryComponent>(head, out var memory), Is.True, "the owner isn't in the head");
            Assert.That(memory!.Record.TransferredComponents.OfType<WGBorrowedBodyComponent>(), Is.Empty);
            Assert.That(memory.Record.HasBankAccount, Is.True, "it would come back without its account");
            Assert.That(entMan.HasComponent<GhostComponent>(table.Other.AttachedEntity), Is.True);

            // A body that did carry it is whole again once its owner is in it.
            var clone = entMan.SpawnAttachedTo("MobDiona", entMan.GetComponent<TransformComponent>(head!.Value).Coordinates);
            entMan.System<WGBorrowedBodySystem>().Lend(clone, table.Owner.UserId);
            entMan.System<MindSystem>().TransferTo(table.OwnerMind, clone);
            Assert.That(entMan.HasComponent<WGBorrowedBodyComponent>(clone), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Another player, or one who comes back under the name they had.</summary>
    private static async Task<ICommonSession> Join(TestPair pair, string? name = null)
    {
        var session = await pair.Server.AddDummySession(name);
        for (var i = 0; i < 100 && session.Status != SessionStatus.InGame; i++)
        {
            await pair.RunTicksSync(1);
        }

        return session;
    }

    private static int On(IEntityManager entMan, IPrototypeManager prototypes, EntityUid body)
    {
        var consent = entMan.System<SharedConsentSystem>();
        return prototypes.EnumeratePrototypes<ConsentTogglePrototype>().Count(toggle => consent.HasConsent(body, toggle.ID));
    }

    private static void Send<T>(IEntityManager entMan, EntityUid uid, T message, WGCouncilUiKey key) where T : BoundUserInterfaceMessage
    {
        message.Actor = uid;
        message.UiKey = key;
        entMan.EventBus.RaiseLocalEvent(uid, message);
    }

    private static void Offer(IEntityManager entMan, EntityUid diona, int minutes, bool forGood)
    {
        Send(entMan, diona, new WGOfferBodyMessage(WGNymphPart.Stomach, minutes, forGood), WGCouncilUiKey.Body);
    }

    private static void Answer(IEntityManager entMan, EntityUid seat, bool yes)
    {
        Send(entMan, seat, new WGAnswerOfferMessage(yes), WGCouncilUiKey.Seat);
    }

    /// <summary>The connected player as a Diona, and another in the seat of its stomach, or the other way round.</summary>
    private static async Task<Table> Sit(TestPair pair, bool swap = false)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var owner = server.PlayerMan.Sessions.First();
        var other = await Join(pair);
        if (swap)
            (owner, other) = (other, owner);

        Entity<WGCouncilComponent> diona = default;
        EntityUid mind = default;
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            var body = entMan.SpawnAttachedTo("MobDiona", DionaTestKit.At(map.Grid, 2, 2));
            DionaTestKit.Protect(entMan, body);
            entMan.EnsureComponent<BankAccountComponent>(body);
            var comp = entMan.GetComponent<WGCouncilComponent>(body);
            diona = (body, comp);

            var minds = entMan.System<MindSystem>();
            mind = minds.CreateMind(owner.UserId, "Tester");
            minds.TransferTo(mind, body);

            Assert.That(entMan.System<WGCouncilSystem>().TryOpenSeat(diona, WGNymphPart.Stomach), Is.True);
            var seat = comp.Seats[WGNymphPart.Stomach];
            Assert.That(entMan.System<GhostRoleSystem>().Takeover(other, entMan.GetComponent<GhostRoleComponent>(seat).Identifier), Is.True);
        });
        return new Table(diona, mind, owner, other);
    }
}
