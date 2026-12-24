#nullable enable
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.RaceDiona;
using Content.Server.Ghost;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Mind;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.UserInterface;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;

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

    /// <summary>The connected player as a Diona, and another in the seat of its stomach.</summary>
    private static async Task<Table> Sit(TestPair pair)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var owner = server.PlayerMan.Sessions.First();
        var other = await server.AddDummySession();
        for (var i = 0; i < 100 && other.Status != SessionStatus.InGame; i++)
        {
            await pair.RunTicksSync(1);
        }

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
