using System.Linq;
using System.Numerics;
using Content.Client._WG.VerbMenu;
using Content.Client.UserInterface.Controls;
using Content.Shared._WG.WithinReach;
using Content.Shared.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input;

namespace Content.Client._WG.WithinReach.UI;

/// <summary>A place items can be sent to, in the box at the bottom of the window.</summary>
public readonly record struct WGReachTarget(WGReachPlaceId Place, string Name);

/// <summary>
/// The Within Reach window: a column of places, the search and kinds, the list, and what to do with all of it. It only
/// shows; <see cref="WGWithinReachUIController"/> decides what.
/// </summary>
public sealed class WGWithinReachWindow : BaseWindow
{
    public const string StyleClassPanel = "WGReachPanel";
    public const string StyleClassHeader = "WGReachHeader";
    public const string StyleClassTitle = "WGReachTitle";
    public const string StyleClassColumn = "WGReachColumn";

    /// <summary>The most chips for people and machines at the spot. One more says how many the full list has besides.</summary>
    private const int MaxOthers = 6;

    private const float HeaderHeight = 30f;
    private const float RailWidth = 142f;

    private readonly Label _count;
    private readonly WGReachIconButton _view;
    private readonly WrapContainer _others;
    private readonly BoxContainer _rail;
    private readonly BoxContainer _message;
    private readonly Label _messageText;
    private readonly Label _room;
    private readonly WrapContainer _foot;
    private readonly WrapContainer _tools;
    private readonly OptionButton _kindBox;
    private WGItemKinds _kind;
    private bool _compact;
    private readonly Dictionary<WGItemKinds, Button> _kinds = new();
    private readonly List<WGReachTarget> _targets = new();
    private readonly List<EntityUid> _shownOthers = new();

    public readonly WGReachList Items;
    public readonly LineEdit Search;
    public readonly Button OpenPlace;
    public readonly Button Send;
    public readonly Button Belt;
    public readonly OptionButton Target;
    public readonly WGReachIconButton Pin;
    public readonly WGReachIconButton FullList;

    /// <summary>Where the window was put last, if it is on the screen.</summary>
    public UIBox2? PlacedAt;

    /// <summary>Whether the player can drag the window by its header.</summary>
    public bool Movable;

    public event Action<WGReachPlaceId>? PlacePicked;
    public event Action<WGItemKinds>? KindPicked;
    public event Action<WGReachTarget>? TargetPicked;
    public event Action<EntityUid>? OtherPicked;
    /// <summary>A left click on one of those buttons, which does something else on the player's own.</summary>
    public event Action<EntityUid>? OtherClicked;
    public event Action? MorePressed;
    public event Action? ViewPressed;
    public event Action? MovePressed;

    public WGWithinReachWindow()
    {
        MouseFilter = MouseFilterMode.Stop;
        Resizable = false;
        RectClipContent = true;

        _count = new Label
        {
            HorizontalExpand = true,
            ClipText = true,
            VerticalAlignment = VAlignment.Center,
            StyleClasses = { WGReachRowControl.StyleClassSmall },
        };
        _view = new WGReachIconButton("table-cells", Loc.GetString("wg-within-reach-view-tooltip"));
        _view.OnPressed += _ => ViewPressed?.Invoke();
        FullList = new WGReachIconButton("bars", Loc.GetString("wg-within-reach-full-list-tooltip"));
        Pin = new WGReachIconButton("thumbtack", Loc.GetString("wg-within-reach-pin-tooltip"));
        var move = new WGReachIconButton("up-down-left-right", Loc.GetString("wg-within-reach-move-tooltip"));
        move.OnPressed += _ => MovePressed?.Invoke();
        var close = new WGReachIconButton("xmark", Loc.GetString("wg-within-reach-close-tooltip"));
        close.OnPressed += _ => Close();

        var header = new PanelContainer
        {
            StyleClasses = { StyleClassHeader },
            MinHeight = HeaderHeight,
            Children =
            {
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 4,
                    Margin = new Thickness(8, 2, 4, 2),
                    Children =
                    {
                        new Label
                        {
                            Text = Loc.GetString("wg-within-reach-title"),
                            VerticalAlignment = VAlignment.Center,
                            StyleClasses = { StyleClassTitle },
                        },
                        _count, FullList, _view, Pin, move, close,
                    },
                },
            },
        };

        _others = new WrapContainer { SeparationOverride = 4, CrossSeparationOverride = 4, Margin = new Thickness(6, 4, 6, 0), Visible = false };

        Search = new LineEdit
        {
            PlaceHolder = Loc.GetString("wg-within-reach-search"),
            SetWidth = 180,
            VerticalAlignment = VAlignment.Center,
        };
        _tools = new WrapContainer { SeparationOverride = 4, CrossSeparationOverride = 4, Margin = new Thickness(6, 5) };
        _tools.AddChild(Search);
        _kindBox = new OptionButton { VerticalAlignment = VAlignment.Center };
        _kindBox.AddItem(Loc.GetString("wg-within-reach-kind-all"), 0);
        _kindBox.OnItemSelected += args =>
        {
            // Picking a kind again takes it off, so what is picked already is left alone.
            var picked = args.Id == 0 ? WGItemKinds.None : SharedWGItemKindSystem.All[args.Id - 1];
            if (picked != _kind)
                KindPicked?.Invoke(picked);
        };
        foreach (var kind in SharedWGItemKindSystem.All)
        {
            var chip = new Button
            {
                Text = Loc.GetString(KindName(kind)),
                ToggleMode = true,
                VerticalAlignment = VAlignment.Center,
                StyleClasses = { WGReachIconButton.StyleClassKey },
            };
            chip.OnPressed += _ => KindPicked?.Invoke(kind);
            _kinds[kind] = chip;
            _tools.AddChild(chip);
            _kindBox.AddItem(Loc.GetString(KindName(kind)), _kinds.Count);
        }

        _rail = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, HorizontalExpand = true };
        Items = new WGReachList();
        _messageText = new Label { HorizontalAlignment = HAlignment.Left, StyleClasses = { WGReachRowControl.StyleClassSmall } };
        OpenPlace = new Button
        {
            Text = Loc.GetString("wg-within-reach-open"),
            HorizontalAlignment = HAlignment.Left,
            StyleClasses = { WGReachIconButton.StyleClassKey },
        };
        _message = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            Margin = new Thickness(10, 12),
            Visible = false,
            Children = { _messageText, OpenPlace },
        };

        var middle = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            VerticalExpand = true,
            Children =
            {
                new PanelContainer
                {
                    StyleClasses = { StyleClassColumn },
                    SetWidth = RailWidth,
                    Children =
                    {
                        new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, Children = { _rail } },
                    },
                },
                new Control { HorizontalExpand = true, VerticalExpand = true, Children = { Items, _message } },
            },
        };

        _room = new Label { VerticalAlignment = VAlignment.Center, StyleClasses = { WGReachRowControl.StyleClassSmall } };
        Target = new OptionButton { VerticalAlignment = VAlignment.Center, MaxWidth = 220 };
        Target.OnItemSelected += args =>
        {
            Target.SelectId(args.Id);
            TargetPicked?.Invoke(_targets[args.Id]);
        };
        Belt = new Button
        {
            Text = Loc.GetString("wg-within-reach-belt"),
            ToolTip = Loc.GetString("wg-within-reach-belt-tooltip"),
            VerticalAlignment = VAlignment.Center,
            StyleClasses = { WGReachIconButton.StyleClassKey },
        };
        Send = new Button { VerticalAlignment = VAlignment.Center, StyleClasses = { WGReachIconButton.StyleClassKey } };
        _foot = new WrapContainer
        {
            SeparationOverride = 6,
            CrossSeparationOverride = 4,
            Justification = WrapContainer.ItemJustification.End,
            Margin = new Thickness(6, 4),
            Children = { _room, Target, Send },
        };

        AddChild(new PanelContainer { StyleClasses = { StyleClassPanel } });
        AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(1),
            Children =
            {
                header, _others, _tools, middle,
                new PanelContainer { StyleClasses = { StyleClassHeader }, Children = { _foot } },
            },
        });
    }

    public static string KindName(WGItemKinds kind)
    {
        return kind switch
        {
            WGItemKinds.Medical => "wg-within-reach-kind-medical",
            WGItemKinds.Tools => "wg-within-reach-kind-tools",
            WGItemKinds.Weapons => "wg-within-reach-kind-weapons",
            WGItemKinds.Clothing => "wg-within-reach-kind-clothing",
            WGItemKinds.Food => "wg-within-reach-kind-food",
            WGItemKinds.Materials => "wg-within-reach-kind-materials",
            WGItemKinds.Trash => "wg-within-reach-kind-trash",
            _ => "wg-within-reach-kind-other",
        };
    }

    protected override DragMode GetDragModeFor(Vector2 relativeMousePos)
    {
        return Movable && relativeMousePos.Y < HeaderHeight ? DragMode.Move : DragMode.None;
    }

    public void SetCount(int count)
    {
        var text = Loc.GetString("wg-within-reach-count", ("count", count));
        if (_count.Text != text)
            _count.Text = text;
    }

    /// <summary>Shows the icon of the view a press switches to.</summary>
    public void SetView(bool tiles)
    {
        _view.SetIcon(tiles ? "list" : "table-cells");
    }

    /// <summary>
    /// Fits the window to little room: the kinds go into a box beside the search, and the button for the belt gets a short
    /// name. The room in the bag is left to the tooltip of the bag.
    /// </summary>
    public void SetCompact(bool compact)
    {
        if (compact == _compact)
            return;

        _compact = compact;
        _tools.Margin = new Thickness(6, compact ? 3 : 5);
        _foot.Margin = new Thickness(6, compact ? 2 : 4);
        Belt.Text = Loc.GetString(compact ? "wg-within-reach-belt-short" : "wg-within-reach-belt");
        if (compact)
        {
            foreach (var chip in _kinds.Values)
            {
                chip.Orphan();
            }

            _tools.AddChild(_kindBox);
            _room.Orphan();
            return;
        }

        _kindBox.Orphan();
        foreach (var kind in SharedWGItemKindSystem.All)
        {
            _tools.AddChild(_kinds[kind]);
        }

        _foot.AddChild(_room);
        _room.SetPositionFirst();
    }

    public void SetKind(WGItemKinds picked)
    {
        _kind = picked;
        _kindBox.SelectId(Array.IndexOf(SharedWGItemKindSystem.All, picked) + 1);
        foreach (var (kind, chip) in _kinds)
        {
            chip.Pressed = kind == picked;
        }
    }

    /// <summary>Fills the column. Its buttons are kept, so one doesn't change under a press.</summary>
    public void SetPlaces(IReadOnlyList<(WGReachPlaceId Id, string Name, int? Count)> places, WGReachPlaceId selected)
    {
        for (var i = 0; i < places.Count; i++)
        {
            var (id, name, count) = places[i];
            WGReachRailButton? button = null;
            for (var j = i; j < _rail.ChildCount; j++)
            {
                if (_rail.GetChild(j) is not WGReachRailButton known || known.Place != id)
                    continue;

                button = known;
                break;
            }

            if (button == null)
            {
                button = new WGReachRailButton(id);
                button.OnPressed += _ => PlacePicked?.Invoke(id);
                _rail.AddChild(button);
            }

            if (button.GetPositionInParent() != i)
                button.SetPositionInParent(i);
            button.Display(name, count, id == selected);
        }

        while (_rail.ChildCount > places.Count)
        {
            _rail.RemoveChild(_rail.ChildCount - 1);
        }
    }

    /// <summary>The place whose button the pointer is on, if any.</summary>
    public static WGReachPlaceId? PlaceAt(Control? control)
    {
        for (; control != null; control = control.Parent)
        {
            if (control is WGReachRailButton button)
                return button.Place;
        }

        return null;
    }

    /// <summary>People, furniture and machines at the spot, each with its own menu.</summary>
    public void SetOthers(IReadOnlyList<EntityUid> others, IEntityManager entities, EntityUid player)
    {
        if (_shownOthers.SequenceEqual(others))
            return;

        _shownOthers.Clear();
        _shownOthers.AddRange(others);
        _others.RemoveAllChildren();
        foreach (var uid in others.Take(MaxOthers))
        {
            var name = WGVerbMenuSystem.Title(Content.Shared.IdentityManagement.Identity.Name(uid, entities));
            var chip = new ContainerButton
            {
                ToolTip = uid == player
                    ? Loc.GetString("wg-within-reach-self-tooltip")
                    : Loc.GetString("wg-within-reach-other-tooltip", ("name", name)),
                StyleClasses = { WGReachIconButton.StyleClassKey },
                Children =
                {
                    new BoxContainer
                    {
                        Orientation = BoxContainer.LayoutOrientation.Horizontal,
                        SeparationOverride = 4,
                        Children =
                        {
                            new SpriteView(uid, entities) { SetSize = new Vector2(20), OverrideDirection = Direction.South },
                            // Not ClipText, which gives a label no width of its own.
                            new Label { Text = name, RectClipContent = true, MaxWidth = 90, StyleClasses = { WGReachRowControl.StyleClassSmall } },
                        },
                    },
                },
            };
            chip.OnPressed += _ => OtherClicked?.Invoke(uid);
            chip.OnKeyBindDown += args =>
            {
                if (args.Function != EngineKeyFunctions.UseSecondary && args.Function != ContentKeyFunctions.ActivateItemInWorld)
                    return;

                OtherPicked?.Invoke(uid);
                args.Handle();
            };
            _others.AddChild(chip);
        }

        if (others.Count > MaxOthers)
        {
            var more = new Button
            {
                Text = Loc.GetString("wg-within-reach-more", ("count", others.Count - MaxOthers)),
                ToolTip = Loc.GetString("wg-within-reach-full-list-tooltip"),
                StyleClasses = { WGReachIconButton.StyleClassKey },
            };
            more.OnPressed += _ => MorePressed?.Invoke();
            _others.AddChild(more);
        }

        _others.Visible = _others.ChildCount > 0;
    }

    /// <summary>Shows a message in place of the list, or with null the list.</summary>
    public void SetMessage(string? message, bool canOpen)
    {
        _message.Visible = message != null;
        OpenPlace.Visible = canOpen;
        Items.Visible = message == null;
        if (message != null && _messageText.Text != message)
            _messageText.Text = message;
    }

    /// <summary>Fills the box of where things go. Left alone while nothing in it changed, as it may be open.</summary>
    public void SetTargets(IReadOnlyList<WGReachTarget> targets, WGReachTarget? selected)
    {
        var changed = !_targets.SequenceEqual(targets);
        if (changed)
        {
            _targets.Clear();
            _targets.AddRange(targets);
            Target.Clear();
            for (var i = 0; i < _targets.Count; i++)
            {
                Target.AddItem(_targets[i].Name, i);
            }
        }

        Target.Visible = _targets.Count > 0;
        if (selected is not { } wanted)
            return;

        var index = _targets.IndexOf(wanted);
        if (index >= 0 && (changed || Target.SelectedId != index))
            Target.SelectId(index);
    }

    /// <summary>The line at the bottom: the room in the bag, and the buttons.</summary>
    public void SetFoot(string room, string send, bool canSend, bool belt, bool canFillBelt)
    {
        if (_room.Text != room)
            _room.Text = room;
        Target.ToolTip = room.Length > 0 ? room : null;
        if (Send.Text != send)
            Send.Text = send;
        Send.Disabled = !canSend;
        Belt.Disabled = !canFillBelt;

        if (belt == (Belt.Parent != null))
            return;

        if (belt)
        {
            _foot.AddChild(Belt);
            Belt.SetPositionInParent(Send.GetPositionInParent());
        }
        else
        {
            Belt.Orphan();
        }
    }
}
