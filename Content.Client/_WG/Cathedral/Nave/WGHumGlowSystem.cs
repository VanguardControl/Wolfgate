using System.Linq;
using Content.Client._WG.Cathedral.Sight;
using Content.Client.UserInterface.Systems.Actions.Controls;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared.Actions;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cathedral.Nave;

/// <summary>Has the button to hum with glow for as long as the tune is yours and you haven't come in with it.</summary>
public sealed partial class WGHumGlowSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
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

    private ActionButton? Button()
    {
        var now = _timing.CurTime;
        if (CompOrNull<WGNaveVisitorComponent>(_player.LocalEntity) is not { } visitor || WGCathedralBreath.Turn(now) != visitor.Part
            || visitor.Hummed == WGCathedralBreath.Count(now))
            return null;

        return _ui.GetActiveUIWidgetOrNull<ActionsBar>()?.ActionsContainer.GetButtons()
            .FirstOrDefault(one => CompOrNull<InstantActionComponent>(one.ActionId)?.Event is WGCathedralHumActionEvent);
    }
}
