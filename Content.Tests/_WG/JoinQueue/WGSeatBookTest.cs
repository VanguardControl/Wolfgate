using System;
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.JoinQueue;
using Content.Shared._WG.JoinQueue;
using NUnit.Framework;
using Robust.Shared.Network;

namespace Content.Tests._WG.JoinQueue;

/// <summary>Who gets a seat in the round, who waits for one, and when a seat goes to someone else.</summary>
[TestFixture]
[TestOf(typeof(WGSeatBook))]
public sealed class WGSeatBookTest
{
    private static readonly NetUserId A = new(Guid.NewGuid());
    private static readonly NetUserId B = new(Guid.NewGuid());
    private static readonly NetUserId C = new(Guid.NewGuid());
    private static readonly NetUserId D = new(Guid.NewGuid());

    private static readonly Dictionary<NetUserId, NetUserId> NoHosts = new();

    private static TimeSpan Sec(double seconds) => TimeSpan.FromSeconds(seconds);

    private static WGSeatPerson Lobby(NetUserId user) => new(user, WGSeatPlace.Lobby);

    private static WGSeatPerson Ghost(NetUserId user) => new(user, WGSeatPlace.Ghost);

    private static WGSeatPerson Body(NetUserId user) => new(user, WGSeatPlace.Body);

    /// <summary>Two minutes to take a seat, ten for a seat without a body with a minute's warning, two after a disconnect.</summary>
    private static WGSeatBook Book(int seats)
    {
        return new WGSeatBook { Rules = new WGSeatRules(seats, Sec(120), Sec(600), Sec(60), Sec(120)) };
    }

    [Test]
    public void NobodyWaitsWhileASeatIsFree()
    {
        var book = Book(2);
        book.Sync(new[] { Body(A), Lobby(B), Lobby(C) }, Sec(0));
        Assert.That(book.Waiting, Is.Zero);
        Assert.That(book.ViewOf(B, Sec(0)).Status, Is.EqualTo(WGSeatStatus.None));
        Assert.That(book.TryTake(Lobby(B), Sec(1)), Is.True);

        // The last seat is gone: whoever is left in the lobby is in line, without asking.
        book.Sync(new[] { Body(A), Body(B), Lobby(C) }, Sec(2));
        Assert.That(book.Free, Is.Zero);
        Assert.That(book.TryTake(Lobby(C), Sec(3)), Is.False);
        var view = book.ViewOf(C, Sec(3));
        Assert.That(view.Status, Is.EqualTo(WGSeatStatus.Waiting));
        Assert.That(view.Position, Is.EqualTo(1));
        Assert.That(book.TakeNews(), Is.Empty);
    }

    [Test]
    public void AFreeSeatIsOfferedInTheOrderTheyCame()
    {
        var book = Book(1);
        book.Arrive(C, Sec(1));
        book.Arrive(B, Sec(2));
        book.Sync(new[] { Body(A), Lobby(B), Lobby(C), Ghost(D) }, Sec(3));
        Assert.That(book.Line, Is.EqualTo(new[] { C, B }), "a ghost who didn't ask is in line, or the order is wrong");
        Assert.That(book.ViewOf(D, Sec(3)).Status, Is.EqualTo(WGSeatStatus.Out));

        // A disconnects with a body, which they would come straight back to, so the seat is free at once.
        book.Sync(new[] { Lobby(B), Lobby(C), Ghost(D) }, Sec(10));
        var offer = book.ViewOf(C, Sec(10));
        Assert.That(offer.Status, Is.EqualTo(WGSeatStatus.Offered));
        Assert.That(offer.Left, Is.EqualTo(Sec(120)));
        Assert.That(book.ViewOf(B, Sec(10)).Position, Is.EqualTo(1));
        Assert.That(book.Free, Is.Zero, "a seat on offer is free for someone else too");
        Assert.That(book.TryTake(Ghost(D), Sec(11)), Is.False);
        Assert.That(book.ViewOf(D, Sec(11)).Position, Is.EqualTo(2));

        Assert.That(book.TakeNews(), Is.EqualTo(new[] { (C, WGSeatNews.Offered) }));
        Assert.That(book.TryTake(Lobby(C), Sec(12)), Is.True);
        Assert.That(book.HasSeat(C), Is.True);
    }

    [Test]
    public void ASeatTakenAtOnceIsNotOffered()
    {
        var book = Book(1);
        book.Sync(new[] { Body(A), Lobby(B) }, Sec(0));
        book.Rules = book.Rules with { Seats = 2 };
        Assert.That(book.TryTake(Lobby(B), Sec(1)), Is.True);
        Assert.That(book.TakeNews(), Is.Empty, "a player was told of an offer they had taken");
    }

    [Test]
    public void AMissedOfferGoesToTheNext()
    {
        var book = Book(1);
        book.Sync(new[] { Body(A), Lobby(B), Lobby(C) }, Sec(0));
        var rest = new[] { Lobby(B), Lobby(C) };
        book.Sync(rest, Sec(10));
        book.Sync(rest, Sec(129));
        Assert.That(book.ViewOf(B, Sec(129)).Status, Is.EqualTo(WGSeatStatus.Offered));

        book.Sync(rest, Sec(130));
        Assert.That(book.ViewOf(C, Sec(130)).Status, Is.EqualTo(WGSeatStatus.Offered));
        Assert.That(book.TakeNews(), Is.EqualTo(new[] { (B, WGSeatNews.Offered), (B, WGSeatNews.Missed), (C, WGSeatNews.Offered) }));

        // B keeps the place, and is passed over until they are ready.
        var view = book.ViewOf(B, Sec(130));
        Assert.That(view.Status, Is.EqualTo(WGSeatStatus.Paused));
        Assert.That(view.Why, Is.EqualTo(WGSeatNews.Missed));
        Assert.That(view.Position, Is.EqualTo(1));
        book.Wait(B, Sec(131));
        Assert.That(book.ViewOf(B, Sec(131)).Status, Is.EqualTo(WGSeatStatus.Waiting));

        // C lets it go too: it comes back to B.
        book.Pause(C, Sec(132));
        Assert.That(book.ViewOf(B, Sec(132)).Status, Is.EqualTo(WGSeatStatus.Offered));
        Assert.That(book.ViewOf(C, Sec(132)).Status, Is.EqualTo(WGSeatStatus.Paused));
        Assert.That(book.ViewOf(C, Sec(132)).Why, Is.EqualTo(WGSeatNews.Nothing));
    }

    [Test]
    public void AMissedOfferStaysOpenWhenNobodyElseWaits()
    {
        var book = Book(1);
        book.Sync(new[] { Body(A), Lobby(B) }, Sec(0));
        book.Sync(new[] { Lobby(B) }, Sec(10));
        book.TakeNews();

        book.Sync(new[] { Lobby(B) }, Sec(200));
        Assert.That(book.TakeNews(), Is.Empty, "the only player in line was told they missed a seat that is still free");
        Assert.That(book.Offers, Is.Zero);
        Assert.That(book.ViewOf(B, Sec(200)).Status, Is.EqualTo(WGSeatStatus.None));
        Assert.That(book.TryTake(Lobby(B), Sec(201)), Is.True);
    }

    [Test]
    public void AnOfferGoesOnWhenItsPlayerLeaves()
    {
        var book = Book(1);
        book.Sync(new[] { Body(A), Lobby(B), Lobby(C) }, Sec(0));
        book.Sync(new[] { Lobby(B), Lobby(C) }, Sec(10));
        Assert.That(book.ViewOf(B, Sec(10)).Status, Is.EqualTo(WGSeatStatus.Offered));

        book.Sync(new[] { Lobby(C) }, Sec(20));
        Assert.That(book.ViewOf(C, Sec(20)).Status, Is.EqualTo(WGSeatStatus.Offered));

        // Back within the hold: first in line, and ready for the next seat.
        book.Sync(new[] { Lobby(B), Lobby(C) }, Sec(60));
        Assert.That(book.ViewOf(B, Sec(60)).Status, Is.EqualTo(WGSeatStatus.Waiting));
        Assert.That(book.ViewOf(B, Sec(60)).Position, Is.EqualTo(1));
    }

    [Test]
    public void AGhostsSeatEndsWhileSomeoneWaits()
    {
        var book = Book(1);
        book.Sync(new[] { Body(A) }, Sec(0));
        var people = new[] { Ghost(A), Lobby(B) };
        book.Sync(people, Sec(100));
        Assert.That(book.ViewOf(A, Sec(100)).Left, Is.EqualTo(Sec(600)));

        book.Sync(people, Sec(639));
        Assert.That(book.TakeNews(), Is.Empty);
        book.Sync(people, Sec(640));
        Assert.That(book.TakeNews(), Is.EqualTo(new[] { (A, WGSeatNews.Ending) }));
        book.Sync(people, Sec(699));
        Assert.That(book.HasSeat(A), Is.True);

        book.Sync(people, Sec(700));
        Assert.That(book.TakeNews(), Is.EqualTo(new[] { (A, WGSeatNews.Ended), (B, WGSeatNews.Offered) }));
        var view = book.ViewOf(A, Sec(700));
        Assert.That(view.Status, Is.EqualTo(WGSeatStatus.Paused));
        Assert.That(view.Why, Is.EqualTo(WGSeatNews.Ended));
        Assert.That(view.Position, Is.EqualTo(1), "whoever gives up a seat goes to the front of the line");
    }

    [Test]
    public void ASeatWithoutABodyStaysWhileNobodyWaits()
    {
        var book = Book(1);
        book.Sync(new[] { Body(A) }, Sec(0));
        book.Sync(new[] { Ghost(A) }, Sec(100));
        book.Sync(new[] { Ghost(A) }, Sec(5000));
        Assert.That(book.HasSeat(A), Is.True);
        Assert.That(book.ViewOf(A, Sec(5000)).Left, Is.Null);

        // Someone comes long after: the warning still goes first.
        var people = new[] { Ghost(A), Lobby(B) };
        book.Sync(people, Sec(5001));
        Assert.That(book.TakeNews(), Is.EqualTo(new[] { (A, WGSeatNews.Ending) }));
        Assert.That(book.ViewOf(A, Sec(5001)).Left, Is.EqualTo(Sec(60)), "the countdown leaves out the warning");
        book.Sync(people, Sec(5060));
        Assert.That(book.HasSeat(A), Is.True);
        Assert.That(book.ViewOf(A, Sec(5060)).Left, Is.EqualTo(Sec(1)));
        book.Sync(people, Sec(5061));
        Assert.That(book.HasSeat(A), Is.False);
    }

    [Test]
    public void AnEmptySeatIsNeverTakenBackWithTheLimitOff()
    {
        var book = Book(1);
        book.Rules = book.Rules with { Empty = TimeSpan.Zero, Notice = TimeSpan.Zero };
        book.Sync(new[] { Body(A) }, Sec(0));
        book.Sync(new[] { Ghost(A), Lobby(B) }, Sec(100));
        book.Sync(new[] { Ghost(A), Lobby(B) }, Sec(50000));
        Assert.That(book.HasSeat(A), Is.True);
        Assert.That(book.ViewOf(A, Sec(50000)).Left, Is.Null);
    }

    [Test]
    public void SomeoneIdleInABodyKeepsTheirSeat()
    {
        var book = Book(1);
        var people = new[] { Body(A), Lobby(B) };
        book.Sync(people, Sec(0));
        book.Sync(people, Sec(50000));
        Assert.That(book.HasSeat(A), Is.True);
        Assert.That(book.ViewOf(B, Sec(50000)).Status, Is.EqualTo(WGSeatStatus.Waiting));
        Assert.That(book.TakeNews(), Is.Empty);

        // The button that hands a seat on does nothing for them either.
        book.Pause(A, Sec(50001));
        Assert.That(book.HasSeat(A), Is.True);
    }

    [Test]
    public void AnEmptySeatIsHeldForSomeoneWhoDisconnects()
    {
        var book = Book(1);
        Assert.That(book.TryTake(Lobby(A), Sec(0)), Is.True);
        var rest = new[] { Lobby(B) };
        book.Sync(rest, Sec(10));
        book.Sync(rest, Sec(129));
        Assert.That(book.HasSeat(A), Is.True);
        Assert.That(book.ViewOf(B, Sec(129)).Status, Is.EqualTo(WGSeatStatus.Waiting));

        book.Sync(rest, Sec(130));
        Assert.That(book.HasSeat(A), Is.False);
        Assert.That(book.ViewOf(B, Sec(130)).Status, Is.EqualTo(WGSeatStatus.Offered));
    }

    [Test]
    public void APlaceInLineIsHeldForSomeoneWhoDisconnects()
    {
        var book = Book(1);
        book.Sync(new[] { Body(A), Lobby(B), Lobby(C) }, Sec(0));
        var rest = new[] { Body(A), Lobby(C) };
        book.Sync(rest, Sec(10));
        Assert.That(book.Waiting, Is.EqualTo(2));
        Assert.That(book.InLine, Is.EqualTo(1), "someone who isn't connected is taken off the player count");
        Assert.That(book.ViewOf(C, Sec(10)).Position, Is.EqualTo(2));

        book.Sync(rest, Sec(131));
        Assert.That(book.Waiting, Is.EqualTo(1));
        Assert.That(book.ViewOf(C, Sec(131)).Position, Is.EqualTo(1));
    }

    [Test]
    public void HandingASeatOnGoesToTheNextInLine()
    {
        var book = Book(1);
        book.TryTake(Lobby(A), Sec(0));
        book.Sync(new[] { Lobby(A), Lobby(B) }, Sec(1));
        book.Pause(A, Sec(2));
        Assert.That(book.HasSeat(A), Is.False);
        Assert.That(book.ViewOf(B, Sec(2)).Status, Is.EqualTo(WGSeatStatus.Offered));
        Assert.That(book.ViewOf(A, Sec(2)).Status, Is.EqualTo(WGSeatStatus.Paused));
        Assert.That(book.ViewOf(A, Sec(2)).Position, Is.EqualTo(1));
        Assert.That(book.InLine, Is.EqualTo(2), "someone who lets others go first, or has an offer, left the line");
    }

    [Test]
    public void AskingForASeatLeavesEveryoneWhereTheyAre()
    {
        var book = Book(1);
        Assert.That(book.CanTake(Ghost(A), Sec(0)), Is.True);
        Assert.That(book.HasSeat(A), Is.False);

        book.TryTake(Ghost(A), Sec(1));
        Assert.That(book.CanTake(Ghost(B), Sec(2)), Is.False);
        Assert.That(book.Line, Is.Empty, "asking put someone in line");

        // A hands the seat on to B: A can't have it any more, and isn't made ready by asking.
        book.Wait(B, Sec(3));
        book.Pause(A, Sec(4));
        Assert.That(book.CanTake(Ghost(A), Sec(5)), Is.False);
        Assert.That(book.ViewOf(A, Sec(5)).Status, Is.EqualTo(WGSeatStatus.Paused));
        Assert.That(book.CanTake(Ghost(B), Sec(5)), Is.True, "someone with an offer was refused");
    }

    [Test]
    public void WhoeverHasABodyHasASeat()
    {
        // B was revived, or put there by staff: one seat more than there are, until someone goes.
        var book = Book(1);
        book.Sync(new[] { Body(A), Body(B), Lobby(C) }, Sec(0));
        Assert.That(book.Used, Is.EqualTo(2));
        Assert.That(book.Free, Is.Zero);
        book.Sync(new[] { Body(A), Lobby(C) }, Sec(10));
        Assert.That(book.ViewOf(C, Sec(10)).Status, Is.EqualTo(WGSeatStatus.Waiting), "a seat past the limit was offered on");
        Assert.That(book.TryTake(Body(D), Sec(11)), Is.True, "someone already in a body was refused");
    }

    [Test]
    public void StaffOutsideTheCapTakeNobodysSeat()
    {
        var book = Book(1);
        book.Sync(new[] { new WGSeatPerson(A, WGSeatPlace.Body, Counts: false), Lobby(B) }, Sec(0));
        Assert.That(book.Used, Is.Zero);
        Assert.That(book.TryTake(Lobby(B), Sec(1)), Is.True);

        var staff = new WGSeatPerson(C, WGSeatPlace.Lobby, Waits: false);
        book.Sync(new[] { Body(B), staff }, Sec(2));
        Assert.That(book.Line, Is.Empty, "staff who skip the line were put in it");
        Assert.That(book.TryTake(staff, Sec(3)), Is.True);
    }

    [Test]
    public void StaffCanOfferASeatAheadOfTheLine()
    {
        var book = Book(1);
        var people = new[] { Body(A), Lobby(B), Lobby(C), Ghost(D) };
        book.Sync(people, Sec(0));
        Assert.That(book.OfferNow(D, Sec(1)), Is.False, "someone who isn't in line was offered a seat");
        Assert.That(book.OfferNow(C, Sec(1)), Is.True);
        Assert.That(book.OfferNow(C, Sec(2)), Is.False, "an offer was made twice");
        Assert.That(book.ViewOf(C, Sec(2)).Status, Is.EqualTo(WGSeatStatus.Offered));
        Assert.That(book.Used, Is.EqualTo(2));
        Assert.That(book.TakeNews(), Is.EqualTo(new[] { (C, WGSeatNews.Offered) }));
        Assert.That(book.TryTake(Lobby(C), Sec(3)), Is.True);

        // One seat more than there are, until someone goes.
        book.Sync(new[] { Body(C), Lobby(B) }, Sec(10));
        Assert.That(book.ViewOf(B, Sec(10)).Status, Is.EqualTo(WGSeatStatus.Waiting));
        book.Sync(new[] { Lobby(B) }, Sec(20));
        Assert.That(book.ViewOf(B, Sec(20)).Status, Is.EqualTo(WGSeatStatus.Offered));
    }

    [Test]
    public void AnOfferBeyondTheSeatsLeavesItsPlayerInLine()
    {
        var book = Book(1);
        var people = new[] { Body(A), Lobby(B) };
        book.Sync(people, Sec(0));
        book.OfferNow(B, Sec(1));
        book.TakeNews();

        book.Sync(people, Sec(121));
        var view = book.ViewOf(B, Sec(121));
        Assert.That(view.Status, Is.EqualTo(WGSeatStatus.Waiting), "the only player in line lost their turn to nobody");
        Assert.That(view.Position, Is.EqualTo(1));
        Assert.That(book.TakeNews(), Is.Empty);
    }

    [Test]
    public void AnOfferFromStaffMakesNobodyReady()
    {
        // B let others go first, and doesn't take the seat either.
        var book = Book(1);
        var people = new[] { Body(A), Lobby(B) };
        book.Sync(people, Sec(0));
        book.Pause(B, Sec(1));
        Assert.That(book.OfferNow(B, Sec(2)), Is.True);
        book.Sync(people, Sec(122));
        Assert.That(book.ViewOf(B, Sec(122)).Status, Is.EqualTo(WGSeatStatus.Paused), "an offer they didn't take made them ready");

        // Leaving with an offer doesn't change it, and coming back to the lobby does.
        book.OfferNow(B, Sec(123));
        book.Leave(B, Sec(124));
        Assert.That(book.Waiting, Is.Zero, "someone who lets others go first left and waits for a seat");
        book.Arrive(B, Sec(125));
        Assert.That(book.Waiting, Is.EqualTo(1));
    }

    [Test]
    public void ComingToTheLobbyWithAnOfferMakesReady()
    {
        var book = Book(1);
        book.Sync(new[] { Body(A), Ghost(B) }, Sec(0));
        book.Wait(B, Sec(1));
        book.Pause(B, Sec(1));
        book.OfferNow(B, Sec(2));
        book.Arrive(B, Sec(3));
        book.Sync(new[] { Body(A), Lobby(B) }, Sec(122));
        Assert.That(book.ViewOf(B, Sec(122)).Status, Is.EqualTo(WGSeatStatus.Waiting));
    }

    [Test]
    public void AnOfferFromStaffKeepsWhyTheyAreNotReady()
    {
        // B missed a seat, which went to C.
        var book = Book(1);
        book.Sync(new[] { Body(A), Lobby(B), Lobby(C) }, Sec(0));
        book.Sync(new[] { Lobby(B), Lobby(C) }, Sec(1));
        book.Sync(new[] { Lobby(B), Lobby(C) }, Sec(121));
        Assert.That(book.TryTake(Lobby(C), Sec(122)), Is.True);

        book.OfferNow(B, Sec(123));
        book.Sync(new[] { Lobby(B), Body(C) }, Sec(243));
        var view = book.ViewOf(B, Sec(243));
        Assert.That(view.Status, Is.EqualTo(WGSeatStatus.Paused));
        Assert.That(view.Why, Is.EqualTo(WGSeatNews.Missed));
    }

    [Test]
    public void WhoeverNeverWaitsGetsASeatPastTheLimit()
    {
        var book = Book(1);
        var skips = Lobby(B) with { Waits = false };
        book.Sync(new[] { Body(A), skips, Lobby(C) }, Sec(0));
        Assert.That(book.Line, Is.EqualTo(new[] { C }), "someone who never waits has a place in line");
        Assert.That(book.TryTake(skips, Sec(1)), Is.True);
        Assert.That(book.Used, Is.EqualTo(2));

        // One seat more than there are, so C's turn comes when both have gone.
        var plays = Body(B) with { Waits = false };
        book.Sync(new[] { plays, Lobby(C) }, Sec(2));
        Assert.That(book.ViewOf(C, Sec(2)).Status, Is.EqualTo(WGSeatStatus.Waiting));
        book.Sync(new[] { Lobby(C) }, Sec(3));
        Assert.That(book.ViewOf(C, Sec(3)).Status, Is.EqualTo(WGSeatStatus.Offered));
    }

    [Test]
    public void WhoeverNoLongerHasToWaitLeavesTheLine()
    {
        // B has an offer and C a place when it turns out that neither has to wait.
        var book = Book(1);
        book.Sync(new[] { Body(A), Lobby(B), Lobby(C), Lobby(D) }, Sec(0));
        book.Sync(new[] { Lobby(B), Lobby(C), Lobby(D) }, Sec(1));
        Assert.That(book.ViewOf(B, Sec(1)).Status, Is.EqualTo(WGSeatStatus.Offered));

        var first = Lobby(B) with { Waits = false };
        var second = Lobby(C) with { Waits = false };
        book.Sync(new[] { first, second, Lobby(D) }, Sec(2));
        Assert.That(book.Line, Is.EqualTo(new[] { D }));
        Assert.That(book.ViewOf(D, Sec(2)).Status, Is.EqualTo(WGSeatStatus.Offered), "the seat on offer went to nobody");
        Assert.That(book.TryTake(first, Sec(3)), Is.True);
        Assert.That(book.TryTake(second, Sec(3)), Is.True);
    }

    [Test]
    public void WhoeverNeverWaitsGetsNoPlaceWhenTheirSeatEnds()
    {
        var book = Book(1);
        var watches = Ghost(A) with { Waits = false };
        var people = new[] { watches, Lobby(B) };
        book.Sync(new[] { Body(A) with { Waits = false } }, Sec(0));
        book.Sync(people, Sec(100));
        book.Sync(people, Sec(640));
        Assert.That(book.TakeNews(), Is.EqualTo(new[] { (A, WGSeatNews.Ending) }));
        book.Sync(people, Sec(700));
        Assert.That(book.TakeNews(), Is.EqualTo(new[] { (A, WGSeatNews.Ended), (B, WGSeatNews.Offered) }));
        Assert.That(book.Line, Is.EqualTo(new[] { B }), "they are in line for a seat they can have at once");
        Assert.That(book.ViewOf(A, Sec(700)).Status, Is.EqualTo(WGSeatStatus.Out));

        // Handing one on gives no place either.
        Assert.That(book.TryTake(watches, Sec(701)), Is.True);
        book.Pause(A, Sec(702));
        Assert.That(book.HasSeat(A), Is.False);
        Assert.That(book.Line, Is.EqualTo(new[] { B }));
    }

    [Test]
    public void ANewRoundSeatsLastRoundsPlayersThenTheLine()
    {
        var book = Book(2);
        book.Sync(new[] { Body(A), Body(B), Lobby(C) }, Sec(0));
        book.EndRound();
        Assert.That(book.Used, Is.Zero);

        // B left; D came before anyone else got back to the lobby.
        book.Arrive(D, Sec(5));
        book.Arrive(C, Sec(6));
        book.Arrive(A, Sec(7));
        var without = book.StartRound(new[] { Lobby(D), Lobby(C), Lobby(A) }, NoHosts, Sec(100));
        Assert.That(without, Is.EqualTo(new[] { D }));
        Assert.That(book.HasSeat(A) && book.HasSeat(C), Is.True);
        Assert.That(book.ViewOf(D, Sec(100)).Position, Is.EqualTo(1));
    }

    [Test]
    public void SomeoneWhoLeftBetweenRoundsKeepsNoSeatFromOthers()
    {
        var book = Book(1);
        book.Sync(new[] { Body(A), Lobby(B) }, Sec(0));
        book.EndRound();
        book.Leave(B, Sec(10));

        book.StartRound(Array.Empty<WGSeatPerson>(), NoHosts, Sec(60));
        Assert.That(book.TryTake(Lobby(A), Sec(60)), Is.True, "the seat was offered to someone who had left");

        // Their place is theirs again if they are back in time.
        book.Arrive(B, Sec(90));
        book.Sync(new[] { Body(A), Lobby(C), Lobby(B) }, Sec(91));
        Assert.That(book.Line, Is.EqualTo(new[] { B, C }));
    }

    [Test]
    public void AnOfferEndsAtOnceWhenItsPlayerLeaves()
    {
        var book = Book(1);
        book.Sync(new[] { Body(A), Lobby(B), Lobby(C) }, Sec(0));
        book.Sync(new[] { Lobby(B), Lobby(C) }, Sec(1));
        Assert.That(book.ViewOf(B, Sec(1)).Status, Is.EqualTo(WGSeatStatus.Offered));

        book.Leave(B, Sec(2));
        Assert.That(book.TryTake(Lobby(C), Sec(2)), Is.True, "the next in line had to wait for the seat of someone who had left");
    }

    [Test]
    public void ACrewsHostIsSeatedBeforeTheCrew()
    {
        var book = Book(1);
        book.Arrive(A, Sec(1));
        book.Arrive(B, Sec(2));
        var hosts = new Dictionary<NetUserId, NetUserId> { [A] = B, [B] = B };
        var without = book.StartRound(new[] { Lobby(A), Lobby(B) }, hosts, Sec(10));
        Assert.That(without.Single(), Is.EqualTo(A));
        Assert.That(book.HasSeat(B), Is.True);
    }
}
