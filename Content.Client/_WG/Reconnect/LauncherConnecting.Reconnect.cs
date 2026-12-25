using Content.Client._WG.Reconnect;
using Robust.Shared.Localization;
using Robust.Shared.Network;

namespace Content.Client.Launcher;

public sealed partial class LauncherConnecting
{
    [Dependency] private ReconnectManager _reconnect = default!;

    public RejoinPlan Rejoin => _reconnect.Plan;

    /// <summary>Takes the next step of the plan once it is due.</summary>
    public void UpdateRejoin()
    {
        if (!CanReconnectJoin)
            return;

        switch (Rejoin.Update(JoinNow))
        {
            case RejoinStep.Connect:
                RetryConnect();
                break;
            case RejoinStep.Relaunch:
                Redial();
                break;
        }
    }

    /// <summary>The player takes over: no more tries by themselves.</summary>
    public void StopRejoin()
    {
        Rejoin.Stop();
    }

    /// <summary>The Stop button: also breaks off a try that is under way.</summary>
    public void StopRejoinAndTry()
    {
        StopRejoin();
        if (_clientNetManager.ClientConnectState == ClientConnectionState.NotConnecting)
            return;

        var reason = Loc.GetString("reconnect-stopped-reason");
        _baseClient.DisconnectFromServer(reason);

        // The engine reports only some broken off attempts as failed, and the others would leave this page waiting.
        if (CurrentPage != Page.Connecting)
            return;

        ConnectFailReason = Explanation(JoinFault.Cancelled, reason, null);
        CurrentPage = Page.ConnectFailed;
    }

    /// <summary>A failed attempt in plain words, with its code and the original text.</summary>
    private string ExplainFailure(NetConnectFailArgs args)
    {
        var fault = _reconnect.Explain(args, out var refusal);
        return Explanation(fault, args.Reason, refusal);
    }

    /// <summary>The end of a connection in plain words, with its code and the original text.</summary>
    private static string? ExplainEnd(string? reason)
    {
        return string.IsNullOrEmpty(reason) ? reason : Explanation(JoinFaults.OfEnd(reason), reason, null);
    }

    private static string Explanation(JoinFault fault, string reason, string? refusal)
    {
        var code = JoinFaults.Code(fault, refusal);
        if (JoinFaults.ShownAsWritten(fault))
            return Loc.GetString("reconnect-as-written", ("reason", JoinFaults.Plain(reason)), ("code", code));

        return Loc.GetString("reconnect-explained",
            ("text", Loc.GetString($"reconnect-fault-{fault}")),
            ("code", code),
            ("reason", reason));
    }
}
