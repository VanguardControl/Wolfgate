using Content.Shared._WG.PlayerAsk;
using Content.Shared.ActionBlocker;
using Content.Shared.Alert;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.PlayerAsk;

/// <summary>Asks a player something through an alert they click to agree, with a time limit.</summary>
public sealed partial class WGPlayerAskSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>How long someone whose question ran out waits before asking the same player again.</summary>
    private static readonly TimeSpan AskAgain = TimeSpan.FromSeconds(10);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAskedComponent, WGAskAlertEvent>(OnAlertClicked);
    }

    /// <summary>
    /// Shows the question. Its alert needs <see cref="WGAskAlertEvent"/> as its click event, and a yes comes back as
    /// <see cref="WGAskAcceptedEvent"/> on the asker. Fails while the player has the same question from someone, unless
    /// <paramref name="replace"/> is set.
    /// </summary>
    public bool TryAsk(EntityUid asker, EntityUid asked, ProtoId<AlertPrototype> alert, TimeSpan time, bool replace = false)
    {
        var now = _timing.CurTime;
        var comp = EnsureComp<WGAskedComponent>(asked);
        if (!replace && comp.Asks.TryGetValue(alert, out var ask)
            && (now < ask.Until || ask.Asker == asker && now < ask.Until + AskAgain))
            return false;

        comp.Asks[alert] = new WGPlayerAsk(asker, now + time);
        _alerts.ShowAlert(asked, alert, cooldown: (now, now + time), autoRemove: true);
        return true;
    }

    /// <summary>Answers yes to a question, as a click on its alert does.</summary>
    public bool TryAccept(Entity<WGAskedComponent?> asked, ProtoId<AlertPrototype> alert)
    {
        if (!Resolve(asked, ref asked.Comp, false) || !asked.Comp.Asks.TryGetValue(alert, out var ask)
            || !_blocker.CanConsciouslyPerformAction(asked))
            return false;

        if (_timing.CurTime >= ask.Until || TerminatingOrDeleted(ask.Asker))
            return false;

        asked.Comp.Asks.Remove(alert);
        _alerts.ClearAlert(asked, alert);

        var ev = new WGAskAcceptedEvent(asked, alert);
        RaiseLocalEvent(ask.Asker, ref ev);
        return true;
    }

    private void OnAlertClicked(Entity<WGAskedComponent> ent, ref WGAskAlertEvent args)
    {
        if (!args.Handled)
            args.Handled = TryAccept(ent.AsNullable(), args.AlertId);
    }
}
