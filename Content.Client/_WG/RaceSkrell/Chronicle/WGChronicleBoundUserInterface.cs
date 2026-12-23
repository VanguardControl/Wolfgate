using Content.Shared._WG.RaceSkrell.Chronicle;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._WG.RaceSkrell.Chronicle;

/// <summary>Opens a chronicle. Everyone can read it, and only its keeper sees what writes in it.</summary>
[UsedImplicitly]
public sealed class WGChronicleBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private WGChronicleWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGChronicleWindow>();
        _window.WritePressed += text => SendMessage(new WGChronicleWriteMessage(text));
        _window.ReadPressed += page => SendMessage(new WGChronicleReadMessage(page));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not WGChronicleState chronicle)
            return;

        var keeper = EntMan.TryGetComponent(PlayerManager.LocalEntity, out WGChronicleKeeperComponent? comp) && comp.Book == Owner;
        _window?.UpdateState(chronicle, keeper);
    }
}
