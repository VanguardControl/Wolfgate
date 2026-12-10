using Content.Server.Ghost;
using Content.Shared._WG.Proteans;
using Content.Shared.ActionBlocker;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.IdentityManagement;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._WG.Proteans;

/// <summary>
/// A worn Protean driving its host's body. Neither mind changes hands: the Protean's mind visits the host, and the
/// host's own mind, if it is in the body, visits a passenger inside it. Ending control unvisits both, so each player
/// lands back in the body their mind owns.
/// </summary>
public sealed partial class WGProteanWornSystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    private static readonly TimeSpan ControlInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextControl;

    private void InitializeControl()
    {
        SubscribeLocalEvent<WGProteanWornComponent, WGProteanControlActionEvent>(OnControlAction);
        SubscribeLocalEvent<WGProteanHostComponent, WGProteanOfferControlActionEvent>(OnOfferControl);
        SubscribeLocalEvent<WGProteanControlledComponent, WGProteanReleaseControlActionEvent>(OnReleaseControl);
        SubscribeLocalEvent<WGProteanControlledComponent, MobStateChangedEvent>(OnControlledState);
        SubscribeLocalEvent<WGProteanControlledComponent, DamageChangedEvent>(OnControlledDamage);
        SubscribeLocalEvent<WGProteanControlledComponent, MindUnvisitedMessage>(OnDriverLeft);
        SubscribeLocalEvent<WGProteanPassengerComponent, WGProteanTakeBackActionEvent>(OnTakeBack);
        SubscribeLocalEvent<WGProteanPassengerComponent, MindUnvisitedMessage>(OnPassengerLeft);
        SubscribeLocalEvent<GhostAttemptHandleEvent>(OnControlGhostAttempt);
        SubscribeNetworkEvent<GhostReturnToBodyRequest>(OnControlGhostReturn, before: new[] { typeof(GhostSystem) });
    }

    /// <summary>Upkeep for driving, and the end of it once the Protean runs thin.</summary>
    private void UpdateControl(TimeSpan now)
    {
        if (now < _nextControl)
            return;

        _nextControl = now + ControlInterval;
        var seconds = (float) ControlInterval.TotalSeconds;
        var ended = new List<(EntityUid Host, LocId? Line)>();
        var query = EntityQueryEnumerator<WGProteanControlledComponent>();
        while (query.MoveNext(out var host, out var controlled))
        {
            if (!TryComp(controlled.Protean, out WGProteanWearableComponent? wearable)
                || !TryComp(controlled.Protean, out WGNanomassComponent? nanomass))
            {
                ended.Add((host, null));
                continue;
            }

            var upkeep = _mobState.IsAlive(host) ? wearable.ControlConsentedUpkeep : wearable.ControlDownedUpkeep;
            _nanomass.SpendMass((controlled.Protean, nanomass), upkeep * seconds);
            if (nanomass.Thin)
                ended.Add((host, "wg-protean-control-thin"));
            else if (HostPlayerStranded(host))
                ended.Add((host, "wg-protean-control-taken-back"));
        }

        foreach (var (host, line) in ended)
        {
            EndControl(host, line);
        }
    }

    /// <summary>
    /// The host's own player came back to their body some way that couldn't attach them, such as a revival prompt,
    /// and is left with nothing.
    /// </summary>
    private bool HostPlayerStranded(EntityUid host)
    {
        return _mind.TryGetMind(host, out _, out var mind)
               && mind.VisitingEntity == null
               && _players.TryGetSessionById(mind.UserId, out var session)
               && session.AttachedEntity == null;
    }

    private void OnControlAction(Entity<WGProteanWornComponent> ent, ref WGProteanControlActionEvent args)
    {
        if (args.Handled)
            return;

        var host = ent.Comp.Host;
        if (ControlRefusal(ent) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return;
        }

        args.Handled = true;
        if (!_mobState.IsAlive(host))
        {
            TryStartControl(ent, false);
            return;
        }

        if (!_players.TryGetSessionByEntity(host, out var session))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-control-no-answer"), ent, ent);
            return;
        }

        var protean = ent.Owner;
        if (!TryAsk(protean, session,
                Loc.GetString("wg-protean-control-ask-title"),
                Loc.GetString("wg-protean-control-ask-body", ("name", Identity.Name(protean, EntityManager, host))),
                Loc.GetString("wg-protean-control-ask-accept"),
                Loc.GetString("wg-protean-control-ask-decline"),
                accepted => Answered(protean, host, accepted, "asked")))
            return;

        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(protean):player} asked {ToPrettyString(host):host} for control of their body");
    }

    private void OnOfferControl(Entity<WGProteanHostComponent> ent, ref WGProteanOfferControlActionEvent args)
    {
        if (args.Handled || !TryComp(ent.Comp.Protean, out WGProteanWornComponent? worn) || worn.Host != ent.Owner)
            return;

        var protean = ent.Comp.Protean;
        if (ControlRefusal((protean, worn)) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return;
        }

        if (!_players.TryGetSessionByEntity(protean, out var session))
        {
            _popup.PopupEntity(Loc.GetString("wg-protean-control-no-answer"), ent, ent);
            return;
        }

        args.Handled = true;
        var host = ent.Owner;
        if (!TryAsk(protean, session,
                Loc.GetString("wg-protean-control-offer-title"),
                Loc.GetString("wg-protean-control-offer-body", ("name", Identity.Name(host, EntityManager, protean))),
                Loc.GetString("wg-protean-control-offer-accept"),
                Loc.GetString("wg-protean-control-offer-decline"),
                accepted => Answered(protean, host, accepted, "offered")))
            return;

        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(host):host} offered {ToPrettyString(protean):player} control of their body");
    }

    /// <summary>A yes from the host, or from the Protean, while the two are still together and the host awake.</summary>
    private void Answered(EntityUid protean, EntityUid host, bool accepted, string how)
    {
        if (!accepted)
        {
            _adminLog.Add(LogType.WGProtean, LogImpact.Low, $"Control {how} between {ToPrettyString(protean):player} and {ToPrettyString(host):host} was declined");
            return;
        }

        if (!TryComp(protean, out WGProteanWornComponent? worn) || worn.Host != host || !_mobState.IsAlive(host))
            return;

        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"Control {how} between {ToPrettyString(protean):player} and {ToPrettyString(host):host} was accepted");
        TryStartControl((protean, worn), true);
    }

    /// <summary>Why the Protean can't drive its host now, if it can't.</summary>
    private LocId? ControlRefusal(Entity<WGProteanWornComponent> ent)
    {
        var host = ent.Comp.Host;
        if (HasComp<WGProteanControlledComponent>(host)
            || HasComp<VisitingMindComponent>(host)
            || !_mind.TryGetMind(ent, out _, out var mind) || mind.VisitingEntity != null)
            return "wg-protean-control-busy";

        // A player in the host's body whose mind isn't theirs has nowhere to be sent.
        if (HasComp<ActorComponent>(host) && !_mind.TryGetMind(host, out _, out _))
            return "wg-protean-control-busy";

        if (TryComp(ent, out WGNanomassComponent? nanomass) && nanomass.Thin)
            return "wg-protean-control-thin";

        return null;
    }

    /// <summary>
    /// The Protean starts driving its host: the host's own player, if in the body, moves to a passenger inside it,
    /// then the Protean's player moves into the body. A downed body is stood up.
    /// </summary>
    public bool TryStartControl(Entity<WGProteanWornComponent> ent, bool consented)
    {
        var host = ent.Comp.Host;
        if (ControlRefusal(ent) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return false;
        }

        if (!TryComp(ent, out WGProteanWearableComponent? wearable)
            || !_mind.TryGetMind(ent, out var proteanMind, out var proteanMindComp))
            return false;

        var controlled = new WGProteanControlledComponent
        {
            Protean = ent,
            Consented = consented,
            DeadSpeed = wearable.ControlDeadSpeed,
            ProteanMind = proteanMind,
        };
        AddComp(host, controlled);

        if (_mind.TryGetMind(host, out var hostMind, out var hostMindComp) && hostMindComp.VisitingEntity == null)
        {
            var passenger = Spawn(wearable.ControlPassenger, MapCoordinates.Nullspace);
            var seat = _container.EnsureContainer<ContainerSlot>(host, WGProteanControlledComponent.PassengerContainer);
            _container.Insert(passenger, seat, force: true);
            var passengerComp = EnsureComp<WGProteanPassengerComponent>(passenger);
            passengerComp.Host = host;
            _actions.AddAction(passenger, ref passengerComp.TakeBackAction, wearable.ControlTakeBackAction);
            controlled.Passenger = passenger;
            controlled.HostMind = hostMind;
            _mind.Visit(hostMind, passenger, hostMindComp);
            _popup.PopupEntity(Loc.GetString("wg-protean-control-passenger"), passenger, passenger, PopupType.MediumCaution);
        }

        _mind.Visit(proteanMind, host, proteanMindComp);
        _actions.AddAction(host, ref controlled.ReleaseAction, wearable.ControlReleaseAction);

        if (!_mobState.IsAlive(host))
            _standing.Stand(host, force: true);
        _blocker.UpdateCanMove(host);
        _speed.RefreshMovementSpeedModifiers(host);
        Dirty(host, controlled);

        _popup.PopupEntity(Loc.GetString("wg-protean-control-taken", ("host", Identity.Entity(host, EntityManager))), host, host);
        _popup.PopupEntity(Loc.GetString("wg-protean-control-taken-others", ("host", Identity.Entity(host, EntityManager))), host, Filter.PvsExcept(host), true);
        var how = consented ? "with their consent" : _mobState.IsDead(host) ? "while dead" : "while down";
        _adminLog.Add(LogType.WGProtean, LogImpact.High, $"{ToPrettyString(ent.Owner):player} took control of {ToPrettyString(host):host} {how}");
        return true;
    }

    /// <summary>
    /// Hands the host's body back: the Protean's player returns to the Protean, then the host's own player to their
    /// body. A body still down lies down again.
    /// </summary>
    public void EndControl(EntityUid host, LocId? message = null)
    {
        if (!TryComp(host, out WGProteanControlledComponent? controlled) || controlled.Ending)
            return;

        controlled.Ending = true;
        var protean = controlled.Protean;

        if (controlled.ProteanMind is { } proteanMind && TryComp(proteanMind, out MindComponent? proteanMindComp)
            && proteanMindComp.VisitingEntity == host)
        {
            _mind.UnVisit(proteanMind, proteanMindComp);

            // A Protean being deleted can't take its player back; they leave the body anyway and get a ghost.
            if (_players.TryGetSessionById(proteanMindComp.UserId, out var driver) && driver.AttachedEntity == host)
                _players.SetAttachedEntity(driver, null);
        }

        if (controlled.HostMind is { } hostMind && TryComp(hostMind, out MindComponent? hostMindComp)
            && controlled.Passenger is { } seat && hostMindComp.VisitingEntity == seat)
            _mind.UnVisit(hostMind, hostMindComp);

        // Someone who came back to the body while it was driven, and couldn't be attached, is attached now.
        if (!TerminatingOrDeleted(host) && _mind.TryGetMind(host, out _, out var owner) && owner.VisitingEntity == null
            && _players.TryGetSessionById(owner.UserId, out var session) && session.AttachedEntity == null)
            _players.SetAttachedEntity(session, host);

        if (controlled.Passenger is { } passenger && !TerminatingOrDeleted(passenger))
            QueueDel(passenger);

        _actions.RemoveAction(host, controlled.ReleaseAction);
        RemComp<WGProteanControlledComponent>(host);

        if (!TerminatingOrDeleted(host))
        {
            if (!_mobState.IsAlive(host))
                _standing.Down(host);
            _blocker.UpdateCanMove(host);
            _speed.RefreshMovementSpeedModifiers(host);
        }

        if (message is { } line && !TerminatingOrDeleted(protean))
            _popup.PopupEntity(Loc.GetString(line, ("host", Identity.Entity(host, EntityManager))), protean, protean, PopupType.MediumCaution);
        var why = message?.Id ?? "left, removed or deleted";
        _adminLog.Add(LogType.WGProtean, LogImpact.Medium, $"{ToPrettyString(protean):player} released control of {ToPrettyString(host):host} ({why})");
    }

    private void OnReleaseControl(Entity<WGProteanControlledComponent> ent, ref WGProteanReleaseControlActionEvent args)
    {
        args.Handled = true;
        EndControl(ent, "wg-protean-control-released");
    }

    private void OnTakeBack(Entity<WGProteanPassengerComponent> ent, ref WGProteanTakeBackActionEvent args)
    {
        args.Handled = true;
        EndControl(ent.Comp.Host, "wg-protean-control-taken-back");
    }

    /// <summary>A downed host who wakes takes their body back unless they lent it; a body still down stays standing.</summary>
    private void OnControlledState(Entity<WGProteanControlledComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive && !ent.Comp.Consented)
        {
            EndControl(ent, "wg-protean-control-woke");
            return;
        }

        if (args.NewMobState != MobState.Alive)
            _standing.Stand(ent, force: true);
        _speed.RefreshMovementSpeedModifiers(ent);
    }

    /// <summary>A share of what the driven body takes lands on the Protean too.</summary>
    private void OnControlledDamage(Entity<WGProteanControlledComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.DamageDelta is not { } delta
            || !TryComp(ent.Comp.Protean, out WGProteanWearableComponent? wearable))
            return;

        var share = new DamageSpecifier();
        foreach (var (type, amount) in delta.DamageDict)
        {
            if (amount > 0)
                share.DamageDict[type] = amount * wearable.ControlDamageShare;
        }

        if (share.DamageDict.Count > 0)
            _damageable.TryChangeDamage(ent.Comp.Protean, share, origin: args.Origin);
    }

    /// <summary>The Protean's mind stopped visiting the body some other way, such as an admin moving it.</summary>
    private void OnDriverLeft(Entity<WGProteanControlledComponent> ent, ref MindUnvisitedMessage args)
    {
        EndControl(ent);
    }

    /// <summary>The host's player ghosted out of the passenger, which a dead host may do; the Protean keeps walking it.</summary>
    private void OnPassengerLeft(Entity<WGProteanPassengerComponent> ent, ref MindUnvisitedMessage args)
    {
        if (!TryComp(ent.Comp.Host, out WGProteanControlledComponent? controlled) || controlled.Ending
            || controlled.Passenger != ent.Owner)
            return;

        controlled.Passenger = null;
        controlled.HostMind = null;
        QueueDel(ent);
    }

    /// <summary>
    /// Ghosting while driving, or while waiting inside a host who isn't dead, ends control and puts the player back
    /// in their own body first; they can ghost from there. Ghosting from a critical body would otherwise kill the
    /// host, or leave them unable to return.
    /// </summary>
    private void OnControlGhostAttempt(GhostAttemptHandleEvent args)
    {
        if (args.Handled || args.Mind.VisitingEntity is not { } visiting)
            return;

        EntityUid host;
        if (HasComp<WGProteanControlledComponent>(visiting))
            host = visiting;
        else if (TryComp(visiting, out WGProteanPassengerComponent? passenger) && !_mobState.IsDead(passenger.Host))
            host = passenger.Host;
        else
            return;

        EndControl(host, "wg-protean-control-released");
        args.Handled = true;
        args.Result = false;
    }

    /// <summary>A ghost returning to the body the Protean is walking takes it back first, so it has somewhere to land.</summary>
    private void OnControlGhostReturn(GhostReturnToBodyRequest msg, EntitySessionEventArgs args)
    {
        if (_mind.TryGetMind(args.SenderSession, out _, out var mind)
            && mind.OwnedEntity is { } body && HasComp<WGProteanControlledComponent>(body))
            EndControl(body, "wg-protean-control-taken-back");
    }
}
