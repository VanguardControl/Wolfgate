using Content.Client._WG.JoinQueue;
using Content.Shared._WG.JoinQueue;

namespace Content.Client.Lobby;

public sealed partial class LobbyState
{
    private WGSeatClientSystem? _seat;

    private void InitializeSeat()
    {
        _seat = _entityManager.System<WGSeatClientSystem>();
        _seat.Changed += UpdateRoundSetupHome;
    }

    private void ShutdownSeat()
    {
        if (_seat != null)
            _seat.Changed -= UpdateRoundSetupHome;
        _seat = null;
    }

    /// <summary>Puts the place in line, or the time there is for a seat, on the button that joins the round.</summary>
    private void ShowSeatOnJoin()
    {
        if (Lobby == null || !_gameTicker.IsGameStarted || _seat is not { Matters: true } seat)
            return;

        var state = seat.State;
        var time = JoinQueueText.Clock(seat.SecondsLeft ?? 0);
        switch (state.Status)
        {
            case WGSeatStatus.Offered:
                Lobby.SetRoundSetupJoinText(Loc.GetString("wg-seat-join-offered", ("time", time)), Loc.GetString("wg-seat-join-offered-help"));
                break;
            case WGSeatStatus.Seated:
                Lobby.SetRoundSetupJoinText(Loc.GetString("wg-seat-join-seated", ("time", time)), Loc.GetString("wg-round-setup-home-jobs-help"));
                break;
            case WGSeatStatus.Waiting:
                Lobby.ReadyButton.RemoveStyleClass("ButtonColorGreen");
                Lobby.SetRoundSetupJoinText(
                    Loc.GetString("wg-seat-join-waiting", ("position", state.Position), ("waiting", state.Waiting)),
                    Loc.GetString("wg-seat-join-waiting-help"));
                break;
            case WGSeatStatus.Paused:
                Lobby.ReadyButton.RemoveStyleClass("ButtonColorGreen");
                Lobby.SetRoundSetupJoinText(Loc.GetString("wg-seat-join-paused"), Loc.GetString("wg-seat-join-paused-help"));
                break;
        }
    }

    /// <summary>Takes the seat on offer, for a player who pressed the button to join.</summary>
    private void TakeOfferedSeat()
    {
        if (_gameTicker.IsGameStarted && _seat is { State.Status: WGSeatStatus.Offered } seat)
            seat.Ask(WGSeatRequest.Take);
    }
}
