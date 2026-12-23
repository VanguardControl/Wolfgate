using Content.Server.Carrying;
using Content.Shared._WG.CharacterSize;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Polymorph;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Physics.Components;

namespace Content.Server._WG.CharacterSize;

/// <summary>A short-lived invitation from the carrier to one specific rider.</summary>
[RegisterComponent]
public sealed partial class WGRideOfferComponent : Component
{
    /// <summary>The invited character.</summary>
    public EntityUid Rider;

    /// <summary>Latest time the invitation can be accepted.</summary>
    public TimeSpan Expires;
}

public sealed partial class CharacterSizeSystem
{
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private ActionBlockerSystem _actions = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>How much taller and heavier than its rider a carrier has to be.</summary>
    private const float HeightRatio = 1.25f;
    private const float MassRatio = 1.5f;

    private void InitializeRides()
    {
        SubscribeLocalEvent<HumanoidAppearanceComponent, GetVerbsEvent<AlternativeVerb>>(OnRideVerbs);
        SubscribeLocalEvent<WGShoulderRideComponent, StrapAttemptEvent>(OnRideStrap);
        SubscribeLocalEvent<WGShoulderRideComponent, UnstrappedEvent>(OnRideEnded);
        SubscribeLocalEvent<WGShoulderRideComponent, BuckleAttemptEvent>(OnCarrierBuckle);
        SubscribeLocalEvent<WGShoulderRideComponent, ContainerGettingInsertedAttemptEvent>(OnCarrierInsertAttempt);
        SubscribeLocalEvent<WGShoulderRideComponent, EntGotInsertedIntoContainerMessage>(OnCarrierInserted);
        SubscribeLocalEvent<WGShoulderRideComponent, PolymorphedEvent>(OnCarrierPolymorphed);
    }

    private void OnRideVerbs(EntityUid target, HumanoidAppearanceComponent component, GetVerbsEvent<AlternativeVerb> args)
    {
        var user = args.User;
        if (TryComp<WGShoulderRideComponent>(target, out var ride) && (user == target || user == ride.Rider))
        {
            Add("wg-size-ride-end", () => EndRide(target, ride));
            return;
        }

        if (TryComp<WGShoulderRideComponent>(user, out var carrying) && carrying.Rider == target)
        {
            Add("wg-size-ride-end", () => EndRide(user, carrying));
            return;
        }

        if (TryComp<WGRideOfferComponent>(target, out var offer) && (user == target || user == offer.Rider))
        {
            Add("wg-size-ride-cancel", () => Withdraw(target, offer));
            if (user == offer.Rider && offer.Expires > _timing.CurTime && CanRide(target, user))
                Add("wg-size-ride-accept", () => Accept(target, user, offer));
        }

        if (user != target && args.CanInteract && args.CanAccess && !HasComp<WGRideOfferComponent>(user) && CanRide(user, target))
            Add("wg-size-ride-offer", () => Offer(user, target));

        void Add(string key, Action act) => args.Verbs.Add(new AlternativeVerb { Text = Loc.GetString(key), Act = act });
    }

    private bool Ready(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && HasComp<HumanoidAppearanceComponent>(uid)
            && _mobs.IsAlive(uid) && !_standing.IsDown(uid) && !HasComp<KnockedDownComponent>(uid)
            && !HasComp<CarryingComponent>(uid) && !HasComp<BeingCarriedComponent>(uid);
    }

    /// <summary>
    /// Use actual body mass so the same slider settings can differ between species. The rider can ask for other ratios
    /// or refuse the carrier through <see cref="WGRideSupportEvent"/>.
    /// </summary>
    private bool CanSupport(EntityUid carrier, EntityUid rider)
    {
        var ev = new WGRideSupportEvent(carrier, HeightRatio, MassRatio);
        RaiseLocalEvent(rider, ref ev);
        return !ev.Refused
            && _shape.Metrics(carrier).Height >= ev.Height * _shape.Metrics(rider).Height
            && TryComp<PhysicsComponent>(carrier, out var body) && TryComp<PhysicsComponent>(rider, out var passenger)
            && body.FixturesMass >= ev.Mass * passenger.FixturesMass;
    }

    /// <summary>Whether a ride could start now. Neither may carry, sit, ride or be ridden already.</summary>
    public bool CanRide(EntityUid carrier, EntityUid rider)
    {
        return carrier != rider && _cfg.GetCVar(CharacterSizeCVars.Handling)
            && Ready(carrier) && Ready(rider) && HasComp<BuckleComponent>(rider)
            && !_buckle.IsBuckled(carrier) && !_buckle.IsBuckled(rider)
            && !HasComp<StrapComponent>(carrier) && !HasComp<StrapComponent>(rider)
            && CanSupport(carrier, rider)
            && _actions.CanInteract(carrier, rider) && _actions.CanInteract(rider, carrier)
            && _interaction.InRangeUnobstructed(carrier, rider, 1.5f);
    }

    private void Offer(EntityUid carrier, EntityUid rider)
    {
        if (HasComp<WGRideOfferComponent>(carrier) || !CanRide(carrier, rider))
            return;

        var offer = AddComp<WGRideOfferComponent>(carrier);
        offer.Rider = rider;
        offer.Expires = _timing.CurTime + TimeSpan.FromSeconds(15);
        _popup.PopupEntity(Loc.GetString("wg-size-ride-invite", ("carrier", Identity.Entity(carrier, EntityManager))), carrier, rider);
        _popup.PopupEntity(Loc.GetString("wg-size-ride-sent"), rider, carrier);
    }

    private void Withdraw(EntityUid carrier, WGRideOfferComponent offer)
    {
        if (TryComp<WGRideOfferComponent>(carrier, out var current) && current == offer)
            RemComp<WGRideOfferComponent>(carrier);
    }

    private void Accept(EntityUid carrier, EntityUid rider, WGRideOfferComponent offer)
    {
        if (!TryComp<WGRideOfferComponent>(carrier, out var current) || current != offer
            || offer.Rider != rider || offer.Expires <= _timing.CurTime)
            return;

        TryStartRide(carrier, rider);
    }

    /// <summary>Seats a rider on a carrier. Both have to have agreed to it.</summary>
    public bool TryStartRide(EntityUid carrier, EntityUid rider)
    {
        if (!CanRide(carrier, rider))
            return false;

        RemComp<WGRideOfferComponent>(carrier);
        RemComp<WGRideOfferComponent>(rider);
        var ride = AddComp<WGShoulderRideComponent>(carrier);
        ride.Rider = rider;
        if (!_buckle.StartRide(carrier, rider))
        {
            RemComp<WGShoulderRideComponent>(carrier);
            return false;
        }

        _movement.RefreshMovementSpeedModifiers(carrier);
        return true;
    }

    private void OnRideStrap(Entity<WGShoulderRideComponent> ent, ref StrapAttemptEvent args)
    {
        if (args.Buckle.Owner != ent.Comp.Rider || args.User != ent.Comp.Rider)
            args.Cancelled = true;
    }

    private void OnCarrierBuckle(Entity<WGShoulderRideComponent> ent, ref BuckleAttemptEvent args)
    {
        args.Cancelled = true;
    }

    /// <summary>Nobody is smuggled into a locker, a pod or a mech on someone's shoulders.</summary>
    private void OnCarrierInsertAttempt(Entity<WGShoulderRideComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnCarrierInserted(Entity<WGShoulderRideComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        EndRide(ent, ent.Comp);
    }

    /// <summary>The old body goes to a paused map, so the rider gets off beside the new one.</summary>
    private void OnCarrierPolymorphed(Entity<WGShoulderRideComponent> ent, ref PolymorphedEvent args)
    {
        var rider = ent.Comp.Rider;
        EndRide(ent, ent.Comp);
        if (!TerminatingOrDeleted(rider) && !TerminatingOrDeleted(args.NewEntity))
            _transform.PlaceNextTo(rider, args.NewEntity);
    }

    private void EndRide(EntityUid carrier, WGShoulderRideComponent ride)
    {
        if (!TryComp<WGShoulderRideComponent>(carrier, out var current) || current != ride)
            return;

        if (TryComp<BuckleComponent>(ride.Rider, out var buckle) && buckle.BuckledTo == carrier)
            _buckle.Unbuckle((ride.Rider, buckle), null);
        else
            ClearRide(carrier);
    }

    private void OnRideEnded(Entity<WGShoulderRideComponent> ent, ref UnstrappedEvent args)
    {
        ClearRide(ent);
    }

    private void ClearRide(EntityUid ent)
    {
        if (TerminatingOrDeleted(ent))
            return;

        RemCompDeferred<StrapComponent>(ent);
        RemComp<WGShoulderRideComponent>(ent);
        _movement.RefreshMovementSpeedModifiers(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateAppetite();
        var offers = EntityQueryEnumerator<WGRideOfferComponent>();
        while (offers.MoveNext(out var uid, out var offer))
        {
            if (offer.Expires <= _timing.CurTime || TerminatingOrDeleted(offer.Rider))
                RemCompDeferred<WGRideOfferComponent>(uid);
        }

        var rides = EntityQueryEnumerator<WGShoulderRideComponent>();
        while (rides.MoveNext(out var uid, out var ride))
        {
            if (Ready(uid) && Ready(ride.Rider) && _cfg.GetCVar(CharacterSizeCVars.Handling)
                && CanSupport(uid, ride.Rider))
                continue;

            var rider = ride.Rider;
            var fell = Fell(uid) || Fell(rider);
            EndRide(uid, ride);
            if (!fell || TerminatingOrDeleted(rider))
                continue;

            var ev = new WGRideFellEvent(uid);
            RaiseLocalEvent(rider, ref ev);
        }
    }

    private bool Fell(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid)
            && (!_mobs.IsAlive(uid) || _standing.IsDown(uid) || HasComp<KnockedDownComponent>(uid));
    }
}
