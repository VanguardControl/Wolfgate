using System;
using Content.Server._WG.JoinQueue;
using NUnit.Framework;

namespace Content.Tests._WG.JoinQueue;

/// <summary>How many seats there may be, by how busy the server is and what is still to come.</summary>
[TestFixture]
[TestOf(typeof(WGSeatPlanner))]
public sealed class WGSeatPlannerTest
{
    /// <summary>A player costs 0.2 ms, 0.15 of it over their first half hour.</summary>
    private static readonly WGSeatPlanRules Rules = new(140, 200, 28f, 0.2f, 0.15f, 11f, 3f);

    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Average = TimeSpan.FromMinutes(5);

    /// <summary>A round this old grows no further.</summary>
    private static readonly TimeSpan Old = TimeSpan.FromHours(5);

    [Test]
    public void SeatsOpenAFewAtATimeUpToWhatFits()
    {
        var planner = Busy(20f);
        Assert.That(planner.Look(Rules, 140, Old, TimeSpan.Zero).Seats, Is.EqualTo(140));
        Assert.That(planner.Look(Rules, 140, Old, Minute).Seats, Is.EqualTo(143));
        Assert.That(planner.Look(Rules, 140, Old, 2 * Minute).Seats, Is.EqualTo(149));

        // 8 ms to spare are 40 players.
        Assert.That(planner.Look(Rules, 140, Old, 60 * Minute).Seats, Is.EqualTo(180).Within(1));
        Assert.That(planner.Look(Rules, 140, Old, 60 * Minute).Seats, Is.EqualTo(180).Within(1));
    }

    [Test]
    public void SeatsOpenAFewAtATimeWhenTurnedOnLate()
    {
        var planner = Busy(20f);
        Assert.That(planner.Look(Rules, 140, Old, 60 * Minute).Seats, Is.EqualTo(180).Within(1));

        planner.StartFrom(140);
        Assert.That(planner.Look(Rules, 140, Old, Minute).Seats, Is.EqualTo(143));
        Assert.That(planner.Look(Rules, 140, Old, Minute).Seats, Is.EqualTo(146));

        // Off for a moment, with more players than the base: the next seats are on top of theirs.
        planner.StartFrom(160);
        Assert.That(planner.Look(Rules, 160, Old, Minute).Seats, Is.EqualTo(163));
        planner.StartFrom(90);
        Assert.That(planner.Look(Rules, 90, Old, Minute).Seats, Is.EqualTo(140), "There are fewer seats than the base.");
    }

    [Test]
    public void ThereIsALeastAndAMost()
    {
        var idle = Busy(2f);
        Assert.That(idle.Look(Rules, 140, Old, 60 * Minute).Seats, Is.EqualTo(200));

        var full = Busy(33f);
        Assert.That(full.Look(Rules, 90, Old, 60 * Minute).Seats, Is.EqualTo(140));
        Assert.That(full.Look(Rules, 140, Old, 60 * Minute).Seats, Is.EqualTo(140));

        // Fewer at most than at least opens none.
        Assert.That(idle.Look(Rules with { Most = 100 }, 140, Old, 60 * Minute).Seats, Is.EqualTo(140));
    }

    [Test]
    public void NobodyLosesASeatToTheLoad()
    {
        var planner = Busy(20f);
        planner.Look(Rules, 140, Old, 60 * Minute);
        planner.Look(Rules, 170, Old, 60 * Minute);

        planner.Note(33, 60 * Minute, Average);
        Assert.That(planner.Look(Rules, 170, Old, Minute).Seats, Is.EqualTo(170), "A seat that is taken was closed, or a free one wasn't.");
        Assert.That(planner.Look(Rules, 165, Old, Minute).Seats, Is.EqualTo(165), "The seat of someone who left went to the next on a busy server.");
    }

    [Test]
    public void RoomIsLeftForWhatTheRoundWillStillAdd()
    {
        Assert.That(WGSeatPlanner.StillToCome(TimeSpan.Zero), Is.EqualTo(1f));
        Assert.That(WGSeatPlanner.StillToCome(TimeSpan.FromMinutes(30)), Is.EqualTo(0.775f).Within(0.001f));
        Assert.That(WGSeatPlanner.StillToCome(TimeSpan.FromHours(3)), Is.EqualTo(0.12f).Within(0.001f));
        Assert.That(WGSeatPlanner.StillToCome(TimeSpan.FromHours(4)), Is.Zero);
        Assert.That(WGSeatPlanner.StillToCome(TimeSpan.FromDays(2)), Is.Zero);

        // 28 less 15 less 11 is room for 10.
        var plan = Busy(15f).Look(Rules, 140, TimeSpan.Zero, 60 * Minute);
        Assert.That(plan.GrowthMs, Is.EqualTo(11f));
        Assert.That(plan.Seats, Is.EqualTo(150).Within(1));
    }

    [Test]
    public void RoomIsLeftForWhatNewPlayersWillStillAdd()
    {
        var planner = Busy(20f);
        Assert.That(planner.Look(Rules, 140, Old, TimeSpan.Zero).JoinersMs, Is.Zero, "Those who are there at the start of the round count as new.");

        Assert.That(planner.Look(Rules, 160, Old, Minute).JoinersMs, Is.EqualTo(20 * 0.15f).Within(0.001f));
        Assert.That(planner.Look(Rules, 160, Old, 15 * Minute).JoinersMs, Is.EqualTo(10 * 0.15f).Within(0.001f));
        Assert.That(planner.Look(Rules, 160, Old, 15 * Minute).JoinersMs, Is.Zero, "Someone who came half an hour ago counts as new.");

        // Whoever takes the seat of someone who leaves adds nothing.
        planner.Look(Rules, 155, Old, Minute);
        Assert.That(planner.Look(Rules, 160, Old, TimeSpan.Zero).JoinersMs, Is.EqualTo(0f).Within(0.001f));
        Assert.That(planner.Look(Rules, 120, Old, TimeSpan.Zero).JoinersMs, Is.Zero, "Those who left made room before the tick shows it.");

        planner.Restart();
        planner.Note(20, Minute, Average);
        Assert.That(planner.Look(Rules, 170, TimeSpan.Zero, Minute).JoinersMs, Is.Zero, "The last round's players count in this one.");
    }

    [Test]
    public void TheAverageIsRightFromTheFirstTick()
    {
        var planner = new WGSeatPlanner();
        Assert.That(planner.Look(Rules, 140, Old, 60 * Minute).Seats, Is.EqualTo(140), "Seats opened before a tick was timed.");

        planner.Note(25, TimeSpan.FromSeconds(0.033), Average);
        Assert.That(planner.Look(Rules, 140, Old, Minute).TickMs, Is.EqualTo(25f).Within(0.001f));
    }

    [Test]
    public void AFreezeClosesNoSeats()
    {
        // All of a round's start is one tick.
        var tick = TimeSpan.FromSeconds(1 / 30.0);
        var planner = new WGSeatPlanner();
        planner.Note(20000, tick, Average);
        for (var i = 0; i < 1800; i++)
        {
            planner.Note(15, tick, Average);
        }

        Assert.That(planner.Look(Rules, 140, Old, Minute).TickMs, Is.EqualTo(15f).Within(0.1f));
    }

    [TestCase(0f, 0.2f, 3f)]
    [TestCase(float.NaN, 0.2f, 3f)]
    [TestCase(28f, 0f, 3f)]
    [TestCase(28f, float.NaN, 3f)]
    [TestCase(28f, 0.2f, 0f)]
    [TestCase(28f, 0.2f, float.NaN)]
    public void ASettingThatMakesNoSenseOpensNoSeats(float limit, float seat, float aMinute)
    {
        var rules = Rules with { LimitMs = limit, SeatMs = seat, AMinute = aMinute };
        var planner = Busy(5f);
        planner.Look(rules, 140, Old, Minute);
        Assert.That(planner.Look(rules, 140, Old, 60 * Minute).Seats, Is.EqualTo(140));
    }

    /// <summary>A planner for a round on a server with this much work in a tick.</summary>
    private static WGSeatPlanner Busy(float ms)
    {
        var planner = new WGSeatPlanner();
        planner.Restart();
        planner.Note(ms, Minute, Average);
        return planner;
    }
}
