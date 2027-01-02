using System.Linq;
using Content.Server.EUI;
using Content.Shared._WG.Psionics;
using Content.Shared.Eui;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics;

/// <summary>
/// Asks somebody whether an Esper may do a thing to them. They get one question at a time, no answer is a no, and an Esper
/// who was turned down has to leave it a while.
/// </summary>
public sealed partial class WGPsionicAskSystem : EntitySystem
{
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan AskAgainAfter = TimeSpan.FromMinutes(2);

    private readonly Dictionary<EntityUid, WGPsionicAskEui> _open = new();
    private readonly Dictionary<(EntityUid Psion, EntityUid Target), TimeSpan> _refused = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            foreach (var eui in _open.Values.ToArray())
                eui.Withdraw();
            _open.Clear();
            _refused.Clear();
        });
    }

    /// <summary>Whether somebody could be asked by this psion now: a player at the other end, with no question open.</summary>
    public bool CanAsk(EntityUid psion, EntityUid target)
    {
        return HasComp<ActorComponent>(target)
            && !_open.ContainsKey(target)
            && !(_refused.TryGetValue((psion, target), out var again) && _timing.CurTime < again);
    }

    /// <summary>Puts a question to somebody and hands their answer back, once. False if they can't be asked now.</summary>
    /// <param name="topic">Which question: the middle of its Fluent keys, <c>wg-psionics-ask-{topic}-text</c> and the rest.</param>
    public bool Ask(EntityUid psion, EntityUid target, string topic, Action<bool> answer)
    {
        if (!CanAsk(psion, target) || !TryComp<ActorComponent>(target, out var actor))
            return false;

        var eui = new WGPsionicAskEui(topic, Identity.Name(psion, EntityManager, target), _timing.CurTime + Patience, yes =>
        {
            _open.Remove(target);
            if (!yes)
                _refused[(psion, target)] = _timing.CurTime + AskAgainAfter;

            answer(yes && !TerminatingOrDeleted(psion) && !TerminatingOrDeleted(target));
        });
        _open[target] = eui;
        _eui.OpenEui(eui, actor.PlayerSession);
        return true;
    }

    /// <summary>Answers the question somebody has open, as they would have.</summary>
    public bool Answer(EntityUid target, bool yes)
    {
        if (!_open.TryGetValue(target, out var eui))
            return false;

        eui.Answer(yes);
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_open.Count == 0)
            return;

        var now = _timing.CurTime;
        foreach (var (target, eui) in _open.ToArray())
        {
            if (now >= eui.Until || TerminatingOrDeleted(target))
                eui.Answer(false);
        }
    }
}

/// <summary>One question on somebody's screen. Closing the window is a no.</summary>
public sealed class WGPsionicAskEui(string topic, string name, TimeSpan until, Action<bool> answer) : BaseEui
{
    private bool _answered;

    /// <summary>When it stops waiting.</summary>
    public readonly TimeSpan Until = until;

    public override void Opened()
    {
        base.Opened();
        StateDirty();
    }

    public override EuiStateBase GetNewState() => new WGPsionicAskEuiState(topic, name);

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        Answer(msg is WGPsionicAskAnswerMessage { Accepted: true });
    }

    public override void Closed()
    {
        base.Closed();
        Settle(false);
    }

    /// <summary>Takes an answer and closes the window.</summary>
    public void Answer(bool accepted)
    {
        Settle(accepted);
        CloseOnce();
    }

    /// <summary>Closes it when the question no longer stands. That is no answer.</summary>
    public void Withdraw()
    {
        _answered = true;
        CloseOnce();
    }

    private void Settle(bool accepted)
    {
        if (_answered)
            return;

        _answered = true;
        answer(accepted);
    }

    private void CloseOnce()
    {
        if (!IsShutDown)
            Close();
    }
}
