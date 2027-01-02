using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server.Actions;
using Content.Server.Popups;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Lattice;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Sight;

/// <summary>Who has their eyes shut on the Shard and what it costs them. Each client works out what is seen.</summary>
public sealed partial class WGCathedralSightSystem : EntitySystem
{
    private static readonly EntProtoId Action = "WGActionCathedralShutEyes";
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    /// <summary>How long somebody who can't hold Drift keeps their eyes shut at a time, and has them open after it.</summary>
    private static readonly TimeSpan Spell = TimeSpan.FromSeconds(60);

    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private WGCathedralHintSystem _hints = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGChoirSystem _choir = default!;
    [Dependency] private WGDriftMindSystem _drift = default!;
    [Dependency] private WGShutEyesSystem _eyes = default!;

    private readonly HashSet<EntityUid> _here = new();

    /// <summary>Who has used the button in this round, whichever body they did it in.</summary>
    private readonly HashSet<NetUserId> _used = new();
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShutEyesComponent, WGCathedralShutEyesActionEvent>(OnAction);
        SubscribeLocalEvent<WGShutEyesComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGShutEyesComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _used.Clear());
    }

    private void OnShutdown(Entity<WGShutEyesComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent.Comp.Action);
        if (!ent.Comp.Shut || TerminatingOrDeleted(ent))
            return;

        ent.Comp.Shut = false;
        _eyes.Refresh(ent);
    }

    /// <summary>How much somebody sees of the world as it is sung, 0 to 1.</summary>
    public float Of(EntityUid mob)
    {
        return WGCathedralSight.Of(CompOrNull<WGDriftComponent>(mob)?.Mind ?? 0f, IsShut(mob), !_quiet.IsQuiet(mob));
    }

    /// <summary>Whether somebody has their eyes shut by their own choice.</summary>
    public bool IsShut(EntityUid mob) => TryComp<WGShutEyesComponent>(mob, out var eyes) && eyes.Shut;

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        _here.Clear();
        foreach (var (session, mob) in _world.Visitors())
        {
            _here.Add(mob);
            var eyes = Give(session, mob);
            if (eyes.Glimpses is { } until && now >= until)
            {
                eyes.Glimpses = null;
                Set((mob, eyes), eyes.Theirs);
            }

            var quiet = _quiet.IsQuiet(mob);
            if (eyes.Quiet != quiet)
            {
                eyes.Quiet = quiet;
                Dirty(mob, eyes);
                _eyes.Refresh(mob);
            }

            if (eyes.Theirs || _mobs.IsDead(mob) || quiet)
                continue;

            if (eyes.Shut && _drift.CanDrift(mob))
                _drift.Add(mob, WGCathedralSight.Costs * (float) Every.TotalSeconds, WGDriftFlavour.Unmooring, WGCathedralSight.Most);
            else if (eyes.Shut && now >= eyes.Opens)
                Set((mob, eyes), false);

            // The Lattice asks those who are on the sector's own map. Here the song does.
            _choir.Consider(session, mob, CompOrNull<WGDriftComponent>(mob)?.Mind ?? 0f);
        }

        var all = EntityQueryEnumerator<WGShutEyesComponent>();
        while (all.MoveNext(out var uid, out _))
        {
            if (!_here.Contains(uid))
                RemCompDeferred<WGShutEyesComponent>(uid);
        }
    }

    /// <summary>Lets somebody who has come shut their eyes. The Choir and the dead have them shut already.</summary>
    private WGShutEyesComponent Give(ICommonSession session, EntityUid mob)
    {
        var theirs = HasComp<GhostComponent>(mob) || _world.Belongs(mob);
        var known = theirs || _used.Contains(session.UserId);
        var eyes = EnsureComp<WGShutEyesComponent>(mob);
        if (eyes.Action == null || eyes.Known != known)
        {
            if (eyes.Action == null)
                _actions.AddAction(mob, ref eyes.Action, Action);

            eyes.Known = known;
            Dirty(mob, eyes);
        }

        if (eyes.Theirs == theirs)
            return eyes;

        eyes.Theirs = theirs;
        Set((mob, eyes), theirs);
        return eyes;
    }

    /// <summary>Has one of the Choir see the world as it is until a time, and then no longer.</summary>
    public void Glimpse(EntityUid mob, TimeSpan until)
    {
        if (!TryComp<WGShutEyesComponent>(mob, out var eyes) || !eyes.Theirs || !eyes.Shut && eyes.Glimpses == null)
            return;

        eyes.Glimpses = until;
        if (eyes.Shut)
            Set((mob, eyes), false);
    }

    private void Set(Entity<WGShutEyesComponent> ent, bool shut)
    {
        ent.Comp.Shut = shut;
        ent.Comp.Opens = _timing.CurTime + Spell;
        if (!shut)
            ent.Comp.Rested = _timing.CurTime + Spell;

        _actions.SetToggled(ent.Comp.Action, shut);
        Dirty(ent);
        _eyes.Refresh(ent);
        if (!TryComp<WGPilgrimComponent>(ent, out var pilgrim))
            return;

        pilgrim.EyesOpen = !shut;
        Dirty(ent, pilgrim);
    }

    private void OnAction(Entity<WGShutEyesComponent> ent, ref WGCathedralShutEyesActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        ent.Comp.Glimpses = null;
        ent.Comp.Known = true;
        if (TryComp<ActorComponent>(ent, out var actor))
            _used.Add(actor.PlayerSession.UserId);

        if (!ent.Comp.Shut && !ent.Comp.Theirs && !_drift.CanDrift(ent) && _timing.CurTime < ent.Comp.Rested)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-sight-rest"), ent, ent);
            return;
        }

        Set(ent, !ent.Comp.Shut);
        if (ent.Comp.Shut && !_quiet.IsQuiet(ent))
            _hints.Tell(ent, WGCathedralHint.Shut);
    }

    private void OnExamined(Entity<WGShutEyesComponent> ent, ref ExaminedEvent args)
    {
        // One of the pilgrims has nothing about them that the others don't.
        if (ent.Comp.Shut && args.Examined != args.Examiner && !HasComp<WGPilgrimComponent>(ent))
            args.PushMarkup(Loc.GetString("wg-cathedral-sight-shut", ("who", ent.Owner)));
    }
}
