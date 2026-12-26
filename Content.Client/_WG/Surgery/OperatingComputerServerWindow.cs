using System;
using System.Numerics;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._WG.Surgery;

/// <summary>Server picker opened from the operating computer's server button.</summary>
public sealed class OperatingComputerServerWindow : DefaultWindow
{
    private readonly WGSurgeryTheme _theme = new();
    private readonly BoxContainer _servers;
    private readonly WGSurgeryButton _disconnect;

    /// <summary>Raised with the chosen server id, or -1 to disconnect.</summary>
    public event Action<int>? OnServerSelected;

    public OperatingComputerServerWindow()
    {
        Title = Loc.GetString("operating-computer-server-title");
        MinSize = new Vector2(360, 280);
        SetSize = new Vector2(420, 320);
        Resizable = true;

        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            SeparationOverride = 6,
            Margin = new Thickness(10),
        };

        var heading = WGSurgeryUi.Text(_theme, Loc.GetString("operating-computer-server-heading"), _theme.Muted, 11);
        heading.HorizontalExpand = true;
        heading.ClipText = false;
        body.AddChild(heading);

        var scroll = new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            MinSize = new Vector2(0, 170),
        };
        _servers = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 4,
        };
        scroll.AddChild(_servers);
        body.AddChild(scroll);

        _disconnect = new WGSurgeryButton(_theme, Loc.GetString("operating-computer-server-disconnect"))
        {
            HorizontalExpand = true,
            MinSize = new Vector2(0, 28),
        };
        _disconnect.OnPressed += _ => OnServerSelected?.Invoke(-1);
        body.AddChild(_disconnect);

        Contents.AddChild(body);
    }

    /// <summary>Rebuilds the list from the computer's current server state.</summary>
    public void Populate(int[] serverIds, string[] serverNames, int selectedServerId)
    {
        _servers.RemoveAllChildren();

        if (serverIds.Length == 0)
        {
            var empty = WGSurgeryUi.Text(_theme, Loc.GetString("operating-computer-server-empty"), _theme.Muted, 11);
            empty.HorizontalExpand = true;
            empty.ClipText = false;
            _servers.AddChild(empty);
        }

        for (var i = 0; i < serverIds.Length; i++)
        {
            var id = serverIds[i];
            var name = i < serverNames.Length
                ? serverNames[i]
                : Loc.GetString("operating-computer-server-unknown");
            var selected = id == selectedServerId;
            var button = new WGSurgeryButton(_theme,
                Loc.GetString("operating-computer-server-entry", ("id", id), ("server", name)),
                accent: selected)
            {
                LeftAligned = true,
                HorizontalExpand = true,
                MinSize = new Vector2(0, 28),
            };
            if (selected)
                button.ToolTip = Loc.GetString("operating-computer-server-connected");
            button.OnPressed += _ => OnServerSelected?.Invoke(id);
            _servers.AddChild(button);
        }

        _disconnect.Disabled = selectedServerId < 0;
    }
}
