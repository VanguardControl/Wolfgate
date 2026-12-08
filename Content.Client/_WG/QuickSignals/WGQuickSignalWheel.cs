using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.QuickSignals;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.QuickSignals;

/// <summary>The signal wheel: one sector per signal, each with its short word in the signal's colour.</summary>
public sealed class WGQuickSignalWheel : RadialMenu
{
    /// <summary>Raised with the signal the player picked.</summary>
    public event Action<ProtoId<WGQuickSignalPrototype>>? OnPicked;

    public WGQuickSignalWheel(IPrototypeManager prototypes)
    {
        BackButtonStyleClass = "RadialMenuBackButton";
        CloseButtonStyleClass = "RadialMenuCloseButton";
        HorizontalExpand = true;
        VerticalExpand = true;
        // Only how close to the screen's edge the wheel's center can open.
        MinSize = new Vector2(450, 450);

        var main = new RadialContainer
        {
            Name = "Main",
            HorizontalExpand = true,
            VerticalExpand = true,
            InitialRadius = 100,
            ReserveSpaceForHiddenChildren = false,
        };

        foreach (var signal in prototypes.EnumeratePrototypes<WGQuickSignalPrototype>().OrderBy(s => s.Order).ThenBy(s => s.ID))
        {
            var id = signal.ID;
            var name = Loc.GetString(signal.Name);
            var button = new RadialMenuTextureButtonWithSector
            {
                SetSize = new Vector2(64, 64),
                ToolTip = signal.Locate ? Loc.GetString("wg-quick-signal-wheel-locates", ("signal", name)) : name,
            };
            button.AddChild(new Label
            {
                Text = Loc.GetString(signal.Label),
                FontColorOverride = signal.Color,
                HorizontalAlignment = HAlignment.Center,
                VerticalAlignment = VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            });
            button.OnButtonUp += _ =>
            {
                OnPicked?.Invoke(id);
                Close();
            };
            main.AddChild(button);
        }

        AddChild(main);
    }
}
