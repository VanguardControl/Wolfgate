using System.Linq;
using System.Numerics;
using Content.Server._WG.DockLock;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.ShipShields;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Drydock;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Database;
using Content.Shared.Localizations;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Idle ships at a public yard (<see cref="WGDrydockOperatorComponent.WaitingLine"/>): while another ship waits for a berth,
/// one that has had no work for a while is warned, cast off and set down in clear space beside the approach.
/// </summary>
public sealed partial class WGDrydockSystem
{
    [Dependency] private DockingSystem _docking = default!;

    /// <summary>Seconds before a ship is cast off that its crew hears of it again.</summary>
    private static readonly TimeSpan IdleReminder = TimeSpan.FromSeconds(15);

    /// <summary>Time between casting a ship off and moving it, for its doors to shut.</summary>
    private static readonly TimeSpan CastOffTime = TimeSpan.FromSeconds(5);

    /// <summary>A ship out of its berth for longer than this starts its idle time over.</summary>
    private static readonly TimeSpan IdleGap = TimeSpan.FromSeconds(60);

    /// <summary>The most idle time one look at a berth counts, so time spent outside it isn't.</summary>
    private static readonly TimeSpan IdleStep = TimeSpan.FromSeconds(2);

    /// <summary>Tiles kept clear around a ship set down outside, tiles between the spots tried, and how many are tried.</summary>
    private const float ClearMargin = 8f, ClearStep = 24f;
    private const int ClearTries = 12;

    /// <summary>When each ship was last shot at.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _shotAt = new();

    private void InitializeIdleBerths()
    {
        SubscribeLocalEvent<WGCrewHullHitEvent>(OnBerthedHullHit);
        SubscribeLocalEvent<WGShipShieldAttackedEvent>(OnBerthedShieldHit);
    }

    private void OnBerthedHullHit(ref WGCrewHullHitEvent args) => NoteShot(args.Grid);

    private void OnBerthedShieldHit(ref WGShipShieldAttackedEvent args) => NoteShot(args.Grid);

    private void NoteShot(EntityUid ship)
    {
        // Ships come and go; old hits are dropped now and then so the list stays small.
        if (_shotAt.Count > 128)
        {
            foreach (var old in _shotAt.Keys.Where(hit => !ShotLately(hit)).ToList())
            {
                _shotAt.Remove(old);
            }
        }

        _shotAt[ship] = _timing.CurTime;
    }

    private bool ShotLately(EntityUid ship)
    {
        return _shotAt.TryGetValue(ship, out var at) && (_timing.CurTime - at).TotalSeconds < _cfg.GetCVar(DrydockCVars.ShotSeconds);
    }

    /// <summary>
    /// Notes how long each berth's ship has had no work. Then every booked berth with another ship in it is cleared, and one
    /// idle ship is asked to give way for each ship in line: the one already asked, else the one idle longest, in a berth
    /// that fits. One that can't be moved now is passed over for the next.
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

        foreach (var op in yards)
        {
            var berths = GetBerths(op);
            var idle = new List<(BerthSlot Slot, Entity<WGDrydockIdleShipComponent> Ship)>();
            foreach (var slot in berths)
            {
                if (TrackIdle(slot, curTime) is { } tracked)
                    idle.Add((slot, tracked));
            }

            if (_cfg.GetCVar(DrydockCVars.IdleSeconds) <= 0f)
                continue;

            // Berths somebody could use, and those already looked at this time round.
            var wanted = new HashSet<EntityUid>();
            var seen = new HashSet<EntityUid>();

            // A hull across two berths is listed for both, but asked once: whether each ship asked is making way.
            var asked = new Dictionary<EntityUid, bool>();
            var order = idle.OrderBy(i => i.Ship.Comp.LeaveAt == null).ThenBy(i => i.Ship.Comp.Since).ToList();
            foreach (var (slot, ship) in order)
            {
                if (!TryComp<WGDrydockBookingComponent>(slot.Console, out var booking) || booking.Ship == ship.Owner)
                    continue;

                wanted.Add(slot.Console);
                seen.Add(slot.Console);
                if (!asked.ContainsKey(ship))
                    asked[ship] = AskToLeave(slot, ship, curTime, booked: true);
            }

            foreach (var waiter in CompOrNull<WGDrydockLineComponent>(op)?.Waiting ?? new List<WGDrydockWaiter>())
            {
                var fits = FittingBerths(waiter.Ship, berths).Select(b => b.Console).ToHashSet();
                var served = waiter.AwaySince != null;
                foreach (var (slot, ship) in order)
                {
                    if (ship.Owner == waiter.Ship || !fits.Contains(slot.Console))
                        continue;

                    wanted.Add(slot.Console);
                    if (served || !seen.Add(slot.Console))
                        continue;

                    if (!asked.TryGetValue(ship, out served))
                        asked[ship] = served = AskToLeave(slot, ship, curTime, booked: false);
                }
            }

            foreach (var (slot, ship) in idle)
            {
                if (ship.Comp.LeaveAt == null || seen.Contains(slot.Console) || asked.ContainsKey(ship))
                    continue;

                // Another ship makes way first, so this one's time stands still. With nobody left to make way for, it stays.
                if (wanted.Contains(slot.Console))
                {
                    HoldCountdown(ship.Comp);
                    continue;
                }

                ship.Comp.LeaveAt = ship.Comp.MoveAt = null;
                ship.Comp.Reminded = false;
                TellCrew(ship, slot.Berth.Grid, Loc.GetString("wg-drydock-idle-stay", ("berth", slot.Berth.Label), ("ship", Name(ship))),
                    Loc.GetString("wg-drydock-idle-stay-popup"));
            }
        }
    }

    /// <summary>
    /// Brings the idle time of the ship in a berth up to date. Null when the berth is empty or its ship is being worked on,
    /// which is all that starts the time over.
    /// </summary>
    private Entity<WGDrydockIdleShipComponent>? TrackIdle(BerthSlot slot, TimeSpan curTime)
    {
        if (GetBerthedShip(slot.Console, slot.Comp, overhang: false) is not { } ship)
            return null;

        if (HasComp<WGDrydockJobComponent>(slot.Console) || TryFindJob(ship, out _))
        {
            RemComp<WGDrydockIdleShipComponent>(ship);
            return null;
        }

        if (!TryComp<WGDrydockIdleShipComponent>(ship, out var idle) || curTime - idle.Checked > IdleGap)
        {
            RemComp<WGDrydockIdleShipComponent>(ship);
            idle = AddComp<WGDrydockIdleShipComponent>(ship);
            idle.Since = idle.Checked = curTime;
        }

        var passed = curTime - idle.Checked;
        idle.Checked = curTime;
        idle.Step = passed < IdleStep ? passed : IdleStep;
        idle.Since += passed - idle.Step;
        idle.LeaveAt += passed - idle.Step;
        if (passed > IdleStep)
            idle.MoveAt = null;

        // Booking the berth it is in keeps a ship there while the work gets going, but not over and over.
        idle.Shielded = TryFindBooking(ship, out var booked) && booked == slot.Console
            && idle.ShieldUsed.TotalSeconds < _cfg.GetCVar(DrydockCVars.BookingShieldSeconds);
        if (idle.Shielded)
            idle.ShieldUsed += idle.Step;

        return (ship, idle);
    }

    /// <summary>Puts a warned ship's countdown back by the time that just passed. One already cast off is cast off anew later.</summary>
    private static void HoldCountdown(WGDrydockIdleShipComponent idle)
    {
        idle.LeaveAt += idle.Step;
        idle.MoveAt = null;
    }

    /// <summary>
    /// Warns an idle ship's crew once its time is up, reminds them, then casts the ship off and moves it clear. False while
    /// it isn't due or can't be moved, so another ship is asked instead.
    /// </summary>
    private bool AskToLeave(BerthSlot slot, Entity<WGDrydockIdleShipComponent> ship, TimeSpan curTime, bool booked)
    {
        var idle = ship.Comp;
        if (idle.Shielded)
        {
            HoldCountdown(idle);
            return false;
        }

        if (idle.LeaveAt == null && (curTime - idle.Since).TotalSeconds < Allowance(ship, slot.Berth.Grid, curTime - idle.Since, booked))
            return false;

        // The countdown stands still while something aboard or around the ship keeps it here, though not for ever: after
        // that it runs on, and the ship is moved as soon as it can be.
        if (!MayMove(ship, slot))
        {
            idle.MoveAt = null;
            if (idle.LeaveAt != null && idle.Paused.TotalSeconds < _cfg.GetCVar(DrydockCVars.IdlePauseSeconds))
            {
                idle.Paused += idle.Step;
                HoldCountdown(idle);
            }

            return false;
        }

        if (idle.LeaveAt is not { } leaveAt)
        {
            var warning = TimeSpan.FromSeconds(Math.Max(0f, _cfg.GetCVar(DrydockCVars.IdleWarningSeconds)));
            idle.LeaveAt = curTime + warning;
            Warn(slot, ship, warning);
            return true;
        }

        if (curTime < leaveAt)
        {
            if (!idle.Reminded && leaveAt - curTime <= IdleReminder)
            {
                idle.Reminded = true;
                Warn(slot, ship, leaveAt - curTime);
            }

            return true;
        }

        // Cast off, or docked again since: its doors get their time to shut.
        if (idle.MoveAt is not { } moveAt || CastOff(ship, slot.Berth.Grid))
        {
            CastOff(ship, slot.Berth.Grid);
            if (idle.MoveAt == null)
                TellCrew(ship, slot.Berth.Grid, Loc.GetString("wg-drydock-idle-cast-off", ("ship", Name(ship))),
                    Loc.GetString("wg-drydock-idle-cast-off-popup"));
            idle.MoveAt = curTime + CastOffTime;
            return true;
        }

        return curTime < moveAt || MoveClear(slot, ship);
    }

    /// <summary>Seconds without work a ship may keep its berth for before it is asked to leave.</summary>
    private float Allowance(EntityUid ship, EntityUid yard, TimeSpan idle, bool booked)
    {
        var usual = _cfg.GetCVar(DrydockCVars.IdleSeconds);
        if (booked)
            return Math.Min(usual, _cfg.GetCVar(DrydockCVars.IdleBookedSeconds));

        // Looking for its crew ashore can wait until it matters.
        var ashore = _cfg.GetCVar(DrydockCVars.IdleAshoreSeconds);
        return ashore > usual && idle.TotalSeconds >= usual && idle.TotalSeconds < ashore && CrewAshore(ship, yard) ? ashore : usual;
    }

    #region Safety

    /// <summary>
    /// Whether the yard may move a ship now: it can fly back by itself, it lies still, nothing but the yard holds it, it
    /// wasn't shot at lately, nobody would come to harm, and there is room for it outside.
    /// </summary>
    private bool MayMove(EntityUid ship, BerthSlot slot)
    {
        var yard = slot.Berth.Grid;
        if (TerminatingOrDeleted(ship) || !CanFly(ship) || HasComp<FTLComponent>(ship) || HasComp<WGDrydockUnbreakableComponent>(ship)
            || IsOutpost(ship) || _dockingTubes.IsOut(ship) || ShotLately(ship) || !IsHeldStill(slot.Console, slot.Comp, ship)
            || IsTurning(slot.Comp, ship, yard))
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

        return !JoinedTo(ship, yard) && !CrewAtRisk(ship) && ClearSpot(slot.Berth, ship) != null;
    }

    /// <summary>Whether a ship turns against the yard so fast that its corners move faster than the console's start speed.</summary>
    private bool IsTurning(WGDrydockConsoleComponent comp, EntityUid ship, EntityUid yard)
    {
        if (!TryComp<MapGridComponent>(ship, out var grid))
            return false;

        var turn = Math.Abs(_physics.GetMapAngularVelocity(ship) - _physics.GetMapAngularVelocity(yard));
        return turn * grid.LocalAABB.Size.Length() / 2f > comp.MaxStartSpeed;
    }

    /// <summary>Whether a ship has a helm and a linear thruster fitted. Switched off or without power, they still count.</summary>
    private bool CanFly(EntityUid ship)
    {
        if (!TryComp<ShuttleComponent>(ship, out var shuttle) || !shuttle.Enabled || HasComp<PreventPilotComponent>(ship))
            return false;

        var helm = false;
        var helms = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (!helm && helms.MoveNext(out _, out _, out var xform))
        {
            helm = xform.GridUid == ship && xform.Anchored;
        }

        if (!helm)
            return false;

        var thrusters = EntityQueryEnumerator<ThrusterComponent, TransformComponent>();
        while (thrusters.MoveNext(out _, out var thruster, out var xform))
        {
            if (thruster.Type == ThrusterType.Linear && xform.GridUid == ship && xform.Anchored)
                return true;
        }

        return false;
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

        var floating = new List<Vector2>();
        var people = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (people.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid == null && xform.MapID == map)
                floating.Add(_transform.GetWorldPosition(xform));
        }

        for (var i = 0; i < ClearTries; i++)
        {
            var outward = approach * (length / 2f + radius + i * ClearStep);
            foreach (var side in new[] { 1f, -1f })
            {
                var spot = Vector2.Transform(berth.Area.Center + outward + across * side * (width / 2f + radius), toWorld);
                var box = Box2.CenteredAround(spot, new Vector2(radius * 2f, radius * 2f));
                _grids.Clear();
                _map.FindGridsIntersecting(map, box, ref _grids);
                var clear = _grids.All(other => other.Owner == ship) && !floating.Any(at => box.Contains(at));
                _grids.Clear();
                if (clear)
                    return spot;
            }
        }

        return null;
    }

    #endregion

    #region Moving

    private void Warn(BerthSlot slot, EntityUid ship, TimeSpan left)
    {
        var seconds = (int) Math.Ceiling(left.TotalSeconds);
        TellCrew(ship, slot.Berth.Grid,
            Loc.GetString("wg-drydock-idle-warning", ("ship", Name(ship)), ("berth", slot.Berth.Label), ("seconds", seconds)),
            Loc.GetString("wg-drydock-idle-warning-popup", ("seconds", seconds)));
    }

    /// <summary>Undocks a ship from the yard. Its docking doors shut as they do for its own pilot. False if it wasn't docked.</summary>
    private bool CastOff(EntityUid ship, EntityUid yard)
    {
        var docked = false;
        foreach (var dock in _docking.GetDocks(ship).ToArray())
        {
            if (dock.Comp.DockedWith is not { } port || Transform(port).GridUid != yard)
                continue;

            _docking.Undock(dock);
            docked = true;
        }

        return docked;
    }

    /// <summary>
    /// Sets a cast-off ship down at rest in clear space by the berth's approach, turned as it was. False if something still
    /// ties it to the yard.
    /// </summary>
    private bool MoveClear(BerthSlot slot, EntityUid ship)
    {
        var yard = slot.Berth.Grid;
        if (JoinedTo(ship, null) || ClearSpot(slot.Berth, ship) is not { } spot || Transform(yard).MapUid is not { } map)
            return false;

        var rotation = _transform.GetWorldRotation(ship);
        var place = spot - rotation.RotateVec(Comp<MapGridComponent>(ship).LocalAABB.Center);
        _stasis.Wake(ship);
        _physics.SetLinearVelocity(ship, _physics.GetMapLinearVelocity(yard));
        _physics.SetAngularVelocity(ship, 0f);
        _transform.SetCoordinates(ship, Transform(ship), new EntityCoordinates(map, place), rotation: rotation);
        RemComp<WGDrydockIdleShipComponent>(ship);

        // Its own booking would keep the berth from the ship it was moved for.
        if (TryComp<WGDrydockBookingComponent>(slot.Console, out var booking) && booking.Ship == ship)
            RemoveBooking(slot.Console, booking);

        // From the berth's console, where its crew ashore will look for it.
        var way = spot - _transform.GetWorldPosition(slot.Console);
        TellCrew(ship, yard, Loc.GetString("wg-drydock-idle-moved", ("ship", Name(ship)), ("berth", slot.Berth.Label),
            ("distance", (int) way.Length()), ("direction", ContentLocalizationManager.FormatDirection(way.GetDir()).ToLowerInvariant()),
            ("x", (int) spot.X), ("y", (int) spot.Y)),
            Loc.GetString("wg-drydock-idle-moved-popup"));
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"The drydock moved idle ship {ToPrettyString(ship)} out of berth {slot.Berth.Label} at {ToPrettyString(slot.Console)} for another ship");
        return true;
    }

    #endregion

    #region Crew

    /// <summary>
    /// Whether a ship's owner or one of its crew is on the yard, alive, whoever else is aboard the ship. A body counts while
    /// its player is away from the game.
    /// </summary>
    private bool CrewAshore(EntityUid ship, EntityUid yard)
    {
        var people = EntityQueryEnumerator<MindContainerComponent, MobStateComponent, TransformComponent>();
        while (people.MoveNext(out var uid, out var mind, out var state, out var xform))
        {
            if (xform.GridUid == yard && mind.HasMind && !_mobState.IsDead(uid, state)
                && (OwnsShip(CompOrNull<MindComponent>(mind.Mind)?.UserId, uid, ship) || IsShipCrew(uid, ship)))
                return true;
        }

        return false;
    }

    /// <summary>Whether a ship is registered to a player, or the body they are in holds its deed or an owner's card.</summary>
    private bool OwnsShip(NetUserId? user, EntityUid body, EntityUid ship)
    {
        return user != null && CompOrNull<ShipOwnershipComponent>(ship)?.OwnerUserId == user || _shipAccess.IsOwner(body, ship);
    }

    /// <summary>Whether somebody's card is on a ship's allow list or crew list. Sharing its faction or company isn't enough.</summary>
    private bool IsShipCrew(EntityUid body, EntityUid ship)
    {
        return TryComp<WGShipAccessComponent>(ship, out var access)
               && _shipAccess.TryGetCard(body, out var card)
               && _shipAccess.TryGetKey(card, out var key)
               && (_shipAccess.TryGetEntry(access, key, out _) || access.CrewKeys.Contains(key));
    }

    /// <summary>
    /// Tells everybody aboard a ship, its owner wherever they are, and its crew on the yard: in full in chat, and in a few
    /// words at their cursor, where a long line runs off the screen.
    /// </summary>
    private void TellCrew(EntityUid ship, EntityUid yard, string message, string brief)
    {
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { } body || TerminatingOrDeleted(body))
                continue;

            var on = Transform(body).GridUid;
            if (on != ship && !OwnsShip(session.UserId, body, ship) && !(on == yard && IsShipCrew(body, ship)))
                continue;

            _chat.DispatchServerMessage(session, message);
            _popup.PopupCursor(brief, body, PopupType.LargeCaution);
        }
    }

    #endregion
}
