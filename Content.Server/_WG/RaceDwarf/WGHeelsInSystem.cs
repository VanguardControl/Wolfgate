using System.Numerics;
using Content.Server.Actions;
using Content.Server.Hands.Systems;
using Content.Shared._WG.RaceDwarf;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Gravity;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Rejuvenate;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceDwarf;

/// <summary>
/// Heels In. The next job the dwarf starts stops breaking on damage, and the dwarf is rooted until it ends. A stun, a fall,
/// cuffs or being dragged away still end it, and so does the dwarf.
/// </summary>
public sealed partial class WGHeelsInSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private StaminaSystem _stamina = default!;
    [Dependency] private WGDwarfReadySystem _ready = default!;
    [Dependency] private WGHeelsInJobsSystem _jobs = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHeelsInComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGHeelsInComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGHeelsInComponent, WGHeelsInActionEvent>(OnAction);
        SubscribeLocalEvent<WGHeelsInComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGHeelsInActiveComponent, DisarmedEvent>(OnShoved,
            before: new[] { typeof(HandsSystem), typeof(StaminaSystem) });
    }

    private void OnMapInit(Entity<WGHeelsInComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGHeelsInComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
        if (TerminatingOrDeleted(ent))
            return;

        RemComp<WGHeelsInActiveComponent>(ent);
        RemComp<WGRootedComponent>(ent);
    }

    private void OnRejuvenate(Entity<WGHeelsInComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.NextUse = TimeSpan.Zero;
        ent.Comp.NoJobsUntil = TimeSpan.Zero;
        _actions.SetCooldown(ent.Comp.ActionEntity, TimeSpan.Zero);
    }

    private void OnAction(Entity<WGHeelsInComponent> ent, ref WGHeelsInActionEvent args)
    {
        Toggle(ent);
    }

    /// <summary>Digs in for the next job, lets go again, or gives up on the job under way.</summary>
    public void Toggle(Entity<WGHeelsInComponent> ent)
    {
        if (TryComp<WGHeelsInActiveComponent>(ent, out var active))
        {
            if (active.Job is { } job)
            {
                GiveUp(ent, job);
                return;
            }

            if (active.WaitingSince != null)
            {
                LetGo(ent);
                _ready.Tell(ent, "wg-dwarf-heels-off");
                return;
            }
        }

        if (_ready.Refuses(ent))
            return;

        var now = _timing.CurTime;
        if (now < ent.Comp.NextUse || now < ent.Comp.NoJobsUntil)
        {
            _ready.Tell(ent, "wg-dwarf-heels-wait");
            return;
        }

        EnsureComp<WGHeelsInActiveComponent>(ent).WaitingSince = now;
        _actions.SetToggled(ent.Comp.ActionEntity, true);
        _ready.Tell(ent, "wg-dwarf-heels-on");
    }

    private void GiveUp(Entity<WGHeelsInComponent> ent, ushort job)
    {
        LetGo(ent);
        ent.Comp.NoJobsUntil = _timing.CurTime + ent.Comp.GiveUpWait;
        // Stays on to turn away the next jobs.
        EnsureComp<WGHeelsInActiveComponent>(ent);
        if (_doAfter.IsRunning(ent, job))
            _doAfter.Cancel(ent, job);
        _ready.Tell(ent, "wg-dwarf-heels-gave-up");
    }

    /// <summary>Ends the use, whatever stage it was at, and starts showing what is left of the wait.</summary>
    private void LetGo(Entity<WGHeelsInComponent> ent)
    {
        RemComp<WGHeelsInActiveComponent>(ent);
        RemComp<WGRootedComponent>(ent);
        _actions.SetToggled(ent.Comp.ActionEntity, false);
        if (ent.Comp.NextUse > _timing.CurTime)
            _actions.SetCooldown(ent.Comp.ActionEntity, ent.Comp.NextUse - _timing.CurTime);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<WGHeelsInActiveComponent, WGHeelsInComponent>();
        _active.Clear();
        while (query.MoveNext(out var uid, out var active, out var heels))
        {
            _active.Add((uid, active, heels));
        }

        foreach (var (uid, active, heels) in _active)
        {
            if (TerminatingOrDeleted(uid))
                continue;

            Entity<WGHeelsInComponent> ent = (uid, heels);
            if (active.Job is { } job)
                SeeThrough(ent, job);
            else if (active.WaitingSince is { } since)
                WaitForJob(ent, active, since);
            else
                TurnAway(ent);
        }
    }

    private readonly List<(EntityUid, WGHeelsInActiveComponent, WGHeelsInComponent)> _active = new();

    private void WaitForJob(Entity<WGHeelsInComponent> ent, WGHeelsInActiveComponent active, TimeSpan since)
    {
        if (_timing.CurTime - since > ent.Comp.WaitForJob || !_ready.CanAct(ent))
        {
            LetGo(ent);
            _ready.Tell(ent, "wg-dwarf-heels-off");
            return;
        }

        if (!TryComp<DoAfterComponent>(ent, out var doAfters) || FindJob(doAfters, since) is not { } job)
            return;

        // From here on neither a hit nor the damage it does breaks it. Everything else about the job stays as it was.
        job.Args.BreakOnDamage = false;
        Dirty(ent, doAfters);

        active.WaitingSince = null;
        active.Job = job.Index;
        ent.Comp.NextUse = _timing.CurTime + ent.Comp.Cooldown;
        EnsureComp<WGRootedComponent>(ent);
        _ready.Tell(ent, "wg-dwarf-heels-in");
    }

    /// <summary>A job begun since a moment and still under way.</summary>
    private (ushort Index, DoAfterArgs Args)? FindJob(DoAfterComponent doAfters, TimeSpan since)
    {
        foreach (var doAfter in doAfters.DoAfters.Values)
        {
            if (!doAfter.Cancelled && !doAfter.Completed && doAfter.StartTime >= since && _jobs.IsJob(doAfter.Args))
                return (doAfter.Index, doAfter.Args);
        }

        return null;
    }

    private void SeeThrough(Entity<WGHeelsInComponent> ent, ushort job)
    {
        if (!_doAfter.IsRunning(ent, job))
        {
            LetGo(ent);
            return;
        }

        if (!_ready.CanAct(ent))
        {
            _doAfter.Cancel(ent, job);
            LetGo(ent);
            return;
        }

        // Standing firm: a shove or a blow doesn't slide it off the spot. Whoever drags it away still can.
        if (TryComp<PhysicsComponent>(ent, out var body) && body.LinearVelocity != Vector2.Zero && !_gravity.IsWeightless(ent.Owner)
            && !(TryComp<PullableComponent>(ent, out var pulled) && pulled.BeingPulled))
            _physics.SetLinearVelocity(ent, Vector2.Zero, body: body);
    }

    /// <summary>For a while after giving up, any job it starts stops at once.</summary>
    private void TurnAway(Entity<WGHeelsInComponent> ent)
    {
        if (_timing.CurTime >= ent.Comp.NoJobsUntil)
        {
            RemComp<WGHeelsInActiveComponent>(ent);
            return;
        }

        if (!TryComp<DoAfterComponent>(ent, out var doAfters) || FindJob(doAfters, TimeSpan.Zero) is not { } job)
            return;

        _doAfter.Cancel(ent, job.Index, doAfters);
        _ready.Tell(ent, "wg-dwarf-heels-no-heart");
    }

    /// <summary>A shove winds a dwarf at work as it does anyone, and floors a tired one, but doesn't take the tool away.</summary>
    private void OnShoved(Entity<WGHeelsInActiveComponent> ent, ref DisarmedEvent args)
    {
        if (args.Handled || ent.Comp.Job == null || !TryComp<StaminaComponent>(ent, out var stamina) || stamina.Critical)
            return;

        _stamina.TakeStaminaDamage(ent, args.PushProbability * stamina.CritThreshold, stamina, source: args.Source);
        args.PopupPrefix = "disarm-action-shove-";
        args.IsStunned = stamina.Critical;
        args.Handled = true;
    }
}
