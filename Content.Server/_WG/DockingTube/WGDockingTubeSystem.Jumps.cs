using Content.Server.Power.EntitySystems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.DockingTube;

// Jumps. While a drive spools up, an empty passage casts off and comes in by itself. One with something in it warns, and is
// torn early enough to leak before the ships go.
public sealed partial class WGDockingTubeSystem
{
    /// <summary>Ships whose drive has just begun to spool, looked at on the next update when the jump is set up.</summary>
    private readonly HashSet<EntityUid> _spooling = new();

    /// <summary>Passages that couldn't come in for a jump, each with the ship that is jumping.</summary>
    private readonly Dictionary<EntityUid, EntityUid> _jumping = new();

    private readonly List<EntityUid> _settled = new();

    /// <summary>
    /// Clears every passage of the ships about to jump together, and any other ship's passage docked to one of them, while
    /// they are still where they were. An empty one is taken in; one with something in it is torn off.
    /// </summary>
    public void TearForJump(EntityUid ship)
    {
        if (_out.Count == 0)
            return;

        foreach (var tube in JumpingWith(ship))
        {
            _jumping.Remove(tube);
            if (tube.Comp.State != WGDockingTubeState.Leaking && tube.Comp.GripGrid != ship && this.IsPowered(tube, EntityManager) && IsEmpty(tube))
                Stow(tube);
            else
                TearOff(tube, "wg-docking-tube-torn-jump");
        }
    }

    private void OnJumpSpool(Entity<FTLComponent> ent, ref ComponentStartup args)
    {
        if (_out.Count > 0 && HasComp<MapGridComponent>(ent))
            _spooling.Add(ent);
    }

    private List<Entity<WGDockingTubeComponent>> JumpingWith(EntityUid ship)
    {
        var group = new HashSet<EntityUid>();
        _shuttles.GetAllDockedShuttles(ship, group);
        return OutOn(group.Contains, true);
    }

    private bool IsEmpty(Entity<WGDockingTubeComponent> ent)
    {
        return TryGetMount(ent, out var mount) && FirstInside(mount, 1, ent.Comp.Sections.Count) == null;
    }

    private void CheckJumps()
    {
        foreach (var ship in _spooling)
        {
            if (TerminatingOrDeleted(ship) || !IsSpooling(ship, out _))
                continue;

            foreach (var tube in JumpingWith(ship))
            {
                // One that holds on to a ship against its will doesn't let go because that ship means to leave.
                if (tube.Comp.GripGrid == ship)
                {
                    Warn(tube, "wg-docking-tube-warn-jump");
                    _jumping[tube] = ship;
                    continue;
                }

                if (tube.Comp.State is not WGDockingTubeState.Leaking and not WGDockingTubeState.Retracting && !ComeIn(tube))
                {
                    Warn(tube, "wg-docking-tube-warn-jump");
                    _jumping[tube] = ship;
                }
            }
        }

        _spooling.Clear();
        _settled.Clear();
        foreach (var (uid, ship) in _jumping)
        {
            if (!TryComp<WGDockingTubeComponent>(uid, out var comp) || !_out.Contains(uid)
                || comp.State is WGDockingTubeState.Leaking or WGDockingTubeState.Retracting
                || TerminatingOrDeleted(ship) || !IsSpooling(ship, out var left))
            {
                _settled.Add(uid);
                continue;
            }

            if (left <= comp.LeakTime)
            {
                _settled.Add(uid);
                Tear((uid, comp), "wg-docking-tube-torn-jump");
            }
            else if (comp.GripGrid != ship && ComeIn((uid, comp)))
            {
                _settled.Add(uid);
            }
        }

        foreach (var uid in _settled)
        {
            _jumping.Remove(uid);
        }
    }

    private bool IsSpooling(EntityUid ship, out TimeSpan left)
    {
        left = TimeSpan.Zero;
        if (!TryComp<FTLComponent>(ship, out var ftl) || ftl.State != FTLState.Starting)
            return false;

        left = ftl.StateTime.End - _timing.CurTime;
        return true;
    }

    /// <summary>Casts a passage off and starts taking it in, if it is empty and has power.</summary>
    private bool ComeIn(Entity<WGDockingTubeComponent> ent)
    {
        if (!this.IsPowered(ent, EntityManager) || !IsEmpty(ent))
            return false;

        CastOff(ent);
        if (RetractRefusal(ent) != null)
            return false;

        _hatches.SetLocked(ent, true);
        TryShut(ent);
        SetState(ent, WGDockingTubeState.Retracting);
        Activate(ent, TimeSpan.Zero);
        Say(ent, Loc.GetString("wg-docking-tube-jump-in"));
        return true;
    }
}
