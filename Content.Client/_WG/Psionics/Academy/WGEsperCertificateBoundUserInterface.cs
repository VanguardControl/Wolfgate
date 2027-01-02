using Content.Shared._WG.Psionics.Academy;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Psionics.Academy;

/// <summary>Reads an Esper's certificate, or writes in it.</summary>
[UsedImplicitly]
public sealed class WGEsperCertificateBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private WGEsperCertificateWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGEsperCertificateWindow>();
        _window.OnWritten += text => SendMessage(new WGEsperCertificateEntryMessage(text));
        if (State is WGEsperCertificateState page)
            Show(page);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is WGEsperCertificateState page)
            Show(page);
    }

    private void Show(WGEsperCertificateState page)
    {
        _window?.Show(page, page.Writer is { } writer && EntMan.GetEntity(writer) == PlayerManager.LocalEntity);
    }
}
