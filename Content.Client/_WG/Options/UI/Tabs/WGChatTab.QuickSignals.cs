using Content.Client.Options.UI;
using Content.Shared._WG.QuickSignals;

namespace Content.Client._WG.Options.UI.Tabs;

/// <summary>The Quick signals section of the Wolfgate Chat tab.</summary>
public sealed partial class WGChatTab
{
    private void WgAddQuickSignalOptions()
    {
        Control.AddOptionCheckBox(WGQuickSignalCVars.Receive, QuickSignalsReceiveCheckBox);
        Control.AddOptionCheckBox(WGQuickSignalCVars.Sound, QuickSignalsSoundCheckBox);
        Control.AddOptionCheckBox(WGQuickSignalCVars.Chat, QuickSignalsChatCheckBox);
    }
}
