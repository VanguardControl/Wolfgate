using System.Linq;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.Shared._WG.Cathedral.Sight;
using Robust.Client.Player;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Cathedral.Sight;

/// <summary>Has the button that shuts your eyes glow until you have used it once.</summary>
public sealed partial class WGShutEyesGlowSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private WGButtonGlow? _glow;

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        WGButtonGlow.Show(ref _glow, null);
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        WGButtonGlow.Show(ref _glow, Button());
    }

    /// <summary>The button to point out, if it is on the bar and they haven't used it yet.</summary>
    private ActionButton? Button()
    {
        if (CompOrNull<WGShutEyesComponent>(_player.LocalEntity) is not { Known: false, Quiet: false, Action: { } action })
            return null;

        return _ui.GetActiveUIWidgetOrNull<ActionsBar>()?.ActionsContainer.GetButtons().FirstOrDefault(one => one.ActionId == action);
    }
}
