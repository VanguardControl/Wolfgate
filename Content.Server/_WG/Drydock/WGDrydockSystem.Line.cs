using Content.Shared._WG.CCVar;
using Content.Shared._WG.Drydock;
using Content.Shared.Popups;
using Robust.Shared.Network;

namespace Content.Server._WG.Drydock;

/// <summary>
/// The line at a public yard (<see cref="WGDrydockOperatorComponent.WaitingLine"/>): when every berth that fits is taken, an
/// order puts the ship in line and is booked once a berth is free for it.
/// </summary>
public sealed partial class WGDrydockSystem
{
    /// <summary>
    /// Puts a ship in line for a berth, or changes its order and keeps its place and its time. False if it can't get in line,
    /// or somebody who couldn't would take over its place.
    /// </summary>
    private bool JoinLine(EntityUid op, EntityUid ship, EntityUid? helm, EntityUid actor, string? upgrade, int tier)
    {
        var now = _timing.CurTime;
        var user = PlayerOf(actor);
        var line = EnsureComp<WGDrydockLineComponent>(op);
        var place = line.Waiting.FindIndex(other => other.Ship == ship);
        if ((place < 0 || line.Waiting[place].PayerUser != user) && LineRefusal(op, line, ship, user, now) is { } refusal)
        {
            Tell(actor, helm, refusal);
            return false;
        }

        var waiter = new WGDrydockWaiter
        {
            Ship = ship,
            Payer = _stationAi.WGAiIn(actor) ?? actor,
            PayerUser = user,
            PayerCharacter = CharacterOf(user),
            Helm = helm,
            Upgrade = upgrade,
            Tier = tier,
            Until = place >= 0 ? line.Waiting[place].Until : now + TimeSpan.FromSeconds(_cfg.GetCVar(DrydockCVars.LineSeconds)),
        };

        if (place >= 0)
        {
            line.Waiting[place] = waiter;
        }
        else
        {
            place = line.Waiting.Count;
            line.Waiting.Add(waiter);
        }

        Tell(actor, helm, Loc.GetString("wg-drydock-line-joined", ("place", place + 1)));
        return true;
    }

    /// <summary>Why a ship can't get in line: its player waits with another one, let a booking lapse lately, or it is too far off.</summary>
    private string? LineRefusal(EntityUid op, WGDrydockLineComponent line, EntityUid ship, NetUserId? user, TimeSpan now)
    {
        if (user is not { } player)
            return Loc.GetString("drydock-console-no-character");

        if (line.Barred.TryGetValue(player, out var until) && now < until)
            return Loc.GetString("wg-drydock-line-barred", ("minutes", (int) Math.Ceiling((until - now).TotalMinutes)));

        if (line.Waiting.Find(other => other.PayerUser == player) is { } held)
            return Loc.GetString("wg-drydock-line-one-place", ("ship", TerminatingOrDeleted(held.Ship) ? string.Empty : Name(held.Ship)));

        return InLineRange(op, ship) ? null : Loc.GetString("wg-drydock-line-too-far", ("range", (int) _cfg.GetCVar(DrydockCVars.LineRange)));
    }

    /// <summary>Whether a ship is near enough to an operator's yard to wait in line there.</summary>
    private bool InLineRange(EntityUid op, EntityUid ship)
    {
        return Transform(op).MapID == Transform(ship).MapID
               && (_transform.GetWorldPosition(op) - _transform.GetWorldPosition(ship)).Length() <= _cfg.GetCVar(DrydockCVars.LineRange);
    }

    /// <summary>Whether a ship is in an operator's line.</summary>
    private bool InLine(EntityUid op, EntityUid ship)
    {
        return TryComp<WGDrydockLineComponent>(op, out var line) && line.Waiting.Exists(waiter => waiter.Ship == ship);
    }

    /// <summary>Takes a ship out of every line.</summary>
    private void LeaveLine(EntityUid ship)
    {
        var query = EntityQueryEnumerator<WGDrydockLineComponent>();
        while (query.MoveNext(out _, out var line))
        {
            line.Waiting.RemoveAll(waiter => waiter.Ship == ship);
        }
    }

    /// <summary>Keeps a player out of an operator's line for a while, after a berth held for them went unused.</summary>
    private void BarFromLine(EntityUid op, NetUserId? user)
    {
        if (user is { } player && CompOrNull<WGDrydockOperatorComponent>(op)?.WaitingLine == true)
            EnsureComp<WGDrydockLineComponent>(op).Barred[player] = _timing.CurTime + TimeSpan.FromSeconds(_cfg.GetCVar(DrydockCVars.LineBarSeconds));
    }

    /// <summary>The free berths that go to ships in line ahead of this one, or to anybody in line when it isn't.</summary>
    private HashSet<EntityUid> KeptForLine(EntityUid op, EntityUid? ship, List<BerthSlot> berths)
    {
        var kept = new HashSet<EntityUid>();
        if (CompOrNull<WGDrydockOperatorComponent>(op)?.WaitingLine != true || !TryComp<WGDrydockLineComponent>(op, out var line))
            return kept;

        foreach (var waiter in line.Waiting)
        {
            if (waiter.Ship == ship)
                break;

            if (waiter.AwaySince == null && !TerminatingOrDeleted(waiter.Ship)
                && PickFreeBerth(waiter.Ship, FittingBerths(waiter.Ship, berths), kept) is { } slot)
                kept.Add(slot.Console);
        }

        return kept;
    }

    /// <summary>Adds the caller's place in line, or the offer of one, to a booking window's state.</summary>
    private void AddLineState(EntityUid op, EntityUid? ship, bool taken, WGDrydockConsoleState state)
    {
        if (ship is not { } caller || !TryComp<WGDrydockOperatorComponent>(op, out var comp) || !comp.WaitingLine)
            return;

        // A ship being worked on needs no berth, and one with a booking has one, even while another ship sits in it.
        if (TryFindJob(caller, out _))
            return;

        state.CanWait = taken;
        if (TryFindBooking(caller, out _))
        {
            state.Notice = taken ? Loc.GetString("wg-drydock-booking-blocked") : state.Notice;
            return;
        }

        if (taken)
            state.Notice = Loc.GetString("wg-drydock-line-offer");

        if (!TryComp<WGDrydockLineComponent>(op, out var line))
            return;

        var place = line.Waiting.FindIndex(waiter => waiter.Ship == caller);
        if (place < 0)
            return;

        state.LinePlace = place + 1;
        state.BookingSeconds = (float) Math.Max(0d, (line.Waiting[place].Until - _timing.CurTime).TotalSeconds);
        state.Notice = Loc.GetString("wg-drydock-line-place", ("place", place + 1));
    }

    /// <summary>Drops those who can't wait any longer, and books each ship a free berth is there for, first in line first.</summary>
    private void UpdateLines(TimeSpan curTime)
    {
        var lines = new List<(EntityUid Op, WGDrydockOperatorComponent Comp, WGDrydockLineComponent Line)>();
        var query = EntityQueryEnumerator<WGDrydockOperatorComponent, WGDrydockLineComponent>();
        while (query.MoveNext(out var uid, out var comp, out var line))
        {
            if (line.Waiting.Count > 0)
                lines.Add((uid, comp, line));
        }

        foreach (var (op, comp, line) in lines)
        {
            foreach (var waiter in line.Waiting.ToArray())
            {
                UpdateWaiter(op, comp, line, waiter, curTime);
            }
        }
    }

    private void UpdateWaiter(EntityUid op, WGDrydockOperatorComponent comp, WGDrydockLineComponent line, WGDrydockWaiter waiter, TimeSpan curTime)
    {
        // The order was started or booked some other way.
        if (!TerminatingOrDeleted(waiter.Ship) && (TryFindJob(waiter.Ship, out _) || TryFindBooking(waiter.Ship, out _)))
        {
            line.Waiting.Remove(waiter);
            return;
        }

        if (TerminatingOrDeleted(waiter.Ship) || TerminatingOrDeleted(waiter.Payer) || curTime >= waiter.Until || !OperatorAlive(op)
            || !InLineRange(op, waiter.Ship))
        {
            DropWaiter(line, waiter);
            return;
        }

        // A player who dropped out of the game keeps their place for a while; berths aren't kept or cleared for them meanwhile.
        var payer = PayingBody(waiter.Payer);
        if (PlayerOf(payer) is not { } user)
        {
            waiter.AwaySince ??= curTime;
            if ((curTime - waiter.AwaySince.Value).TotalSeconds >= _cfg.GetCVar(DrydockCVars.LineAwaySeconds))
                DropWaiter(line, waiter);
            return;
        }

        waiter.AwaySince = null;
        if (user != waiter.PayerUser || CharacterOf(user) != waiter.PayerCharacter)
        {
            DropWaiter(line, waiter);
            return;
        }

        var berths = GetBerths(op);
        if (Evaluate(waiter.Ship, berths, KeptForLine(op, waiter.Ship, berths)).Chosen == null)
            return;

        // Booking takes the ship out of line. A booking that is refused says why, and the place is lost with it.
        Book(op, comp, waiter.Ship, waiter.Helm, payer, waiter.Upgrade, waiter.Tier);
        line.Waiting.Remove(waiter);
        if (TryFindBooking(waiter.Ship, out var console))
            Comp<WGDrydockBookingComponent>(console).FromLine = true;
    }

    /// <summary>Ends a place in line and tells whoever held it, in whatever body they are now.</summary>
    private void DropWaiter(WGDrydockLineComponent line, WGDrydockWaiter waiter)
    {
        line.Waiting.Remove(waiter);
        var message = Loc.GetString("wg-drydock-line-lapsed");
        SayToHelm(waiter.Helm, message);
        if (waiter.PayerUser is not { } user || !_player.TryGetSessionById(user, out var session))
            return;

        _chat.DispatchServerMessage(session, message);
        _popup.PopupCursor(message, session, PopupType.Medium);
    }
}
