using Content.Client._WG.Remade;
using Content.Shared._WG.Cathedral.Choir;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Cathedral.Choir;

/// <summary>What the pulpit's and the Chapter House's windows are made of.</summary>
public static class WGChoirWindows
{
    /// <summary>The violet of the Shard's candles.</summary>
    public static readonly Color Candle = Color.FromHex("#b9a8f4");

    public static BoxContainer Column(int separation = 5)
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = separation };
    }

    public static BoxContainer Row()
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
    }

    public static Label Heading(string text)
    {
        return new Label { Text = text, FontColorOverride = Candle, Margin = new Thickness(0, 4, 0, 0) };
    }

    public static Label Line(string text, Color? colour = null)
    {
        return new Label { Text = text, FontColorOverride = colour ?? WGMonolithTheme.Bone, HorizontalExpand = true, ClipText = true };
    }

    /// <summary>A panel with a column in it.</summary>
    public static (PanelContainer Panel, BoxContainer Column) Slab()
    {
        var panel = new PanelContainer { PanelOverride = WGMonolithTheme.Etched(WGMonolithTheme.Seam) };
        var column = Column(3);
        panel.AddChild(column);
        return (panel, column);
    }
}

/// <summary>Opens the pulpit's window.</summary>
public sealed class WGCathedralPulpitBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private WGCathedralPulpitWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGCathedralPulpitWindow>();
        _window.Sent += (to, search) => SendMessage(new WGPulpitSendMessage(to, search));
        _window.CalledIn += () => SendMessage(new WGPulpitCallInMessage());
        _window.Preached += () => SendMessage(new WGPulpitPreachMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is WGCathedralPulpitState pulpit)
            _window?.Show(pulpit);
    }
}

/// <summary>Opens the window of the Chapter House's chart.</summary>
public sealed class WGChapterTableBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private WGChapterTableWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGChapterTableWindow>();
        _window.Planned += plan => SendMessage(new WGChapterPlanMessage(plan));
        SendMessage(new WGChapterReadMessage());
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is WGChapterTableState table)
            _window?.Show(table);
    }
}
