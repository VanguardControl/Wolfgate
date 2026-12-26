using System.Linq;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.Stylesheets;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Eui;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.PlayerPanel;

/// <summary>
/// The client's half of a Player Panel section: draws what the server's half with the same <see cref="Id"/> sends and
/// asks it for actions. A class derived from this is found by itself, in any module. See the module's README for an
/// example.
/// </summary>
public abstract class WGPlayerPanelSectionControl : BoxContainer
{
    /// <summary>The width of the name column of a <see cref="Line(string, string)"/>.</summary>
    private const float NameWidth = 130;

    private readonly List<(BaseButton Button, string Action, string? ToolTip)> _buttons = new();
    private bool _built;

    /// <summary>The id of the server's half.</summary>
    public abstract string Id { get; }

    /// <summary>Raised with a message for the server.</summary>
    public event Action<EuiMessageBase>? OnMessage;

    /// <summary>Raised to show another tab.</summary>
    public event Action<string>? OnTab;

    /// <summary>Whom the panel is open on, and what the viewer may see.</summary>
    protected WGPlayerPanelView View { get; private set; } = new();

    /// <summary>This section as the server lists it for the viewer.</summary>
    protected WGPlayerPanelSectionInfo Info { get; private set; } = new();

    protected WGPlayerPanelSectionControl()
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 6;
        HorizontalExpand = true;
    }

    /// <summary>Makes the controls. Runs once, when <see cref="View"/> and <see cref="Info"/> are first known.</summary>
    protected abstract void Build();

    /// <summary>Shows what the server sent. Runs each time something changed, so keep what the viewer is typing.</summary>
    protected abstract void Show(WGPlayerPanelData data);

    /// <summary>Another player or character is open. Empty what was typed for the one before.</summary>
    protected virtual void SubjectChanged()
    {
    }

    /// <summary>The view changed, such as the viewer's flags. Buttons made with <see cref="ActionButton"/> need nothing.</summary>
    protected virtual void ViewChanged()
    {
    }

    /// <summary>Called by the window with each view.</summary>
    public void SetView(WGPlayerPanelView view, WGPlayerPanelSectionInfo info)
    {
        var other = View.User != view.User || View.Slot != view.Slot;
        View = view;
        Info = info;
        if (!_built)
        {
            _built = true;
            Build();
        }
        else if (other)
        {
            // A first press meant for the last player must not be confirmed on this one.
            Disarm(this);
            SubjectChanged();
        }

        // Buttons in a list that was built again have no parent any more.
        _buttons.RemoveAll(entry => entry.Button.Parent == null);
        foreach (var (button, action, toolTip) in _buttons)
        {
            Gate(button, action, toolTip);
        }

        ViewChanged();
    }

    /// <summary>Called by the window with what the server sent.</summary>
    public void SetData(WGPlayerPanelData data)
    {
        Show(data);
    }

    /// <summary>Asks the server for an action on the player that is open.</summary>
    protected void Run(string action, WGPlayerPanelArgs? args = null, bool confirmed = false)
    {
        RunFor(Id, action, args, confirmed);
    }

    /// <summary><see cref="Run"/> for another section's action, such as a favorite tool in the header.</summary>
    protected void RunFor(string section, string action, WGPlayerPanelArgs? args, bool confirmed)
    {
        OnMessage?.Invoke(new WGPlayerPanelActionMessage(View.User, View.Slot, section, action, args, confirmed));
    }

    /// <summary>Whether the viewer may run an action on what is open.</summary>
    protected bool Allowed(string action)
    {
        return Info.Actions.FirstOrDefault(listed => listed.Id == action) is { Blocked: null } found
               && WGPlayerPanelIds.Allowed(View.ViewerFlags, found.Needs, found.Or);
    }

    /// <summary>Whether the viewer has this tab, for a button that leads there.</summary>
    protected bool HasTab(string tab)
    {
        return View.Sections.Any(section => section.Id == tab && section.Tab == tab);
    }

    protected void OpenTab(string tab)
    {
        OnTab?.Invoke(tab);
    }

    #region Controls

    /// <summary>
    /// A button for one of the section's actions, with the name, the warning and the permission the server gave it. It
    /// greys itself and says why.
    /// </summary>
    /// <param name="icon">A Font Awesome name.</param>
    /// <param name="args">What to send with it, read when it is pressed.</param>
    protected Button ActionButton(string action, string? icon = null, Func<WGPlayerPanelArgs?>? args = null, string? toolTip = null)
    {
        var info = Info.Actions.FirstOrDefault(listed => listed.Id == action);
        var button = MakeButton(
            info == null ? action : Loc.GetString(info.Name),
            info?.Warning is { } warning ? Loc.GetString(warning) : null,
            confirmed => Run(action, args?.Invoke(), confirmed),
            icon,
            toolTip);
        _buttons.Add((button, action, toolTip));
        Gate(button, action, toolTip);
        return button;
    }

    /// <summary>
    /// A plain button. With a warning it asks for a second press, and <paramref name="pressed"/> is told so.
    /// </summary>
    protected static Button MakeButton(string text, string? warning, Action<bool> pressed, string? icon = null, string? toolTip = null)
    {
        Button button;
        if (warning != null)
        {
            var warn = new WGWarnButton { Warning = warning };
            warn.OnConfirmed += _ => pressed(true);
            button = warn;
        }
        else
        {
            button = new Button();
            button.OnPressed += _ => pressed(false);
        }

        button.Text = text;
        button.ToolTip = toolTip;
        button.AddStyleClass(StyleBase.ButtonSquare);
        if (icon != null)
            AddIcon(button, icon);

        return button;
    }

    /// <summary>Puts an icon in front of a button's text.</summary>
    public static void AddIcon(Button button, string icon)
    {
        var label = WGFontAwesome.Label(icon, 11);
        label.HorizontalAlignment = HAlignment.Left;
        label.VerticalAlignment = VAlignment.Center;
        button.Label.Margin = new Thickness(18, 0, 0, 0);
        button.AddChild(label);
    }

    protected static Label Heading(string text)
    {
        return new Label { Text = text, StyleClasses = { StyleBase.StyleClassLabelHeading }, Margin = new Thickness(0, 6, 0, 0) };
    }

    /// <summary>A name and its value, which wraps.</summary>
    protected static Control Line(string name, string value)
    {
        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal, HorizontalExpand = true, SeparationOverride = 8 };
        row.AddChild(new Label
        {
            Text = name,
            StyleClasses = { StyleBase.StyleClassLabelSubText },
            SetWidth = NameWidth,
            ClipText = true,
            VerticalAlignment = VAlignment.Top,
        });
        row.AddChild(Text(value));
        return row;
    }

    /// <summary>Text that wraps, and shows brackets in a name as they are.</summary>
    protected static RichTextLabel Text(string text)
    {
        var label = new RichTextLabel { HorizontalExpand = true, VerticalAlignment = VAlignment.Top };
        label.SetMessage(FormattedMessage.FromUnformatted(text));
        return label;
    }

    /// <summary>Secondary text that wraps.</summary>
    protected static RichTextLabel Note(string text)
    {
        var label = Text(text);
        label.AddStyleClass(StyleBase.StyleClassLabelSubText);
        return label;
    }

    /// <summary>Controls side by side, on more lines when they don't fit.</summary>
    protected static WrapContainer Row(params Control[] controls)
    {
        var row = new WrapContainer { SeparationOverride = 4, CrossSeparationOverride = 4, HorizontalExpand = true };
        foreach (var control in controls)
        {
            row.AddChild(control);
        }

        return row;
    }

    #endregion

    private void Gate(BaseButton button, string action, string? toolTip)
    {
        var info = Info.Actions.FirstOrDefault(listed => listed.Id == action);
        if (info == null)
        {
            button.Disabled = true;
            return;
        }

        var allowed = WGPlayerPanelIds.Allowed(View.ViewerFlags, info.Needs, info.Or);
        button.Disabled = !allowed || info.Blocked != null;
        button.ToolTip = !allowed
            ? Loc.GetString("wg-player-panel-needs-flag", ("flag", info.Needs.ToString()))
            : info.Blocked is { } blocked ? Loc.GetString(blocked) : toolTip;
    }

    private static void Disarm(Control parent)
    {
        foreach (var child in parent.Children)
        {
            if (child is WGWarnButton warn)
                warn.Disarm();
            else
                Disarm(child);
        }
    }
}
