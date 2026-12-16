using Content.Shared._WG.Shortband;

namespace Content.Client.UserInterface.Systems.Chat.Widgets;

public partial class ChatBox
{
    private void WgSubscribeShortbandOrigin()
    {
        _cfg.OnValueChanged(WGShortbandCVars.ShowOrigin, WgRefreshShortbandOrigin);
    }

    private void WgUnsubscribeShortbandOrigin()
    {
        _cfg.UnsubValueChanged(WGShortbandCVars.ShowOrigin, WgRefreshShortbandOrigin);
    }

    private void WgRefreshShortbandOrigin(bool value)
    {
        Repopulate();
    }
}
