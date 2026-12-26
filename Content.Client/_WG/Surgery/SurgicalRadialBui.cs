using System;
using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.Surgery;
using Content.Shared.Input;
using JetBrains.Annotations;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Utility;

namespace Content.Client._WG.Surgery;

/// <summary>Client half of the surgical radial. The server sends the slices it has validated.</summary>
[UsedImplicitly]
[Virtual]
public partial class SurgicalRadialBui : BoundUserInterface
{
    private static readonly SpriteSpecifier DefaultIcon =
        new SpriteSpecifier.Rsi(new ResPath("/Textures/_Shitmed/Objects/Specific/Medical/Surgery/scalpel.rsi"), "scalpel");

    [Dependency] private IClyde _display = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;

    private readonly SpriteSystem _sprites;
    private readonly TransformSystem _transform;
    private readonly WGSurgeryTheme _theme;
    private readonly Texture _next;

    private SurgicalRadialState? _shownState;
    private int _page;

    // /tg/station caps a page at eight slots and reserves one of them for the next-page button.
    private const int MaxSlots = 8;

    [ViewVariables]
    private SurgicalRadialMenu? _menu;

    private OrganSelectionWindow? _organWindow;

    /// <summary>The organ picker opened by the generic organ-manipulation operation, exposed for integration tests.</summary>
    public OrganSelectionWindow? OrganWindow => _organWindow;

    public SurgicalRadialBui(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        _sprites = EntMan.System<SpriteSystem>();
        _transform = EntMan.System<TransformSystem>();
        _theme = new WGSurgeryTheme();
        _next = _sprites.Frame0(new SpriteSpecifier.Rsi(new ResPath("/Textures/_WG/Surgery/RadialUI.rsi"), "radial_next"));
    }

    protected override void Open()
    {
        base.Open();

        _menu = this.CreateWindow<SurgicalRadialMenu>();
        SendMessage(new SurgicalRequestStateMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is SurgicalOrganSelectState organState)
            ShowOrganPicker(organState);
        else if (state is SurgicalRadialState radialState)
            Build(radialState);
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);

        switch (message)
        {
            case SurgicalOrganSelectStateMessage organ:
                ShowOrganPicker(organ.State);
                break;
            case SurgicalRadialStateMessage radial:
                Build(radial.State);
                break;
        }
    }

    /// <summary>Switches from the radial to the organ list the generic organ-manipulation operation opened.</summary>
    private void ShowOrganPicker(SurgicalOrganSelectState state)
    {
        if (_menu is { Visible: true })
            _menu.Visible = false;

        if (_organWindow == null)
        {
            _organWindow = this.CreateDisposableControl<OrganSelectionWindow>();
            _organWindow.OnChosen += OnOrganChosen;
            _organWindow.OnCancelled += OnOrganCancelled;
        }

        _organWindow.SetOptions(state);
        if (!_organWindow.IsOpen)
            _organWindow.OpenCentered();
        else
            _organWindow.Visible = true;
    }

    private void OnOrganChosen(NetEntity? organ, bool inserting)
    {
        SendMessage(new SurgicalOrganChooseMessage(organ, inserting));
    }

    private void OnOrganCancelled()
    {
        SendMessage(new SurgicalOrganCancelMessage());
    }

    private void Build(SurgicalRadialState state)
    {
        if (_menu == null)
            return;

        if (_organWindow is { Visible: true })
            _organWindow.Visible = false;

        if (!_menu.Visible)
            _menu.Visible = true;

        if (!ReferenceEquals(state, _shownState))
        {
            _shownState = state;
            _page = 0;
        }

        var options = state.Options;
        var perPage = options.Count > MaxSlots ? MaxSlots - 1 : MaxSlots;
        var pages = Math.Max(1, (options.Count + perPage - 1) / perPage);
        _page = Math.Clamp(_page, 0, pages - 1);

        var container = _menu.FindControl<RadialContainer>("Main");
        container.InitialRadius = options.Count > 4 ? 92f : 82f;
        container.InnerRadiusMultiplier = 0.42f;
        container.OuterRadiusMultiplier = 1.28f;
        container.ReserveSpaceForHiddenChildren = false;
        container.RemoveAllChildren();

        var first = _page * perPage;
        var last = Math.Min(options.Count, first + perPage);
        for (var i = first; i < last; i++)
        {
            var option = options[i];
            var optionName = option.MenuName.Length > 0 ? option.MenuName : option.Name;
            var tooltip = option.Tool.Length > 0
                ? $"{optionName}\n{option.Description}\n{Loc.GetString("surgery-radial-tool", ("tool", option.Tool))}"
                : $"{optionName}\n{option.Description}";
            if (option.Priority)
                tooltip += "\n" + Loc.GetString("operating-computer-priority");

            var button = new SurgicalRadialButton(_theme, option.Priority)
            {
                SetSize = new Vector2(64, 64),
                ToolTip = tooltip,
            };

            var key = option.Key;
            button.OnButtonDown += args =>
            {
                if (args.Event.Function != EngineKeyFunctions.UIClick &&
                    args.Event.Function != ContentKeyFunctions.AltActivateItemInWorld)
                    return;

                SendMessage(new SurgicalRadialChooseMessage(key));
            };
            button.AddChild(Icon(option.Icon, scale: 1.35f));
            if (option.OverlayIcon != null)
                button.AddChild(Icon(option.OverlayIcon, scale: 1f));
            if (option.Priority)
            {
                var badge = WGFontAwesome.Label("circle-check", 15);
                badge.FontColorOverride = _theme.Good;
                badge.HorizontalAlignment = Control.HAlignment.Right;
                badge.VerticalAlignment = Control.VAlignment.Top;
                badge.Margin = new Thickness(0, 5, 7, 0);
                badge.MouseFilter = Control.MouseFilterMode.Ignore;
                button.AddChild(badge);
            }
            container.AddChild(button);
        }

        if (pages > 1)
        {
            var next = new SurgicalRadialButton(_theme, false)
            {
                SetSize = new Vector2(64, 64),
                ToolTip = Loc.GetString("surgery-radial-next-page", ("page", _page + 1), ("pages", pages)),
            };

            next.OnButtonDown += args =>
            {
                if (args.Event.Function != EngineKeyFunctions.UIClick &&
                    args.Event.Function != ContentKeyFunctions.AltActivateItemInWorld)
                    return;

                _page = (_page + 1) % pages;
                Build(state);
            };
            next.AddChild(Icon(null, _next, 1.35f));
            container.AddChild(next);
        }

        var viewport = _display.ScreenSize;
        var position = _input.MouseScreenPosition.Position / viewport;

        if (EntMan.TryGetEntity(state.Target, out var target) && target is { } targetUid)
            position = _eye.WorldToScreen(_transform.GetMapCoordinates(targetUid).Position) / viewport;
        else if (_player.LocalEntity is { } local)
            position = _eye.WorldToScreen(_transform.GetMapCoordinates(local).Position) / viewport;

        _menu.OpenCenteredAt(position);
    }

    private TextureRect Icon(SpriteSpecifier? specifier, Texture? texture = null, float scale = 1.35f)
    {
        var rect = new TextureRect
        {
            Texture = texture ?? _sprites.Frame0(specifier ?? DefaultIcon),
            Stretch = TextureRect.StretchMode.KeepCentered,
            HorizontalAlignment = Control.HAlignment.Center,
            VerticalAlignment = Control.VAlignment.Center,
            MouseFilter = Control.MouseFilterMode.Ignore,
        };
        if (rect.Texture != null)
            rect.TextureScale = new Vector2(scale, scale);
        return rect;
    }

}
