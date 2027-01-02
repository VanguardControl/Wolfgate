using Content.Server._WG.Remade.Counterplay;
using Content.Server.DoAfter;
using Content.Shared._WG.Cathedral.Relics;
using Content.Shared._WG.Lattice;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Bed.Sleep;
using Content.Shared.DoAfter;
using Content.Shared.Mobs;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Relics;

/// <summary>The Unburnt Shroud: the dead it lies over neither rot nor rise. Laid over somebody asleep, it is worse.</summary>
public sealed partial class WGRelicSystem
{
    private const string Over = "wg-shroud";

    /// <summary>The Drift a sleeper wakes with.</summary>
    private const float Slept = 60f;

    private static readonly EntProtoId Laid = "WGRelicShroudLaid";
    private static readonly TimeSpan Laying = TimeSpan.FromSeconds(3);

    [Dependency] private DoAfterSystem _doAfter = default!;

    private void InitializeShroud()
    {
        SubscribeLocalEvent<WGRelicComponent, WGLayShroudDoAfterEvent>(OnLaid);
        SubscribeLocalEvent<WGShroudedComponent, IsRottingEvent>((Entity<WGShroudedComponent> _, ref IsRottingEvent args) => args.Handled = true);
        SubscribeLocalEvent<WGShroudedComponent, GetVerbsEvent<InteractionVerb>>(OnShroudVerbs);
        SubscribeLocalEvent<WGShroudedComponent, SleepStateChangedEvent>(OnWoke);
        SubscribeLocalEvent<WGShroudedComponent, MobStateChangedEvent>(OnRevived);
        SubscribeLocalEvent<WGShroudedComponent, EntityTerminatingEvent>(OnBodyGone);
    }

    private bool StartLaying(Entity<WGRelicComponent> ent, EntityUid user, EntityUid body)
    {
        if (!CanLay(body))
            return false;

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, Laying, new WGLayShroudDoAfterEvent(), ent, body, ent) { BreakOnMove = true, NeedHand = true });
    }

    private bool CanLay(EntityUid body) => !HasComp<WGShroudedComponent>(body) && (_mobs.IsDead(body) || HasComp<SleepingComponent>(body));

    private void OnLaid(Entity<WGRelicComponent> ent, ref WGLayShroudDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } body || !CanLay(body))
            return;

        args.Handled = true;
        var over = _containers.EnsureContainer<ContainerSlot>(body, Over);
        over.ShowContents = false;
        if (!_containers.Insert(ent.Owner, over))
            return;

        var shrouded = AddComp<WGShroudedComponent>(body);
        shrouded.Laid = SpawnAttachedTo(Laid, Transform(body).Coordinates);
        _transform.SetParent(shrouded.Laid.Value, body);
        if (!HasComp<WGNecrotoxinProtectedComponent>(body))
        {
            shrouded.Kept = true;
            AddComp<WGNecrotoxinProtectedComponent>(body);
        }
    }

    private void OnShroudVerbs(Entity<WGShroudedComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb { Text = Loc.GetString("wg-cathedral-relic-shroud-off"), Act = () => TakeOff(ent, user) });
    }

    /// <summary>A body that goes leaves the shroud behind, unless all that is round it goes too.</summary>
    private void OnBodyGone(Entity<WGShroudedComponent> ent, ref EntityTerminatingEvent args)
    {
        if (Transform(ent).ParentUid is { Valid: true } parent && !TerminatingOrDeleted(parent))
            TakeOff(ent, null);
    }

    /// <summary>It is for the dead. Whoever is brought back from under it gets up without it.</summary>
    private void OnRevived(Entity<WGShroudedComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.OldMobState == MobState.Dead)
            TakeOff(ent, null);
    }

    private void OnWoke(Entity<WGShroudedComponent> ent, ref SleepStateChangedEvent args)
    {
        if (args.FellAsleep || !_mobs.IsAlive(ent))
            return;

        _popup.PopupEntity(Loc.GetString("wg-cathedral-relic-shroud-wakes"), ent, ent);
        _drift.Add(ent, Slept, WGDriftFlavour.Unmooring, Slept);
        TakeOff(ent, null);
    }

    /// <summary>Takes it off somebody, into the hands of whoever did it or onto the floor.</summary>
    private void TakeOff(Entity<WGShroudedComponent> ent, EntityUid? user)
    {
        if (ent.Comp.Laid is { } laid)
            QueueDel(laid);

        if (_containers.TryGetContainer(ent, Over, out var over))
        {
            foreach (var shroud in _containers.EmptyContainer(over, true, Transform(ent).Coordinates))
            {
                if (user is { } taker)
                    _hands.TryPickupAnyHand(taker, shroud);
            }
        }

        if (TerminatingOrDeleted(ent))
            return;

        if (ent.Comp.Kept)
            RemComp<WGNecrotoxinProtectedComponent>(ent);
        RemCompDeferred<WGShroudedComponent>(ent);
    }
}
