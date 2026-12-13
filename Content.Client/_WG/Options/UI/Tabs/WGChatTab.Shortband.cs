using Content.Shared._WG.Shortband;

namespace Content.Client._WG.Options.UI.Tabs;

public sealed partial class WGChatTab
{
    private void WgAddShortbandOptions() =>
        Control.AddOptionCheckBox(WGShortbandCVars.ShowOrigin, ShowShortbandOriginCheckBox);
}
