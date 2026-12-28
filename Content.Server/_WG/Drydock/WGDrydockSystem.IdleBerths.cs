using System.Linq;
using System.Numerics;
using Content.Server._WG.DockLock;
using Content.Server._WG.NpcCrew.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Drydock;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Player;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Berths at a public yard (<see cref="WGDrydockOperatorComponent.WaitingLine"/>): ships wait in line when every berth is
/// taken, and one that has had no work for a while gives its berth up. Its crew is warned, then the yard casts it off and
/// sets it down in clear space beside the approach.
/// </summary>
public sealed partial class WGDrydockSystem
{
    [Dependency] private DockingSystem _docking = default!;

    /// <summary>Seconds before a ship is cast off that its crew hears of it again.</summary>
    private static readonly TimeSpan IdleReminder = TimeSpan.FromSeconds(15);

    /// <summary>Time between casting a ship off and moving it, for its doors to shut.</summary>
    private static readonly TimeSpan CastOffTime = TimeSpan.FromSeconds(5);

    /// <summary>A berth not looked at for this long starts its idle time over.</summary>
    private static readonly TimeSpan IdleGap = TimeSpan.FromSeconds(10);

    /// <summary>Tiles kept clear around a ship set down outside, tiles between the spots tried, and how many are tried.</summary>
    private const float ClearMargin = 8f, ClearStep = 24f;
    private const int ClearTries = 12;

    #region Line

    /// <summary>Puts a ship in line for a berth, or changes its order and keeps its place.</summary>
    private void JoinLine(EntityUid op, EntityUid ship, EntityUid? helm, EntityUid actor, string? upgrade, int tier)
    {
        var user = PlayerOf(actor);
        var line = EnsureComp<WGDrydockLineComponent>(op).Waiting;
        var waiter = new WGDrydockWaiter
        {
            Ship = ship,
            Payer = _stationAi.WGAiIn(actor) ?? actor,
            PayerUser = user,
            PayerCharacter = CharacterOf(user),
            Helm = helm,
            Upgrade = upgrade,
            Tier = tier,
            Until = _timing.CurTime + TimeSpan.FromSeconds(_cfg.GetCVar(DrydockCVars.LineSeconds)),
        };

        var place = line.FindIndex(other => other.Ship == ship);
        if (place >= 0)
        {
            line[place] = waiter;
        }
        else
        {
            place = line.Count;
            line.Add(waiter);
        }

        Tell(actor, helm, Loc.GetString("wg-drydock-line-joined", ("place", place + 1)));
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

    /// <summary>Adds the caller's place in line, or the offer of one, to a booking window's state.</summary>
    private void AddLineState(EntityUid op, EntityUid? ship, bool taken, WGDrydockConsoleState state)
    {
        if (!TryComp<WGDrydockOperatorComponent>(op, out var comp) || !comp.WaitingLine)
            return;

        state.CanWait = taken;
        if (taken)
            state.Notice = Loc.GetString("wg-drydock-line-offer");

        if (!TryComp<WGDrydockLineComponent>(op, out var line) || line.Waiting.FindIndex(w => w.Ship == ship) is not (>= 0 and var place))
            return;

        state.LinePlace = place + 1;
        state.BookingSeconds = (float) Math.Max(0d, (line.Waiting[place].Until - _timing.CurTime).TotalSeconds);
        state.Notice = Loc.GetString("wg-drydock-line-place", ("place", place + 1));
    }

    /// <summary>Drops those who can't wait any longer, and books the first in line that a free berth fits.</summary>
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
                // The order was started or booked some other way, or its payer or ship is gone.
                if (TerminatingOrDeleted(waiter.Ship) || TerminatingOrDeleted(waiter.Payer)
                    || TryFindJob(waiter.Ship, out _) || TryFindBooking(waiter.Ship, out _)
                    || PlayerOf(PayingBody(waiter.Payer)) is not { } user
                    || user != waiter.PayerUser || CharacterOf(user) != waiter.PayerCharacter)
                {
                    line.Waiting.Remove(waiter);
                    continue;
                }

                var payer = PayingBody(waiter.Payer);
                if (curTime >= waiter.Until || !OperatorAlive(op) || Transform(waiter.Ship).MapID != Transform(op).MapID)
                {
                    line.Waiting.Remove(waiter);
                    Tell(payer, waiter.Helm, Loc.GetString("wg-drydock-line-lapsed"));
                    continue;
                }

                if (Evaluate(waiter.Ship, GetBerths(op)).Chosen == null)
                    continue;

                line.Waiting.Remove(waiter);
                Book(op, comp, waiter.Ship, waiter.Helm, payer, waiter.Upgrade, waiter.Tier);
            }
        }
    }

    #endregion

    #region Idle ships

    /// <summary>
    /// Notes how long each berth's ship has had no work, and for every ship in line asks one idle ship to give way: the
    /// one already asked, else the one idle longest, in a berth that fits.
    /// </summary>
    private void UpdateIdleBerths(TimeSpan curTime)
    {
        var yards = new List<EntityUid>();
        var query = EntityQueryEnumerator<WGDrydockOperatorComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.WaitingLine && OperatorAlive(uid))
                yards.Add(uid);
        }

        var idleTime = _cfg.GetCVar(DrydockCVars.IdleSeconds);
        foreach (var op in yards)
        {
            var berths = GetBerths(op);
            var idle = new List<(BerthSlot Slot, WGDrydockIdleBerthComponent Idle)>();
            foreach (var slot in berths)
            {
                if (TrackIdle(slot, curTime) is { } tracked)
                    idle.Add((slot, tracked));
            }

            var asked = new HashSet<EntityUid>();
            if (idleTime > 0f && TryComp<WGDrydockLineComponent>(op, out var line))
            {
                var order = idle.OrderBy(i => i.Idle.LeaveAt == null).ThenBy(i => i.Idle.Since).ToList();
                foreach (var waiter in line.Waiting)
                {
                    var fits = FittingBerths(waiter.Ship, berths).Select(b => b.Console).ToHashSet();
                    foreach (var (slot, ship) in order)
                    {
                        if (ship.Ship == waiter.Ship || !fits.Contains(slot.Console) || asked.Contains(slot.Console)
                            || ship.LeaveAt == null && (curTime - ship.Since).TotalSeconds < idleTime
                            || !MayMove(ship.Ship, slot.Berth.Grid))
                            continue;

                        asked.Add(slot.Console);
                        AskToLeave(slot, ship, curTime);
                        break;
                    }
                }
            }

            foreach (var (slot, ship) in idle)
            {
                if (ship.LeaveAt == null || asked.Contains(slot.Console))
                    continue;

                ship.LeaveAt = ship.MoveAt = null;
                ship.Reminded = ship.WaitedAshore = false;
                TellCrew(ship.Ship, Loc.GetString("wg-drydock-idle-stay", ("berth", slot.Berth.Label), ("ship", Name(ship.Ship))));
            }
        }
    }

    /// <summary>Notes the idle ship in a berth. Null when the berth is empty, or its ship is being worked on or booked.</summary>
    private WGDrydockIdleBerthComponent? TrackIdle(BerthSlot slot, TimeSpan curTime)
    {
        if (GetBerthedShip(slot.Console, slot.Comp) is not { } ship)
        {
            RemComp<WGDrydockIdleBerthComponent>(slot.Console);
            return null;
        }

        var idle = EnsureComp<WGDrydockIdleBerthComponent>(slot.Console);
        var busy = HasComp<WGDrydockJobComponent>(slot.Console) || TryFindJob(ship, out _) || TryFindBooking(ship, out _);
        if (idle.Ship != ship || busy || curTime - idle.Checked > IdleGap)
        {
            idle.Ship = ship;
            idle.Since = curTime;
            idle.LeaveAt = idle.MoveAt = null;
            idle.Reminded = idle.WaitedAshore = false;
        }

        idle.Checked = curTime;
        return busy ? null : idle;
    }

    /// <summary>
    /// Whether the yard may move a ship at all: it can fly back by itself, nothing but the yard holds it, and nobody would
    /// come to harm.
    /// </summary>
    private bool MayMove(EntityUid ship, EntityUid yard)
    {
        if (TerminatingOrDeleted(ship) || !TryComp<ShuttleComponent>(ship, out var shuttle) || !shuttle.Enabled
            || !shuttle.LinearThrust.Any(thrust => thrust > 0f) || !HasHelm(ship)
            || HasComp<PreventPilotComponent>(ship) || HasComp<FTLComponent>(ship) || HasComp<WGDrydockUnbreakableComponent>(ship)
            || IsOutpost(ship) || _dockingTubes.IsOut(ship))
            return false;

        // Another ship docked to it, or a judge's clamp, holds it here.
        foreach (var dock in _docking.GetDocks(ship))
        {
            if (dock.Comp.DockedWith is { } port
                && (Transform(port).GridUid != yard
                    || CompOrNull<WGDockLockComponent>(port)?.Clamp == true
                    || CompOrNull<WGDockLockComponent>(dock.Owner)?.Clamp == true))
                return false;
        }

        return !JoinedTo(ship, yard) && !CrewAtRisk(ship);
    }

    /// <summary>Whether a tether or the like joins a ship to anything but <paramref name="except"/>.</summary>
    private bool JoinedTo(EntityUid ship, EntityUid? except)
    {
        if (!TryComp<JointComponent>(ship, out var joints))
            return false;

        foreach (var joint in joints.GetJoints.Values)
        {
            var other = joint.BodyAUid == ship ? joint.BodyBUid : joint.BodyAUid;
            if (other != except)
                return true;
        }

        return false;
    }

    private bool HasHelm(EntityUid ship)
    {
        var helms = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (helms.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == ship && xform.Anchored)
                return true;
        }

        return false;
    }

    /// <summary>Whether someone aboard is badly hurt, someone floats beside the hull, or an NPC crew flies the ship.</summary>
    private bool CrewAtRisk(EntityUid ship)
    {
        var pilots = EntityQueryEnumerator<WGPilotDutyComponent, TransformComponent>();
        while (pilots.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == ship)
                return true;
        }

        if (!TryComp<MapGridComponent>(ship, out var grid))
            return true;

        var map = Transform(ship).MapID;
        var hull = _transform.GetWorldMatrix(ship).TransformBox(grid.LocalAABB).Enlarged(ClearMargin);
        var people = EntityQueryEnumerator<MobStateComponent, MindContainerComponent, TransformComponent>();
        while (people.MoveNext(out var uid, out var state, out var mind, out var xform))
        {
            if (!mind.HasMind)
                continue;

            if (xform.GridUid == ship)
            {
                if (_mobState.IsCritical(uid, state))
                    return true;
            }
            else if (xform.GridUid == null && xform.MapID == map && !_mobState.IsDead(uid, state)
                     && hull.Contains(_transform.GetWorldPosition(xform)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Warns an idle ship's crew, reminds them, and once their time is up casts the ship off and moves it clear.</summary>
    private void AskToLeave(BerthSlot slot, WGDrydockIdleBerthComponent idle, TimeSpan curTime)
    {
        var ship = idle.Ship;
        if (idle.LeaveAt is not { } leaveAt)
        {
            var warning = Math.Max(0f, _cfg.GetCVar(DrydockCVars.IdleWarningSeconds));
            idle.LeaveAt = curTime + TimeSpan.FromSeconds(warning);
            Warn(slot, ship, idle.LeaveAt.Value - curTime);
            return;
        }

        if (curTime < leaveAt)
        {
            if (!idle.Reminded && leaveAt - curTime <= IdleReminder)
            {
                idle.Reminded = true;
                Warn(slot, ship, leaveAt - curTime);
            }

            return;
        }

        if (idle.MoveAt is { } moveAt)
        {
            if (curTime >= moveAt)
                MoveClear(slot, ship);
            return;
        }

        // An owner ashore with nobody awake aboard gets time to board, since the ship can't be walked to afterwards.
        if (!idle.WaitedAshore && OwnerAshore(ship, slot.Berth.Grid))
        {
            var extra = _cfg.GetCVar(DrydockCVars.IdleAshoreSeconds);
            if (extra < 0f)
                return;

            idle.WaitedAshore = true;
            if (extra > 0f)
            {
                idle.LeaveAt = curTime + TimeSpan.FromSeconds(extra);
                idle.Reminded = false;
                TellCrew(ship, Loc.GetString("wg-drydock-idle-board", ("ship", Name(ship)), ("seconds", (int) extra)));
                return;
            }
        }

        if (ClearSpot(slot.Berth, ship) == null)
            return;

        CastOff(ship, slot.Berth.Grid);
        idle.MoveAt = curTime + CastOffTime;
        TellCrew(ship, Loc.GetString("wg-drydock-idle-cast-off", ("ship", Name(ship))));
    }

    private void Warn(BerthSlot slot, EntityUid ship, TimeSpan left)
    {
        TellCrew(ship, Loc.GetString("wg-drydock-idle-warning", ("ship", Name(ship)), ("berth", slot.Berth.Label),
            ("seconds", (int) Math.Ceiling(left.TotalSeconds))));
    }

    /// <summary>Undocks a ship from the yard. Its docking doors shut as they do for its own pilot.</summary>
    private void CastOff(EntityUid ship, EntityUid yard)
    {
        foreach (var dock in _docking.GetDocks(ship).ToArray())
        {
            if (dock.Comp.DockedWith is { } port && Transform(port).GridUid == yard)
                _docking.Undock(dock);
        }
    }

    /// <summary>Sets a cast-off ship down at rest in clear space by the berth's approach, turned as it was.</summary>
    private void MoveClear(BerthSlot slot, EntityUid ship)
    {
        // Docked again meanwhile, or tied up some other way: it is cast off once more, or left until it is free.
        CastOff(ship, slot.Berth.Grid);
        if (JoinedTo(ship, null) || ClearSpot(slot.Berth, ship) is not { } spot || Transform(slot.Berth.Grid).MapUid is not { } map)
            return;

        var from = _transform.GetWorldPosition(ship);
        var rotation = _transform.GetWorldRotation(ship);
        var place = spot - rotation.RotateVec(Comp<MapGridComponent>(ship).LocalAABB.Center);
        _stasis.Wake(ship);
        _physics.SetLinearVelocity(ship, _physics.GetMapLinearVelocity(slot.Berth.Grid));
        _physics.SetAngularVelocity(ship, 0f);
        _transform.SetCoordinates(ship, Transform(ship), new EntityCoordinates(map, place), rotation: rotation);

        RemComp<WGDrydockIdleBerthComponent>(slot.Console);
        TellCrew(ship, Loc.GetString("wg-drydock-idle-moved", ("ship", Name(ship)), ("berth", slot.Berth.Label),
            ("distance", (int) (spot - from).Length())));
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"The drydock moved idle ship {ToPrettyString(ship)} out of berth {slot.Berth.Label} at {ToPrettyString(slot.Console)} for a ship in line");
    }

    /// <summary>
    /// The world position nearest the berth's mouth, beside its approach lane, where a ship has clear space on every side,
    /// or null.
    /// </summary>
    private Vector2? ClearSpot(WGDrydockBerth berth, EntityUid ship)
    {
        if (!TryComp<MapGridComponent>(ship, out var grid))
            return null;

        var radius = grid.LocalAABB.Size.Length() / 2f + ClearMargin;
        var approach = berth.Approach;
        var across = new Vector2(-approach.Y, approach.X);
        var length = Math.Abs(approach.X) * berth.Area.Width + Math.Abs(approach.Y) * berth.Area.Height;
        var width = Math.Abs(across.X) * berth.Area.Width + Math.Abs(across.Y) * berth.Area.Height;
        var toWorld = _transform.GetWorldMatrix(berth.Grid);
        var map = Transform(berth.Grid).MapID;
        for (var i = 0; i < ClearTries; i++)
        {
            var outward = approach * (length / 2f + radius + i * ClearStep);
            foreach (var side in new[] { 1f, -1f })
            {
                var spot = Vector2.Transform(berth.Area.Center + outward + across * side * (width / 2f + radius), toWorld);
                if (IsClear(map, Box2.CenteredAround(spot, new Vector2(radius * 2f, radius * 2f)), ship))
                    return spot;
            }
        }

        return null;
    }

    /// <summary>Whether no other grid and nobody floating free is in a box.</summary>
    private bool IsClear(MapId map, Box2 box, EntityUid ship)
    {
        _grids.Clear();
        _map.FindGridsIntersecting(map, box, ref _grids);
        var blocked = _grids.Any(grid => grid.Owner != ship);
        _grids.Clear();
        if (blocked)
            return false;

        var people = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (people.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == null && xform.MapID == map && box.Contains(_transform.GetWorldPosition(xform)))
                return false;
        }

        return true;
    }

    /// <summary>Whether a ship's owner is on the yard while nobody awake is aboard the ship.</summary>
    private bool OwnerAshore(EntityUid ship, EntityUid yard)
    {
        var ashore = false;
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { } body || TerminatingOrDeleted(body) || HasComp<GhostComponent>(body))
                continue;

            var on = Transform(body).GridUid;
            if (on == ship && _mobState.IsAlive(body))
                return false;

            ashore |= on == yard && Owns(session, body, ship);
        }

        return ashore;
    }

    /// <summary>Whether a ship is registered to a player, or their character holds its deed.</summary>
    private bool Owns(ICommonSession session, EntityUid body, EntityUid ship)
    {
        return CompOrNull<ShipOwnershipComponent>(ship)?.OwnerUserId == session.UserId || _shipAccess.IsOwner(body, ship);
    }

    /// <summary>Tells everybody aboard a ship and its owner, wherever they are, in chat and at their cursor.</summary>
    private void TellCrew(EntityUid ship, string message)
    {
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { } body || TerminatingOrDeleted(body)
                || Transform(body).GridUid != ship && !Owns(session, body, ship))
                continue;

            _chat.DispatchServerMessage(session, message);
            _popup.PopupCursor(message, body, PopupType.LargeCaution);
        }
    }

    #endregion
}
