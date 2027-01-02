using JetBrains.Annotations;
using Content.Shared._WG.Psionics.Lab;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Psionics.Lab;

/// <summary>The patient monitor's window.</summary>
[UsedImplicitly]
public sealed class WGPatientMonitorBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private WGPatientMonitorWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGPatientMonitorWindow>();
        _window.OnCanopy += closed => SendMessage(new WGPatientCanopyMessage(closed));
        _window.OnLink += () => SendMessage(new WGPatientLinkMessage());
        _window.OnGuide += () => SendMessage(new WGPatientGuideMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is WGPatientMonitorState reading)
            _window?.Show(reading);
    }
}
