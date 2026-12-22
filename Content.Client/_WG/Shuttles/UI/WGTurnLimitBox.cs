using System.Globalization;
using System.Linq;
using Content.Shared._WG.Shuttles;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.Shuttles.UI;

/// <summary>The helm's turn rate limit: a number in degrees a second, or blank for none. It shows the limit the ship has.</summary>
public sealed class WGTurnLimitBox : BoxContainer
{
    private readonly IEntityManager _entities;
    private readonly Func<EntityUid?> _ship;
    private readonly LineEdit _input;
    private float? _shown;

    /// <summary>Raised when the pilot types a limit, or null for none.</summary>
    public event Action<float?>? LimitChanged;

    public WGTurnLimitBox(IEntityManager entities, Func<EntityUid?> ship)
    {
        _entities = entities;
        _ship = ship;
        Name = "WgTurnLimitBox";
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        AddChild(new Label { Text = Loc.GetString("wg-turn-limit-label"), ClipText = true });
        AddChild(_input = new LineEdit
        {
            HorizontalExpand = true,
            ToolTip = Loc.GetString("wg-turn-limit-tooltip"),
            IsValid = text => text.Length <= 3 && text.All(char.IsAsciiDigit),
        });
        _input.OnTextChanged += _ => LimitChanged?.Invoke(Typed());
        // What was typed may have been capped or refused, so the box goes back to what the ship has.
        _input.OnFocusExit += _ => Show();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        var limit = _entities.TryGetComponent(_ship(), out WGTurnLimitComponent? comp) ? comp.Degrees : (float?) null;
        if (limit == _shown)
            return;

        _shown = limit;
        if (!_input.HasKeyboardFocus())
            Show();
    }

    private float? Typed()
    {
        return float.TryParse(_input.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var degrees)
            && degrees >= WGTurnLimitComponent.MinDegrees ? degrees : null;
    }

    private void Show()
    {
        _input.Text = _shown is { } degrees ? MathF.Round(degrees).ToString(CultureInfo.InvariantCulture) : string.Empty;
    }
}
