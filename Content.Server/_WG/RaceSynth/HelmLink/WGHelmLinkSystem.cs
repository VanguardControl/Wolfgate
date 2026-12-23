using Content.Server._WG.PlayerAsk;
using Content.Server._WG.ShipPa;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Systems;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.RaceHuman.Jobs;
using Content.Shared._WG.RaceSynth.HelmLink;
using Content.Shared._WG.RaceSynth.Software;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Access.Systems;
using Content.Shared.Actions;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Systems;
using Content.Shared.Emp;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StationAi;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceSynth.HelmLink;

/// <summary>Why a Synth came off a helm.</summary>
public enum WGHelmEnd : byte
{
    /// <summary>It came back by itself.</summary>
    Returned,

    /// <summary>The cable was pulled, or the body taken out of its seat.</summary>
    Pulled,

    /// <summary>The helm was hit, lost power or caught an EMP.</summary>
    Thrown,

    /// <summary>The ship no longer takes it.</summary>
    Refused,

    /// <summary>The body went out, or its player left.</summary>
    Lost,
}

/// <summary>
/// Plugs a Synth into a ship's helm. The mind never leaves the body: its eye looks through a viewer on the ship and its
/// clicks reach what the cameras see (as an AI's do), but doors still read the ID card it wears. This file starts and ends
/// a link, .Leave asks the ship's owner, and .Works holds what the ship can do.
/// </summary>
public sealed partial class WGHelmLinkSystem : SharedWGHelmLinkSystem
{
    [Dependency] private AccessReaderSystem _reader = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private SharedEyeSystem _eye = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPoweredLightSystem _lights = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private ShipPaSystem _pa = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WGShipAccessSystem _access = default!;
    [Dependency] private WGSynthReadySystem _ready = default!;

    private static readonly TimeSpan PlugTime = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan UnplugTime = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan PulledStun = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ThrownWait = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan HurtWait = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan Check = TimeSpan.FromSeconds(1);
    private static readonly EntProtoId EyeId = "WGHelmEye";
    private static readonly EntProtoId ActionId = "WGActionHelmUnplug";
    private static readonly SpriteSpecifier PlugIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/plug.svg.192dpi.png"));

    /// <summary>How far from the helm the chair can stand, in tiles.</summary>
    private const float CableLength = 1.6f;

    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSynthMemoryComponent, GetVerbsEvent<InnateVerb>>(OnGetHelmVerbs);
        SubscribeLocalEvent<WGSynthMemoryComponent, WGHelmPlugDoAfterEvent>(OnPlugDoAfter);

        SubscribeLocalEvent<WGHelmLinkComponent, ComponentShutdown>(OnLinkShutdown);
        SubscribeLocalEvent<WGHelmLinkComponent, WGHelmUnplugActionEvent>(OnUnplugAction);
        SubscribeLocalEvent<WGHelmLinkComponent, WGHelmUnplugDoAfterEvent>(OnUnplugDoAfter);
        SubscribeLocalEvent<WGHelmLinkComponent, WGDoAfterStartedEvent>(OnDoAfterStarted);
        SubscribeLocalEvent<WGHelmLinkComponent, UnbuckleAttemptEvent>(OnUnbuckleAttempt);
        SubscribeLocalEvent<WGHelmLinkComponent, UnbuckledEvent>(OnUnbuckled);
        SubscribeLocalEvent<WGHelmLinkComponent, WolfmedBodyHitEvent>(OnBodyHit);
        SubscribeLocalEvent<WGHelmLinkComponent, EmpPulseEvent>(OnBodyEmp);
        SubscribeLocalEvent<WGHelmLinkComponent, EntityPausedEvent>(OnPaused);
        SubscribeLocalEvent<WGHelmLinkComponent, PlayerDetachedEvent>(OnDetached);
        SubscribeLocalEvent<WGHelmLinkComponent, GetVerbsEvent<InteractionVerb>>(OnGetPullVerbs);

        SubscribeLocalEvent<WGLinkedHelmComponent, DamageChangedEvent>(OnHelmDamaged);
        SubscribeLocalEvent<WGLinkedHelmComponent, EmpPulseEvent>(OnHelmEmp);
        SubscribeLocalEvent<WGLinkedHelmComponent, PowerChangedEvent>(OnHelmPower);
        SubscribeLocalEvent<WGLinkedHelmComponent, AnchorStateChangedEvent>(OnHelmAnchor);
        SubscribeLocalEvent<WGLinkedHelmComponent, ComponentShutdown>(OnHelmShutdown);
        SubscribeLocalEvent<WGLinkedHelmComponent, GetVerbsEvent<InteractionVerb>>(OnGetHelmPullVerbs);

        InitializeLeave();
        InitializeWorks();
    }

    /// <summary>Once a second, each link is held to everything it needed to begin.</summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + Check;
        var links = new List<Entity<WGHelmLinkComponent>>();
        var query = EntityQueryEnumerator<WGHelmLinkComponent>();
        while (query.MoveNext(out var uid, out var link))
            links.Add((uid, link));

        foreach (var ent in links)
        {
            if (_ready.IsOut(ent) || !HasComp<ActorComponent>(ent))
                Unplug(ent, WGHelmEnd.Lost);
            else if (!InSeat(ent, ent.Comp.Helm))
                Unplug(ent, WGHelmEnd.Pulled);
            else if (ShipRefusal(ent, ent.Comp.Helm) is { } refusal)
                Unplug(ent, WGHelmEnd.Refused, refusal);
            else
                KeepEyeAboard(ent);
        }
    }

    #region Plugging in

    private void OnGetHelmVerbs(Entity<WGSynthMemoryComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !HasComp<ShuttleConsoleComponent>(args.Target) || HasComp<WGHelmLinkComponent>(ent))
            return;

        var helm = args.Target;
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-helm-verb-plug"),
            Message = Loc.GetString("wg-helm-verb-plug-message"),
            Icon = PlugIcon,
            Act = () => TryStartPlug(ent, helm),
        });
    }

    /// <summary>Begins to plug into a helm, or asks the ship's owner first when they haven't given leave.</summary>
    public bool TryStartPlug(Entity<WGSynthMemoryComponent> synth, EntityUid helm)
    {
        if (!CanPlug(synth, helm))
            return false;

        if (!HasLeave(synth, Transform(helm).GridUid!.Value))
        {
            AskForLeave(synth, Transform(helm).GridUid!.Value);
            return false;
        }

        var args = new DoAfterArgs(EntityManager, synth, PlugTime, new WGHelmPlugDoAfterEvent(), synth, target: helm)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
        };

        return _doAfter.TryStartDoAfter(args);
    }

    /// <summary>Everything but the owner's leave, with a popup for what is missing.</summary>
    private bool CanPlug(Entity<WGSynthMemoryComponent> synth, EntityUid helm)
    {
        if (_ready.Refuses(synth))
            return false;

        if (PlugRefusal(synth, helm) is not { } refusal)
            return true;

        _ready.Tell(synth, refusal);
        return false;
    }

    private LocId? PlugRefusal(Entity<WGSynthMemoryComponent> synth, EntityUid helm)
    {
        if (HasComp<WGHelmLinkComponent>(synth) || HasComp<RelayInputMoverComponent>(synth) || HasComp<StationAiOverlayComponent>(synth))
            return "wg-helm-refuse-busy";

        if (_timing.CurTime < synth.Comp.NextHelm)
            return "wg-helm-refuse-wait";

        if (!InSeat(synth, helm))
            return "wg-helm-refuse-seat";

        return HelmRefusal(synth, helm);
    }

    /// <summary>Whether the body is buckled in close to the helm, on the same ship.</summary>
    private bool InSeat(EntityUid synth, EntityUid helm)
    {
        return !TerminatingOrDeleted(helm)
               && TryComp<BuckleComponent>(synth, out var buckle) && buckle.Buckled
               && Transform(synth).GridUid is { } grid && Transform(helm).GridUid == grid
               && _transform.InRange(Transform(synth).Coordinates, Transform(helm).Coordinates, CableLength);
    }

    /// <summary>Why this helm and ship take nobody now.</summary>
    private LocId? HelmRefusal(EntityUid synth, EntityUid helm)
    {
        if (!Transform(helm).Anchored || !_power.IsPowered(helm))
            return "wg-helm-refuse-power";

        if (Transform(helm).GridUid is not { } ship || !TryComp<WGShipAccessComponent>(ship, out var access))
            return "wg-helm-refuse-station";

        var cores = AllEntityQuery<StationAiCoreComponent, TransformComponent>();
        while (cores.MoveNext(out _, out var xform))
        {
            if (xform.GridUid == ship)
                return "wg-helm-refuse-ai";
        }

        var links = AllEntityQuery<WGHelmLinkComponent, TransformComponent>();
        while (links.MoveNext(out var other, out _, out var xform))
        {
            if (other != synth && xform.GridUid == ship)
                return "wg-helm-refuse-taken";
        }

        if (LockedOut(synth, (ship, access)))
            return "wg-helm-refuse-locked";

        return null;
    }

    /// <summary>The same, with the owner's leave.</summary>
    private LocId? ShipRefusal(EntityUid synth, EntityUid helm)
    {
        if (HelmRefusal(synth, helm) is { } refusal)
            return refusal;

        if (!HasLeave(synth, Transform(helm).GridUid!.Value))
            return "wg-helm-refuse-leave";

        return null;
    }

    private void OnPlugDoAfter(Entity<WGSynthMemoryComponent> ent, ref WGHelmPlugDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } helm || !CanPlug(ent, helm))
            return;

        args.Handled = true;
        if (ShipRefusal(ent, helm) is { } refusal)
            _ready.Tell(ent, refusal);
        else
            Plug(ent, helm);
    }

    /// <summary>Puts a Synth on the ship. The caller has checked that it may.</summary>
    public void Plug(EntityUid synth, EntityUid helm)
    {
        var linked = EnsureComp<WGLinkedHelmComponent>(helm);
        linked.Synth = synth;
        linked.AddedVision = !HasComp<StationAiVisionComponent>(helm);
        if (linked.AddedVision)
            AddComp<StationAiVisionComponent>(helm);

        _ui.CloseUserUis(synth);
        var link = AddComp<WGHelmLinkComponent>(synth);
        link.Helm = helm;
        link.Eye = SpawnAtPosition(EyeId, Transform(helm).Coordinates);
        _actions.AddAction(synth, ref link.Action, ActionId);
        EnsureComp<StationAiOverlayComponent>(synth);
        if (TryComp<EyeComponent>(synth, out var eye))
        {
            link.DrawFov = eye.DrawFov;
            _eye.SetDrawFov(synth, false, eye);
            _eye.SetTarget(synth, link.Eye, eye);
        }

        _mover.SetRelay(synth, link.Eye);
        Dirty(synth, link);

        _popup.PopupEntity(Loc.GetString("wg-helm-plugged", ("synth", Identity.Entity(synth, EntityManager)), ("helm", helm)), synth, Filter.PvsExcept(synth), true);
        Tell(synth, "wg-helm-plugged-self");
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(synth):player} plugged into {ToPrettyString(helm):helm} on {ToPrettyString(Transform(helm).GridUid):ship}");
    }

    #endregion

    #region Coming off

    private void OnUnplugAction(Entity<WGHelmLinkComponent> ent, ref WGHelmUnplugActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, UnplugTime, new WGHelmUnplugDoAfterEvent(), ent)
        {
            NeedHand = false,
            RequireCanInteract = false, // the link itself blocks it
            BreakOnMove = false,
            BreakOnDamage = false,
            MultiplyDelay = false,
        });
    }

    private void OnUnplugDoAfter(Entity<WGHelmLinkComponent> ent, ref WGHelmUnplugDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        Unplug(ent, WGHelmEnd.Returned);
    }

    /// <summary>Ends a link, whatever the reason. Everything it put in place is taken off by the component's shutdown.</summary>
    public void Unplug(Entity<WGHelmLinkComponent> ent, WGHelmEnd end, LocId? refusal = null)
    {
        if (ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent):player} came off {ToPrettyString(ent.Comp.Helm):helm}: {end}");
        RemComp(ent, ent.Comp);
        if (TerminatingOrDeleted(ent))
            return;

        switch (end)
        {
            case WGHelmEnd.Pulled:
                _stun.TryParalyze(ent, PulledStun, true);
                break;
            case WGHelmEnd.Thrown:
                if (TryComp<WGSynthMemoryComponent>(ent, out var memory))
                    memory.NextHelm = _timing.CurTime + ThrownWait;
                break;
        }

        _ready.Tell(ent, refusal ?? $"wg-helm-end-{end.ToString().ToLowerInvariant()}", end == WGHelmEnd.Returned ? PopupType.Small : PopupType.MediumCaution);
    }

    private void OnLinkShutdown(Entity<WGHelmLinkComponent> ent, ref ComponentShutdown args)
    {
        var helm = ent.Comp.Helm;
        if (!TerminatingOrDeleted(helm) && TryComp<WGLinkedHelmComponent>(helm, out var linked) && linked.Synth == ent.Owner)
        {
            if (linked.AddedVision)
                RemComp<StationAiVisionComponent>(helm);

            RemComp(helm, linked);
        }

        if (!TerminatingOrDeleted(ent))
        {
            RemComp<StationAiOverlayComponent>(ent);
            RemComp<RelayInputMoverComponent>(ent);
            if (TryComp<EyeComponent>(ent, out var eye))
            {
                _eye.SetTarget(ent, null, eye);
                _eye.SetDrawFov(ent, ent.Comp.DrawFov, eye);
            }

            _actions.RemoveAction(ent, ent.Comp.Action);
            _ui.CloseUserUis(ent.Owner);
        }

        if (!TerminatingOrDeleted(ent.Comp.Eye))
            QueueDel(ent.Comp.Eye);
    }

    /// <summary>The body does nothing by itself, so no timed action is its own but the one that brings it back.</summary>
    private void OnDoAfterStarted(Entity<WGHelmLinkComponent> ent, ref WGDoAfterStartedEvent args)
    {
        if (args.Job.Args.Event is not WGHelmUnplugDoAfterEvent)
            _doAfter.Cancel(ent, args.Job.Index);
    }

    private void OnUnbuckleAttempt(Entity<WGHelmLinkComponent> ent, ref UnbuckleAttemptEvent args)
    {
        if (args.User == ent.Owner)
            args.Cancelled = true;
    }

    private void OnUnbuckled(Entity<WGHelmLinkComponent> ent, ref UnbuckledEvent args) => Unplug(ent, WGHelmEnd.Pulled);

    private void OnBodyEmp(Entity<WGHelmLinkComponent> ent, ref EmpPulseEvent args) => Unplug(ent, WGHelmEnd.Thrown);

    private void OnPaused(Entity<WGHelmLinkComponent> ent, ref EntityPausedEvent args) => Unplug(ent, WGHelmEnd.Lost);

    private void OnDetached(Entity<WGHelmLinkComponent> ent, ref PlayerDetachedEvent args) => Unplug(ent, WGHelmEnd.Lost);

    /// <summary>The Synth can't see its body, so it is told when that is hit.</summary>
    private void OnBodyHit(Entity<WGHelmLinkComponent> ent, ref WolfmedBodyHitEvent args)
    {
        if (args.Damage <= 0 || _timing.CurTime < ent.Comp.NextHurt)
            return;

        ent.Comp.NextHurt = _timing.CurTime + HurtWait;
        Tell(ent, "wg-helm-body-hurt", PopupType.LargeCaution);
    }

    private void OnHelmDamaged(Entity<WGLinkedHelmComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased)
            Throw(ent);
    }

    private void OnHelmEmp(Entity<WGLinkedHelmComponent> ent, ref EmpPulseEvent args) => Throw(ent);

    private void OnHelmPower(Entity<WGLinkedHelmComponent> ent, ref PowerChangedEvent args)
    {
        if (!args.Powered)
            Throw(ent);
    }

    private void OnHelmAnchor(Entity<WGLinkedHelmComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (!args.Anchored)
            Throw(ent);
    }

    private void OnHelmShutdown(Entity<WGLinkedHelmComponent> ent, ref ComponentShutdown args) => Throw(ent);

    private void Throw(Entity<WGLinkedHelmComponent> helm)
    {
        if (TryComp<WGHelmLinkComponent>(helm.Comp.Synth, out var link) && link.Helm == helm.Owner)
            Unplug((helm.Comp.Synth, link), WGHelmEnd.Thrown);
    }

    private void OnGetPullVerbs(Entity<WGHelmLinkComponent> ent, ref GetVerbsEvent<InteractionVerb> args) => AddPullVerb(ent, args);

    private void OnGetHelmPullVerbs(Entity<WGLinkedHelmComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (TryComp<WGHelmLinkComponent>(ent.Comp.Synth, out var link))
            AddPullVerb((ent.Comp.Synth, link), args);
    }

    private void AddPullVerb(Entity<WGHelmLinkComponent> synth, GetVerbsEvent<InteractionVerb> args)
    {
        var user = args.User;
        if (!args.CanInteract || !args.CanAccess || user == synth.Owner)
            return;

        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-helm-verb-pull"),
            Message = Loc.GetString("wg-helm-verb-pull-message"),
            Icon = PlugIcon,
            Priority = 1,
            Act = () => Pull(synth, user),
        });
    }

    /// <summary>Someone pulls the cable. If that is the ship's owner, their leave goes with it.</summary>
    public void Pull(Entity<WGHelmLinkComponent> synth, EntityUid user)
    {
        if (TerminatingOrDeleted(synth) || synth.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        if (Transform(synth.Comp.Helm).GridUid is { } ship && _access.IsOwner(user, ship))
            TakeLeave(synth, ship);

        _popup.PopupEntity(Loc.GetString("wg-helm-pulled", ("user", Identity.Entity(user, EntityManager)), ("synth", Identity.Entity(synth, EntityManager))),
            synth, PopupType.MediumCaution);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(user):player} pulled the helm cable of {ToPrettyString(synth):target}");
        Unplug(synth, WGHelmEnd.Pulled);
    }

    #endregion

    /// <summary>Brings the view back to the helm when it was left behind, as by a jump, or was lost with a piece of the ship.</summary>
    private void KeepEyeAboard(Entity<WGHelmLinkComponent> ent)
    {
        var helm = Transform(ent.Comp.Helm);
        if (TerminatingOrDeleted(ent.Comp.Eye))
        {
            ent.Comp.Eye = SpawnAtPosition(EyeId, helm.Coordinates);
            _eye.SetTarget(ent, ent.Comp.Eye);
            _mover.SetRelay(ent, ent.Comp.Eye);
            Dirty(ent);
            return;
        }

        var ship = helm.GridUid!.Value;
        var at = _transform.GetMapCoordinates(ent.Comp.Eye);
        var bounds = _transform.GetWorldMatrix(ship).TransformBox(Comp<MapGridComponent>(ship).LocalAABB).Enlarged(3f);
        if (at.MapId != helm.MapID || !bounds.Contains(at.Position))
            _transform.SetCoordinates(ent.Comp.Eye, helm.Coordinates);
    }

    /// <summary>A line for the Synth at its cursor, as it isn't looking at its own body.</summary>
    private void Tell(EntityUid synth, LocId text, PopupType type = PopupType.Small)
    {
        _popup.PopupCursor(Loc.GetString(text), synth, type);
    }
}
