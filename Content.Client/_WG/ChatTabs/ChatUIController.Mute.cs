using Content.Client._WG.ChatTabs;
using Content.Shared.Chat;

namespace Content.Client.UserInterface.Systems.Chat;

// The mute button on automated radio lines; see Content.Client/_WG/ChatTabs.
public sealed partial class ChatUIController
{
    private void WgAddMuteLink(ChatMessage msg)
    {
        UIManager.GetUIController<ChatTabsUIController>().AddMuteLink(msg);
    }
}
