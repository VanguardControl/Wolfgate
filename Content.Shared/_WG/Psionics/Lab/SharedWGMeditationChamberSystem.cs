using Content.Shared.ActionBlocker;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Hands;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Events;
using Content.Shared.Popups;
using Content.Shared.Pulling.Events;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Physics.Events;
using Robust.Shared.Timing;

namespace Content.Shared._WG.Psionics.Lab;

/// <summary>
/// The isolation chamber's bed and canopy, predicted. The strap says who is in the bed and <c>Closed</c> says whether the
/// canopy is down; everything else reads those two. The canopy is moved by hand, so it never needs power.
/// </summary>
public abstract partial class SharedWGMeditationChamberSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] protected SharedAppearanceSystem Appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] protected SharedPopupSystem Popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] protected IGameTiming Timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMeditationChamberComponent, InteractHandEvent>(OnHand, before: [typeof(SharedBuckleSystem)]);
        SubscribeLocalEvent<WGMeditationChamberComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<WGMeditationChamberComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<WGMeditationChamberComponent, StrapAttemptEvent>(OnStrapAttempt);
        SubscribeLocalEvent<WGMeditationChamberComponent, UnstrapAttemptEvent>(OnUnstrapAttempt);
        SubscribeLocalEvent<WGMeditationChamberComponent, StrappedEvent>(OnStrapped);
        SubscribeLocalEvent<WGMeditationChamberComponent, UnstrappedEvent>(OnUnstrapped);

        SubscribeLocalEvent<WGChamberOccupantComponent, MoveInputEvent>(OnMove);
        SubscribeLocalEvent<WGChamberOccupantComponent, InteractionAttemptEvent>(OnInteract);
        SubscribeLocalEvent<WGChamberOccupantComponent, GettingInteractedWithAttemptEvent>(OnInteractedWith);
        SubscribeLocalEvent<WGChamberOccupantComponent, GettingAttackedAttemptEvent>(OnAttacked);
        SubscribeLocalEvent<WGChamberOccupantComponent, BeforeDamageChangedEvent>(OnDamage);
        SubscribeLocalEvent<WGChamberOccupantComponent, PreventCollideEvent>(OnCollide);
        SubscribeLocalEvent<WGChamberOccupantComponent, AttackAttemptEvent>(OnCancellable);
        SubscribeLocalEvent<WGChamberOccupantComponent, PickupAttemptEvent>(OnCancellable);
        SubscribeLocalEvent<WGChamberOccupantComponent, DropAttemptEvent>(OnCancellable);
        SubscribeLocalEvent<WGChamberOccupantComponent, ThrowAttemptEvent>(OnCancellable);
        SubscribeLocalEvent<WGChamberOccupantComponent, StartPullAttemptEvent>(OnCancellable);
        SubscribeLocalEvent<WGChamberOccupantComponent, ShotAttemptedEvent>(OnShoot);
    }

    /// <summary>Whoever is buckled into the bed, canopy up or down.</summary>
    public EntityUid? Occupant(EntityUid chamber)
    {
        if (!TryComp<StrapComponent>(chamber, out var strap))
            return null;

        foreach (var body in strap.BuckledEntities)
            return body;
        return null;
    }

    /// <summary>The chamber this body is sealed in: buckled into its bed with the canopy down.</summary>
    public Entity<WGMeditationChamberComponent>? SealedIn(EntityUid body)
    {
        return TryComp<BuckleComponent>(body, out var buckle) && buckle.BuckledTo is { } bed
            && TryComp<WGMeditationChamberComponent>(bed, out var chamber) && chamber.Closed
            ? (bed, chamber)
            : null;
    }

    /// <summary>
    /// Moves the canopy. It won't come down on somebody who is being worked on. Opening always works and leaves the
    /// straps alone.
    /// </summary>
    public bool SetCanopy(Entity<WGMeditationChamberComponent> ent, bool closed, EntityUid? user)
    {
        if (ent.Comp.Closed == closed)
            return true;

        if (Timing.CurTime < ent.Comp.Next)
            return false;

        if (closed && HandsOn(ent))
        {
            if (user is { } hasty)
                Popup.PopupClient(Loc.GetString("wg-esper-chamber-hands"), ent, hasty);
            return false;
        }

        ent.Comp.Next = Timing.CurTime + ent.Comp.Delay;
        ent.Comp.Closed = closed;
        Dirty(ent);
        _audio.PlayPredicted(closed ? ent.Comp.CloseSound : ent.Comp.OpenSound, ent, user);
        Changed(ent, user);
        return true;
    }

    /// <summary>Whether anybody else is in the middle of something on whoever is in the bed.</summary>
    public bool HandsOn(EntityUid chamber)
    {
        if (Occupant(chamber) is not { } patient)
            return false;

        var busy = EntityQueryEnumerator<ActiveDoAfterComponent, DoAfterComponent>();
        while (busy.MoveNext(out var uid, out _, out var work))
        {
            if (uid == patient)
                continue;

            foreach (var doing in work.DoAfters.Values)
            {
                if (!doing.Cancelled && !doing.Completed && doing.Args.Target == patient)
                    return true;
            }
        }

        return false;
    }

    /// <summary>Marks a body as sealed in. The server's half decides who and when.</summary>
    protected void Seal(EntityUid chamber, EntityUid body)
    {
        var mark = EnsureComp<WGChamberOccupantComponent>(body);
        mark.Chamber = chamber;
        Dirty(body, mark);
    }

    private void Changed(Entity<WGMeditationChamberComponent> ent, EntityUid? user)
    {
        Appearance.SetData(ent, WGChamberVisuals.Closed, ent.Comp.Closed);
        var ev = new WGChamberChangedEvent(user);
        RaiseLocalEvent(ent, ref ev);
    }

    private void OnHand(Entity<WGMeditationChamberComponent> ent, ref InteractHandEvent args)
    {
        // With the canopy up a click is for the straps, as on any bed.
        if (args.Handled || !ent.Comp.Closed)
            return;

        SetCanopy(ent, false, args.User);
        args.Handled = true;
    }

    private void OnActivate(Entity<WGMeditationChamberComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        SetCanopy(ent, !ent.Comp.Closed, args.User);
        args.Handled = true;
    }

    private void OnVerbs(Entity<WGMeditationChamberComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString(ent.Comp.Closed ? "wg-esper-chamber-verb-open" : "wg-esper-chamber-verb-close"),
            Act = () => SetCanopy(ent, !ent.Comp.Closed, user),
            Priority = 2,
        });
    }

    private void OnStrapAttempt(Entity<WGMeditationChamberComponent> ent, ref StrapAttemptEvent args)
    {
        if (!ent.Comp.Closed)
            return;

        args.Cancelled = true;
        if (args.Popup && args.User is { } user)
            Popup.PopupClient(Loc.GetString("wg-esper-chamber-shut"), ent, user);
    }

    /// <summary>The straps hold until the canopy is up. Trying to undo them lifts it, for whoever is trying.</summary>
    private void OnUnstrapAttempt(Entity<WGMeditationChamberComponent> ent, ref UnstrapAttemptEvent args)
    {
        if (!ent.Comp.Closed)
            return;

        args.Cancelled = true;
        // Without a popup this is only a question, such as whether the body can be pulled.
        if (args.Popup && args.User is { } user && SetCanopy(ent, false, user))
            Popup.PopupClient(Loc.GetString("wg-esper-chamber-lifts"), ent, user);
    }

    private void OnStrapped(Entity<WGMeditationChamberComponent> ent, ref StrappedEvent args)
    {
        ent.Comp.Next = Timing.CurTime + ent.Comp.Delay;
        Changed(ent, null);
    }

    private void OnUnstrapped(Entity<WGMeditationChamberComponent> ent, ref UnstrappedEvent args)
    {
        if (!TerminatingOrDeleted(ent))
            Changed(ent, null);
    }

    /// <summary>Pushing against the canopy opens it, cuffed or not, so nobody awake is ever shut in.</summary>
    private void OnMove(Entity<WGChamberOccupantComponent> ent, ref MoveInputEvent args)
    {
        if (!args.HasDirectionalMovement || !_blocker.CanConsciouslyPerformAction(ent)
            || !TryComp<WGMeditationChamberComponent>(ent.Comp.Chamber, out var chamber))
            return;

        SetCanopy((ent.Comp.Chamber, chamber), false, ent);
    }

    private void OnInteract(Entity<WGChamberOccupantComponent> ent, ref InteractionAttemptEvent args)
    {
        if (args.Target is { } target && target != ent.Owner && target != ent.Comp.Chamber
            && !_transform.ContainsEntity(ent, target))
            args.Cancelled = true;
    }

    private void OnInteractedWith(Entity<WGChamberOccupantComponent> ent, ref GettingInteractedWithAttemptEvent args)
    {
        if (args.Uid != ent.Owner)
            args.Cancelled = true;
    }

    private void OnAttacked(Entity<WGChamberOccupantComponent> ent, ref GettingAttackedAttemptEvent args)
    {
        if (args.Attacker != ent.Owner)
            args.Cancelled = true;
    }

    /// <summary>What somebody outside does to the occupant stops at the shell. Their own wounds and medicine go on.</summary>
    private void OnDamage(Entity<WGChamberOccupantComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (args.Origin is { } origin && origin != ent.Owner && args.Damage.AnyPositive())
            args.Cancelled = true;
    }

    private void OnCollide(Entity<WGChamberOccupantComponent> ent, ref PreventCollideEvent args)
    {
        args.Cancelled = true;
    }

    private void OnShoot(Entity<WGChamberOccupantComponent> ent, ref ShotAttemptedEvent args)
    {
        args.Cancel();
    }

    private void OnCancellable(EntityUid uid, WGChamberOccupantComponent comp, CancellableEntityEventArgs args)
    {
        args.Cancel();
    }
}
