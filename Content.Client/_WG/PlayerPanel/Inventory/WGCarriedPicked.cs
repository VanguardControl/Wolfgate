using System.Numerics;
using Content.Shared._WG.PlayerPanel.Inventory;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.PlayerPanel.Inventory;

/// <summary>The buttons of what is picked, in their order.</summary>
public enum WGCarriedButton : byte
{
    ToFloor,
    Take,
    ForceOff,
    Give,
    PutIn,
    Charge,
    Inspect,
    Delete,
}

/// <summary>What is picked in the Inventory tab, and what can be done with it.</summary>
public sealed class WGCarriedPicked : PanelContainer
{
    private const float Picture = 48;

    private readonly WGCarriedLooks _looks;
    private readonly LayeredTextureRect _picture = new()
    {
        SetSize = new Vector2(Picture, Picture),
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        CanShrink = true,
        VerticalAlignment = VAlignment.Center,
    };
    private readonly Label _name = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Text);
    private readonly Label _where = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Small);
    private readonly RichTextLabel _held = WGPlayerPanelParts.Rich(string.Empty, WGPanelStyle.Caution);
    private readonly RichTextLabel _hint = WGPlayerPanelParts.Rich(Loc.GetString("wg-player-panel-inventory-hint"), WGPanelStyle.Muted);
    private readonly BoxContainer _head;

    /// <summary>Each in a holder of its own: the frame hides and shows the buttons themselves, by what the viewer may do.</summary>
    private readonly List<(Control Holder, Button Button)> _buttons = new();

    public string? NameText => _name.Text;
    public string? HeldText { get; private set; }

    /// <param name="buttons">One for each <see cref="WGCarriedButton"/>, in that order.</param>
    public WGCarriedPicked(WGCarriedLooks looks, IEnumerable<Button> buttons)
    {
        _looks = looks;
        AddStyleClass(WGPanelStyle.Card);
        HorizontalExpand = true;
        // High enough for three lines of buttons, so the list under it stays put.
        MinHeight = 162;
        _name.ClipText = true;
        _where.ClipText = true;
        _where.MouseFilter = MouseFilterMode.Pass;
        var words = WGPlayerPanelParts.Stack(2);
        words.VerticalAlignment = VAlignment.Center;
        words.AddChild(_name);
        words.AddChild(_where);
        _head = WGPlayerPanelParts.Side(8, _picture, words);
        _head.HorizontalExpand = true;
        var wrap = new WrapContainer { SeparationOverride = 4, CrossSeparationOverride = 4, HorizontalExpand = true };
        foreach (var button in buttons)
        {
            WGPanelToolTip.Use(button, false);
            var holder = new Control { Children = { button } };
            wrap.AddChild(holder);
            _buttons.Add((holder, button));
        }

        var stack = WGPlayerPanelParts.Stack(6);
        stack.VerticalAlignment = VAlignment.Top;
        stack.AddChild(_hint);
        stack.AddChild(_head);
        stack.AddChild(_held);
        stack.AddChild(wrap);
        AddChild(stack);
    }

    /// <summary>Shows a thing, an empty place, or how to pick one.</summary>
    /// <param name="where">The slot or place; empty for a thing in the list.</param>
    /// <param name="without">What to say of a place with nothing picked in it.</param>
    public void Display(WGCarriedItem? item, string where, string without)
    {
        var any = item != null || where.Length > 0;
        _hint.Visible = !any;
        _head.Visible = any;
        _picture.Visible = item != null;
        if (item != null)
            _picture.Textures = _looks.PictureOf(item.Prototype);

        _name.Text = item != null ? _looks.Title(item) : where;
        _where.Text = item == null ? without
            : where.Length > 0 ? where
            : item.Prototype;
        _where.ToolTip = _where.Text;
        var held = item?.Held;
        _held.Visible = held != null;
        if (HeldText == held)
            return;

        HeldText = held;
        WGPlayerPanelParts.SetRich(_held, held ?? string.Empty);
    }

    /// <summary>Whether a button has anything to do with what is picked.</summary>
    public void Offer(WGCarriedButton button, bool offered)
    {
        _buttons[(int) button].Holder.Visible = offered;
    }

    public void Rename(WGCarriedButton button, string text)
    {
        if (WGPlayerPanelParts.FaceOf(_buttons[(int) button].Button) is { } face)
            face.Text.Text = text;
    }

    public void SetOff(WGCarriedButton button, bool off, string? reason)
    {
        WGPlayerPanelParts.SetOff(_buttons[(int) button].Button, off);
        _buttons[(int) button].Button.ToolTip = reason;
    }

    /// <summary>The buttons that are offered, for tests.</summary>
    public IEnumerable<Button> Offered
    {
        get
        {
            foreach (var (holder, button) in _buttons)
            {
                if (holder.Visible && button.Visible)
                    yield return button;
            }
        }
    }
}
