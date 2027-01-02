using Content.Shared._WG.Cathedral.Steeple;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Temperature;
using Content.Shared.Verbs;

namespace Content.Server._WG.Cathedral.Steeple;

/// <summary>What a hand on a candle does: it is put out ahead of the Chandler or lit behind them, and they have to see to it.</summary>
public sealed partial class WGChandlerSystem
{
    private static readonly TimeSpan HandTakes = TimeSpan.FromSeconds(2);

    [Dependency] private SharedDoAfterSystem _doAfters = default!;

    private void InitializeCandles()
    {
        SubscribeLocalEvent<WGSteepleCandleComponent, InteractHandEvent>(OnHand);
        SubscribeLocalEvent<WGSteepleCandleComponent, InteractUsingEvent>(OnUsing);
        SubscribeLocalEvent<WGSteepleCandleComponent, GetVerbsEvent<InteractionVerb>>(OnVerbs);
        SubscribeLocalEvent<WGSteepleCandleComponent, WGSteepleCandleDoAfterEvent>(OnDone);
        SubscribeLocalEvent<WGSteepleCandleComponent, ExaminedEvent>(OnExamined);
    }

    private void OnHand(Entity<WGSteepleCandleComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !ent.Comp.Lit)
            return;

        args.Handled = true;
        Touch(ent, args.User, null);
    }

    private void OnUsing(Entity<WGSteepleCandleComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Lit || !Hot(args.Used))
            return;

        args.Handled = true;
        Touch(ent, args.User, args.Used);
    }

    private void OnVerbs(Entity<WGSteepleCandleComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Hands == null || !ent.Comp.Lit && (args.Using is not { } held || !Hot(held)))
            return;

        var (user, used) = (args.User, args.Using);
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString(ent.Comp.Lit ? "wg-cathedral-candle-verb-out" : "wg-cathedral-candle-verb-light"),
            Act = () => Touch(ent, user, used),
        });
    }

    private bool Hot(EntityUid used)
    {
        var hot = new IsHotEvent();
        RaiseLocalEvent(used, hot);
        return hot.IsHot;
    }

    private void Touch(Entity<WGSteepleCandleComponent> ent, EntityUid user, EntityUid? used)
    {
        if (_world.IsChoir(user))
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-candle-choir"), ent, user);
            return;
        }

        _doAfters.TryStartDoAfter(new DoAfterArgs(EntityManager, user, HandTakes, new WGSteepleCandleDoAfterEvent(), ent, ent, used)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void OnDone(Entity<WGSteepleCandleComponent> ent, ref WGSteepleCandleDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !ent.Comp.Lit && (args.Used is not { } used || !Hot(used)) || !TryGet(out _, out var steeple)
            || ent.Comp.Number < 1 || ent.Comp.Number > steeple.Places.Count)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString(ent.Comp.Lit ? "wg-cathedral-candle-out" : "wg-cathedral-candle-lit", ("user", Identity.Entity(args.User, EntityManager))), ent);
        Change(steeple, ent.Comp.Number, !ent.Comp.Lit);
    }

    private void OnExamined(Entity<WGSteepleCandleComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange && ent.Comp.Number > 0)
            args.PushMarkup(Loc.GetString("wg-cathedral-candle-number", ("number", ent.Comp.Number)));
    }

    /// <summary>A candle is lit or put out by somebody who isn't the Chandler. One that is wrong now has to be put right.</summary>
    public void Change(WGSteepleComponent steeple, int number, bool lit)
    {
        Set(steeple, number, lit);
        steeple.Wrong.Remove(number);
        if (lit != number <= steeple.Burning)
            steeple.Wrong.Add(number);
        if (steeple.Wrong.Count == 0)
            steeple.Rights = null;
    }

    /// <summary>The Chandler goes to the first that is wrong, and after a while it is right again.</summary>
    private void PutRight(WGSteepleComponent steeple, TimeSpan now)
    {
        if (steeple.Wrong.Count == 0 || steeple.Back != null)
        {
            steeple.Rights = null;
            return;
        }

        if (steeple.Rights is not { } rights)
        {
            steeple.Rights = now + WGSteepleClock.Fetch;
            return;
        }

        // A player who has the pole does it by hand.
        if (now < rights || Working(steeple) is { } keeper && Has(keeper))
            return;

        var number = steeple.Wrong[0];
        SetRight(steeple, number);
        steeple.Rights = null;
        if (Working(steeple) is { } chandler && Transform(chandler).ParentUid == steeple.Places[number - 1].At.EntityId)
            _table.Say(chandler, Loc.GetString(number <= steeple.Burning ? "wg-cathedral-chandler-not-yet" : "wg-cathedral-chandler-done"));
    }

    /// <summary>Every candle, or one, as the order of it has it.</summary>
    private void SetRight(WGSteepleComponent steeple)
    {
        for (var number = 1; number <= steeple.Places.Count; number++)
        {
            SetRight(steeple, number);
        }
    }

    private void SetRight(WGSteepleComponent steeple, int number)
    {
        steeple.Wrong.Remove(number);
        Set(steeple, number, number <= steeple.Burning);
    }

    private void Set(WGSteepleComponent steeple, int number, bool lit)
    {
        var place = steeple.Places[number - 1];
        if (place.IsLit == lit && place.Uid is { } there && !TerminatingOrDeleted(there) || !place.At.IsValid(EntityManager))
            return;

        QueueDel(place.Uid);
        var uid = SpawnAttachedTo(lit ? place.Lit : place.Out, place.At);
        Comp<WGSteepleCandleComponent>(uid).Number = number;
        (place.Uid, place.IsLit) = (uid, lit);
    }
}
