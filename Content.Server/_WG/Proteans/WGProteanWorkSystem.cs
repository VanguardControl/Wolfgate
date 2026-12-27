using Content.Server.Chat.Managers;
using Content.Shared._WG.Proteans;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.GameTicking;
using Robust.Shared.Containers;

namespace Content.Server._WG.Proteans;

/// <summary>
/// Gives a Protean the actions of <see cref="WGProteanWorkComponent"/>, once, so they are the same worn and unworn, and says
/// which body it works from. Each ability is a system of its own: <see cref="WGProteanPlugSystem"/>,
/// <see cref="WGProteanFeelSystem"/>, <see cref="WGProteanChewSystem"/> and <see cref="WGProteanFoldSystem"/>.
/// </summary>
public sealed partial class WGProteanWorkSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private WGProteanSeatSystem _seats = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanWorkComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGProteanWorkComponent, WGProteanDrivingEvent>(OnDriving);
        SubscribeLocalEvent<WGProteanWorkComponent, PlayerSpawnCompleteEvent>(OnSpawned);
    }

    private void OnMapInit(Entity<WGProteanWorkComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.ActionEntities.Count > 0)
            return;

        foreach (var proto in ent.Comp.Actions)
        {
            EntityUid? action = null;
            if (_actions.AddAction(ent, ref action, proto) && action is { } added)
                ent.Comp.ActionEntities.Add(added);
        }
    }

    /// <summary>Puts <see cref="WGProteanWorkComponent.DriverActions"/> on the body it drives. Letting go takes them off again.</summary>
    private void OnDriving(Entity<WGProteanWorkComponent> ent, ref WGProteanDrivingEvent args)
    {
        if (!TryComp(args.Host, out WGProteanControlledComponent? driven))
            return;

        foreach (var proto in ent.Comp.DriverActions)
        {
            EntityUid? action = null;
            if (!_actions.AddAction(args.Host, ref action, out var data, proto) || action is not { } added)
                continue;

            // A downed body's hands don't work, but it is the Protean that does this.
            data.CheckConsciousness = false;
            Dirty(added, data);
            driven.DriverActions.Add(added);
        }
    }

    /// <summary>The one line a player starts with.</summary>
    private void OnSpawned(Entity<WGProteanWorkComponent> ent, ref PlayerSpawnCompleteEvent args)
    {
        _chat.DispatchServerMessage(args.Player, Loc.GetString("wg-protean-first-spawn"), suppressLog: true);
    }

    /// <summary>
    /// The body a Protean works from: its host's while worn, otherwise its own. Null in its seed, in another shape or
    /// inside something.
    /// </summary>
    public EntityUid? Body(EntityUid protean)
    {
        if (TryComp(protean, out WGProteanWornComponent? worn))
            return TerminatingOrDeleted(worn.Host) ? null : worn.Host;

        return Paused(protean)
               || HasComp<WGProteanDormantComponent>(protean)
               || HasComp<WGProteanMimicComponent>(protean)
               || _container.IsEntityInContainer(protean)
            ? null
            : protean;
    }

    /// <summary>
    /// <see cref="Body"/>, telling the Protean when it has none or is held still. On a host it is the Protean that works,
    /// so a host who is down or cuffed doesn't stop it.
    /// </summary>
    public bool TryBody(EntityUid protean, out EntityUid body)
    {
        body = default;
        if (Body(protean) is not { } from)
        {
            _seats.Tell(protean, Loc.GetString("wg-protean-own-shape"));
            return false;
        }

        if (from == protean && !_blocker.CanInteract(protean, null))
        {
            _seats.Tell(protean, Loc.GetString("wg-protean-work-held"));
            return false;
        }

        body = from;
        return true;
    }

    /// <summary>The Protean driving this host and its work, for an action used from the host's body.</summary>
    public Entity<WGProteanWorkComponent>? Driver(Entity<WGProteanControlledComponent> host)
    {
        return TryComp(host.Comp.Protean, out WGProteanWorkComponent? work) ? (host.Comp.Protean, work) : null;
    }
}
