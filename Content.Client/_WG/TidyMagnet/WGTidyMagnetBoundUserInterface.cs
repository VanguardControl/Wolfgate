using Content.Shared._WG.TidyMagnet;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._WG.TidyMagnet;

/// <summary>Opens a tidy magnet's window, and draws its area in the world while the window is open.</summary>
public sealed partial class WGTidyMagnetBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [Dependency] private IOverlayManager _overlays = default!;

    [ViewVariables]
    private WGTidyMagnetWindow? _window;

    private WGTidyMagnetAreaOverlay? _overlay;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<WGTidyMagnetWindow>();
        _window.OnApply += settings => SendMessage(new WGTidyMagnetSettingsMessage(settings));
        _window.OnPass += start => SendMessage(new WGTidyMagnetPassMessage(start));
        _window.OnClearTarget += overflow => SendMessage(new WGTidyMagnetClearTargetMessage(overflow));

        _overlay = new WGTidyMagnetAreaOverlay(EntMan, Owner, _window);
        _overlays.AddOverlay(_overlay);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is WGTidyMagnetState magnet)
            _window?.UpdateState(magnet);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing || _overlay == null)
            return;

        _overlays.RemoveOverlay(_overlay);
        _overlay = null;
    }
}
