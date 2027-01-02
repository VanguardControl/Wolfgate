using System.Linq;
using Content.Client._WG.Stylesheets;
using Content.Client._WG.WithinReach.UI;
using Content.Client.Administration.Managers;
using Content.Client.Construction;
using Content.Client.Examine;
using Content.Client.Gameplay;
using Content.Client.Inventory;
using Content.Client.Storage.Systems;
using Content.Client.UserInterface.Systems.Info;
using Content.Client.Verbs;
using Content.Client.Verbs.UI;
using Content.Shared._NF.Interaction.Components;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.VerbMenu;
using Content.Shared._WG.WithinReach;
using Content.Shared.DoAfter;
using Content.Shared.Hands.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Storage;
using Content.Shared.Verbs;
using JetBrains.Annotations;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Configuration;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._WG.WithinReach;

/// <summary>
/// Opens the Within Reach window, keeps it up to date four times a second while it is open, and turns what the player
/// does in it into requests to the server.
/// </summary>
[UsedImplicitly]
public sealed partial class WGWithinReachUIController : UIController, IOnStateEntered<GameplayState>, IOnStateExited<GameplayState>,
    IOnSystemChanged<WGWithinReachSystem>
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private CloseRecentWindowUIController _recent = default!;

    [UISystemDependency] private readonly WGWithinReachSystem _reach = default!;
    [UISystemDependency] private readonly ExamineSystem _examine = default!;
    [UISystemDependency] private readonly ClientInventorySystem _inventory = default!;
    [UISystemDependency] private readonly StorageSystem _storage = default!;
    [UISystemDependency] private readonly TransformSystem _transform = default!;
    [UISystemDependency] private readonly VerbSystem _verbs = default!;

    /// <summary>Seconds between two looks at what is in reach, with the window open and with only the tab.</summary>
    private const float WindowInterval = 0.25f;
    private const float TabInterval = 0.5f;

    /// <summary>How much makes the tab show when the number for right-clicks is set to one of its ends.</summary>
    private const int DefaultLot = 8;

    private readonly WGReachRows _rows = new();
    private readonly List<EntityUid> _others = new();
    private readonly List<EntityUid> _othersInView = new();
    private readonly Dictionary<EntityUid, string> _otherNames = new();
    private readonly List<WGReachTarget> _targets = new();
    private readonly List<(WGReachPlaceId Id, string Name, int? Count)> _places = new();

    private bool _playing;
    private float _wait;
    private EntityCoordinates? _spot;
    private WGReachPlaceId _place = WGReachPlaceId.Everything;
    private WGItemKinds _kind;
    private string _search = string.Empty;
    private WGReachPlaceId? _takeTo;
    private WGReachPlaceId? _putTo;
    private WGReachTarget? _target;

    public WGWithinReachWindow? Window { get; private set; }
    public bool IsOpen => Window is { IsOpen: true };
    public WGReachRows Rows => _rows;

    /// <summary>The people and furniture at the spot that are in view, each with a button on top.</summary>
    public IReadOnlyList<EntityUid> Others => _othersInView;

    public override void Initialize()
    {
        base.Initialize();
        _input.SetInputCommand(WGWithinReachKeys.WGOpenWithinReach, InputCmdHandler.FromDelegate(_ => Toggle()));
        _cfg.OnValueChanged(WGWithinReachCVars.View, _ => RefreshNow());
        InitializeDrag();
    }

    public void OnStateEntered(GameplayState state)
    {
        _playing = true;
    }

    public void OnStateExited(GameplayState state)
    {
        _playing = false;
        Close();
        HideTab();
    }

    public void OnSystemLoaded(WGWithinReachSystem system)
    {
        system.PlayerChanged += Close;
    }

    public void OnSystemUnloaded(WGWithinReachSystem system)
    {
        system.PlayerChanged -= Close;
        Close();
        HideTab();
    }

    /// <summary>
    /// Asked by the right-click before it opens its list: whether so much lies there that the window opened in its place.
    /// An active admin keeps the list unless they chose the window. A ghost and whoever chose the classic menu always do, as
    /// does a click on a construction ghost: it is built by a click in the list.
    /// </summary>
    public bool OpensFor(List<EntityUid> entities, MapCoordinates at)
    {
        return !_cfg.GetCVar(WGVerbMenuCVars.Classic) && (!_admin.IsActive() || _cfg.GetCVar(WGWithinReachCVars.ForAdmins)) &&
               !entities.Any(uid => EntityManager.HasComponent<ConstructionGhostComponent>(uid)) && TryOpenPile(entities, at);
    }

    /// <summary>Opens the window for a spot if enough lies there in the player's reach.</summary>
    public bool TryOpenPile(List<EntityUid> entities, MapCoordinates at)
    {
        var least = _cfg.GetCVar(WGWithinReachCVars.Threshold);
        if (least >= WGWithinReachCVars.Never || !_playing || _reach == null ||
            _player.LocalEntity is not { } user || !_reach.MayUse(user) ||
            !entities.Any(uid => EntityManager.HasComponent<ItemComponent>(uid)))
            return false;

        // Counted by the pile and not by what the click hits, which at a pile's edge is a thing or two.

        var spot = _reach.Anchor(user, at);
        _reach.Refresh(user, spot);
        if (_reach.SpotCount < Math.Max(least, 1))
        {
            // An open window goes on showing its own spot.
            if (IsOpen)
                RefreshNow();
            else
                _reach.Forget();
            return false;
        }

        _others.Clear();
        _otherNames.Clear();
        // First, so that no crowd pushes the player's own button out of the row.
        if (entities.Contains(user))
            _others.Add(user);
        _others.AddRange(entities.Where(uid => uid != user && !EntityManager.HasComponent<ItemComponent>(uid)));
        Open(spot);

        // If the window shut again at once, the right-click still gets its list.
        return IsOpen;
    }

    public void Toggle()
    {
        if (IsOpen)
        {
            Close();
            return;
        }

        _others.Clear();
        Open(null);
    }

    /// <summary>Opens the window on a spot, or on everything in reach.</summary>
    public void Open(EntityCoordinates? spot)
    {
        if (!_playing || _reach == null || _player.LocalEntity is not { } user || !_reach.MayUse(user))
            return;

        HideTab();
        _spot = spot;
        _place = spot == null ? WGReachPlaceId.Everything : WGReachPlaceId.Spot;
        _kind = WGItemKinds.None;
        _search = string.Empty;

        var window = EnsureWindow();
        window.Search.SetText(string.Empty);
        window.SetKind(_kind);
        window.Items.ScrollToTop();
        ShowWindow(window);
        Refresh(rebuild: true);
    }

    public void Close()
    {
        Window?.Close();
    }

    private void OnClosed()
    {
        _pinned = false;
        _spot = null;
        _others.Clear();
        _othersInView.Clear();
        _rows.Clear();
        StopDrag();
        HighlightNothing();
        _reach?.Forget();
        _wait = 0;
    }

    private WGWithinReachWindow EnsureWindow()
    {
        if (Window is { Disposed: false } known)
            return known;

        var window = new WGWithinReachWindow();
        window.OnClose += OnClosed;
        window.Search.OnTextChanged += args =>
        {
            _search = args.Text.Trim();
            window.Items.ScrollToTop();
            Refresh(rebuild: true);
        };
        window.PlacePicked += place =>
        {
            _place = place;
            window.Items.ScrollToTop();
            Refresh(rebuild: true);
        };
        window.KindPicked += kind =>
        {
            _kind = _kind == kind ? WGItemKinds.None : kind;
            window.SetKind(_kind);
            window.Items.ScrollToTop();
            Refresh(rebuild: true);
        };
        window.TargetPicked += target =>
        {
            if (_place.Kind == WGReachPlaceKind.Bag)
                _putTo = target.Place;
            else
                _takeTo = target.Place;
            Refresh(rebuild: false);
        };
        window.OtherPicked += OpenMenuOf;
        window.OtherClicked += uid =>
        {
            // The player's own button is also how what they hold is used on them, as their entry in the list is.
            if (uid == _player.LocalEntity && HoldsSomething(uid))
                UIManager.GetUIController<ContextMenu.UI.EntityMenuUIController>().WgClickAsListed(uid);
            else
                OpenMenuOf(uid);
        };
        window.ViewPressed += () => Save(WGWithinReachCVars.View, (int) (ShowsTiles() ? WGReachView.List : WGReachView.Tiles));
        window.MovePressed += MoveOn;
        window.Pin.OnPressed += _ => PinAboveHands();
        window.FullList.OnPressed += _ => OpenFullList();
        window.MorePressed += OpenFullList;
        window.OpenPlace.OnPressed += _ => Request(WGReachAction.Open, Array.Empty<EntityUid>(), _place.Owner);
        window.Send.OnPressed += _ => SendAll();
        window.Belt.OnPressed += _ => FillBelt();
        window.Items.Pressed += OnRowPressed;
        window.Items.DragStarted += StartDrag;
        window.Items.Dropped = EndDrag;
        Window = window;
        return window;
    }

    private void OpenMenuOf(EntityUid uid)
    {
        if (!EntityManager.Deleted(uid))
            UIManager.GetUIController<VerbMenuUIController>().OpenVerbMenu(uid);
    }

    /// <summary>Whether the active hand has something in it. A cyborg's empty gripper has a placeholder, which is nothing.</summary>
    private bool HoldsSomething(EntityUid user)
    {
        return EntityManager.TryGetComponent(user, out HandsComponent? hands) && hands.ActiveHandEntity is { } held &&
               !EntityManager.HasComponent<HandPlaceholderComponent>(held);
    }

    private void Save(CVarDef<int> setting, int value)
    {
        _cfg.SetCVar(setting, value);
        _cfg.SaveToFile();
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (!_playing || _reach == null)
            return;

        _wait -= args.DeltaSeconds;
        if (IsOpen)
        {
            PlaceWindow(Window!);
            UpdateDrag(args.DeltaSeconds);

            // A row that stayed for the pointer goes as soon as the pointer has.
            var held = _held;
            var left = !UpdateHover() && held;
            if (_wait <= 0 || left)
                Refresh(rebuild: false);
            return;
        }

        // Closed by the screen it was on, and not by the player.
        HighlightNothing();
        if (!_cfg.GetCVar(WGWithinReachCVars.CountTab))
        {
            HideTab();
            return;
        }

        if (_wait <= 0)
            RefreshTab();
        PlaceTab();
    }

    private void RefreshNow()
    {
        if (IsOpen)
            Refresh(rebuild: false);
    }

    private void RefreshTab()
    {
        _wait = TabInterval;
        if (_player.LocalEntity is not { } user || !_reach.MayUse(user))
        {
            HideTab();
            return;
        }

        _reach.Refresh(user, null);
        var lot = _cfg.GetCVar(WGWithinReachCVars.Threshold);
        if (lot is <= WGWithinReachCVars.Always or >= WGWithinReachCVars.Never)
            lot = DefaultLot;

        if (_reach.Total >= lot)
            ShowTab(_reach.Total);
        else
            HideTab();
    }

    /// <summary>Looks at what is in reach and shows it.</summary>
    /// <param name="rebuild">Whether the rows are sorted anew even under the pointer, as after a new filter.</param>
    private void Refresh(bool rebuild)
    {
        if (Window is not { IsOpen: true } window)
            return;

        _wait = WindowInterval;
        if (_player.LocalEntity is not { } user || !_reach.MayUse(user))
        {
            Close();
            return;
        }

        if (_spot is { } spot && !_reach.IsSpotNear(user, spot))
        {
            if (Where == WGReachWhere.Pointer)
            {
                Close();
                return;
            }

            _spot = null;
            _others.Clear();
        }

        _reach.Refresh(user, _spot);
        var hold = UpdateHover() && !rebuild;
        ListPlaces();
        _rows.Update(_reach.Things, _place, _kind, _search, hold);
        FindTargets(user);

        ListOthers(user);
        window.SetOthers(_othersInView, EntityManager, user);
        window.SetCount(_reach.Total);
        window.SetView(ShowsTiles());
        window.SetPlaces(_places, _place);
        window.SetTargets(_targets, _target);
        ShowRows(window);
        ShowFoot(window, user);
    }

    /// <summary>
    /// Picks who has a button now. Somebody who went out of view gets it back on their return, unless they come under another
    /// name: the button would tell who they were.
    /// </summary>
    private void ListOthers(EntityUid user)
    {
        for (var i = _others.Count - 1; i >= 0; i--)
        {
            var uid = _others[i];
            if (EntityManager.Deleted(uid))
            {
                _others.RemoveAt(i);
                continue;
            }

            if (!StillShows(user, uid))
                continue;

            var name = Identity.Name(uid, EntityManager);
            if (!_othersInView.Contains(uid) && _otherNames.TryGetValue(uid, out var known) && known != name)
                _others.RemoveAt(i);
            else
                _otherNames[uid] = name;
        }

        _othersInView.Clear();
        _othersInView.AddRange(_others.Where(uid => StillShows(user, uid)));
    }

    /// <summary>
    /// Whether somebody or something at the spot has its button now: not while it is hidden, put away or out of view, as the
    /// right-click list has it.
    /// </summary>
    private bool StillShows(EntityUid user, EntityUid uid)
    {
        if (_reach.IsHidden(user, uid) ||
            (EntityManager.GetComponent<MetaDataComponent>(uid).Flags & MetaDataFlags.InContainer) != 0)
            return false;

        // One that this client was sent nothing of for a while is on no map.
        var at = _transform.GetMapCoordinates(uid);
        if (at.MapId == MapId.Nullspace)
            return false;

        if ((_verbs.WgMenuVisibility(user, at) & MenuVisibility.NoFov) != 0 || _examine.CanExamine(user, uid))
            return true;

        // Something large can be in view where it was clicked and not at its middle.
        return _spot is { } spot && EntityManager.GetComponent<TransformComponent>(uid).Anchored &&
               _examine.CanExamine(user, _transform.ToMapCoordinates(spot), other => other == user || other == uid, uid);
    }

    /// <summary>The column: the spot and everything first, then each place. One that went out of reach is left.</summary>
    private void ListPlaces()
    {
        _places.Clear();
        if (_spot != null)
            _places.Add((WGReachPlaceId.Spot, Loc.GetString("wg-within-reach-place-spot"), _reach.SpotCount));
        _places.Add((WGReachPlaceId.Everything, Loc.GetString("wg-within-reach-place-everything"), _reach.Total));
        _places.Add((WGReachPlaceId.Floor, Loc.GetString("wg-within-reach-place-floor"), _reach.FloorCount));
        foreach (var place in _reach.Places)
        {
            _places.Add((place.Id, NameOf(place), place.Id.Kind == WGReachPlaceKind.Closed ? (int?) null : place.Count));
        }

        if (_places.Any(place => place.Id == _place))
            return;

        // A crate that was opened or shut is another kind of place, but still the one the player looks at.
        var owner = _place.Owner;
        _place = owner.IsValid() && _reach.Places.Find(place => place.Id.Owner == owner) is { } same
            ? same.Id
            : WGReachPlaceId.Everything;
    }

    private string NameOf(WGReachPlace place)
    {
        return place.Number == 1
            ? place.Name
            : Loc.GetString("wg-within-reach-place-numbered", ("name", place.Name), ("number", place.Number));
    }

    /// <summary>
    /// Where things can go from the chosen place: from the world into a bag, and from a bag onto a rack, into a crate or
    /// into another bag.
    /// </summary>
    private void FindTargets(EntityUid user)
    {
        _targets.Clear();
        var fromBag = _place.Kind == WGReachPlaceKind.Bag;
        foreach (var place in _reach.Places)
        {
            var fits = place.Id.Kind switch
            {
                WGReachPlaceKind.Bag => place.Id != _place,
                WGReachPlaceKind.Surface or WGReachPlaceKind.Crate or WGReachPlaceKind.Storage => fromBag,
                _ => false,
            };
            if (fits)
                _targets.Add(new WGReachTarget(place.Id, NameOf(place)));
        }

        _target = null;
        if (_targets.Count == 0)
            return;

        var wanted = fromBag ? _putTo : _takeTo;
        foreach (var target in _targets)
        {
            if (target.Place == wanted)
            {
                _target = target;
                return;
            }

            // Unless the player picked another, what is on the back is the bag.
            if (!fromBag && _target == null && _inventory.InSlotWithFlags(target.Place.Owner, SlotFlags.BACK))
                _target = target;
        }

        _target ??= _targets[0];
    }

    private bool ShowsTiles()
    {
        return (WGReachView) _cfg.GetCVar(WGWithinReachCVars.View) switch
        {
            WGReachView.List => false,
            WGReachView.Tiles => true,
            _ => Where == WGReachWhere.AboveHands,
        };
    }

    private void ShowRows(WGWithinReachWindow window)
    {
        if (_place.Kind == WGReachPlaceKind.Closed)
        {
            var name = _reach.Places.Find(place => place.Id == _place) is { } closed ? NameOf(closed) : string.Empty;
            window.SetMessage(Loc.GetString("wg-within-reach-closed", ("name", name)), canOpen: true);
            return;
        }

        if (_rows.Rows.Count == 0)
        {
            var filtered = _kind != WGItemKinds.None || _search.Length > 0;
            window.SetMessage(Loc.GetString(filtered ? "wg-within-reach-no-match" : "wg-within-reach-empty"), canOpen: false);
            return;
        }

        window.SetMessage(null, canOpen: false);
        var send = _target == null ? null
            : Loc.GetString(_place.Kind == WGReachPlaceKind.Bag ? "wg-within-reach-row-put" : "wg-within-reach-row-bag");
        window.Items.SetRows(_rows.Rows, ShowsTiles(), send);
    }

    private void ShowFoot(WGWithinReachWindow window, EntityUid user)
    {
        var room = string.Empty;
        if (_target is { Place.Kind: WGReachPlaceKind.Bag or WGReachPlaceKind.Storage } target &&
            EntityManager.TryGetComponent(target.Place.Owner, out StorageComponent? storage))
        {
            room = Loc.GetString("wg-within-reach-room",
                ("used", _storage.GetCumulativeItemAreas((target.Place.Owner, storage))),
                ("total", storage.Grid.GetArea()));
        }

        var busy = IsBusy(user);
        var count = _place.Kind == WGReachPlaceKind.Closed ? 0 : _rows.Count;
        var send = busy ? Loc.GetString("wg-within-reach-busy") : SendText(_place.Kind == WGReachPlaceKind.Bag, count);
        window.SetFoot(room, send, !busy && count > 0 && _target != null, FindBelt(user) != null, !busy && _reach.Total > 0);
    }

    /// <summary>What the button for all that is listed says: how many things, and if one run can't take them all, how many of them.</summary>
    public static string SendText(bool put, int count)
    {
        const int most = WGReachRequestEvent.MaxItems;
        return count > most
            ? Loc.GetString(put ? "wg-within-reach-put-part" : "wg-within-reach-take-part", ("part", most), ("count", count))
            : Loc.GetString(put ? "wg-within-reach-put-these" : "wg-within-reach-take-these", ("count", count));
    }

    /// <summary>Whether a run of this player is going on.</summary>
    private bool IsBusy(EntityUid user)
    {
        if (!EntityManager.TryGetComponent(user, out DoAfterComponent? doAfters))
            return false;

        foreach (var doAfter in doAfters.DoAfters.Values)
        {
            if (doAfter.Args.Event is WGReachRunDoAfterEvent && !doAfter.Cancelled && !doAfter.Completed)
                return true;
        }

        return false;
    }

    /// <summary>The worn belt that things belong in, if there is one.</summary>
    private EntityUid? FindBelt(EntityUid user)
    {
        var slots = _inventory.GetSlotEnumerator(user, SlotFlags.BELT);
        while (slots.NextItem(out var belt))
        {
            if (_reach.CanUseStorage(user, belt) && _reach.HasContentsOfItsOwn(belt))
                return belt;
        }

        return null;
    }

    private void OnRowPressed(WGReachRow row, WGReachRowPress press)
    {
        var item = row.Items[0];
        switch (press)
        {
            case WGReachRowPress.Take:
                Request(WGReachAction.Hand, new[] { item });
                break;
            case WGReachRowPress.Send when _target is { } target:
                SendTo(target.Place, new[] { item });
                break;
            case WGReachRowPress.SendAll when _target is { } target:
                SendTo(target.Place, row.Items);
                break;
            case WGReachRowPress.Menu:
                UIManager.GetUIController<VerbMenuUIController>().OpenVerbMenu(item);
                break;
            case WGReachRowPress.Examine:
                _examine.DoExamine(item);
                break;
            case WGReachRowPress.Activate:
            case WGReachRowPress.AltActivate:
                EntityManager.RaisePredictiveEvent(
                    new InteractInventorySlotEvent(EntityManager.GetNetEntity(item), press == WGReachRowPress.AltActivate));
                break;
        }
    }

    /// <summary>Take These, or Put Away: all that the filters leave, in the order of the rows.</summary>
    private void SendAll()
    {
        if (_target is { } target)
            SendTo(target.Place, _rows.Rows.SelectMany(row => row.Items));
    }

    /// <summary>Sends all that belongs in the worn belt to it, from everywhere but the player's bags.</summary>
    private void FillBelt()
    {
        if (_player.LocalEntity is not { } user || FindBelt(user) is not { } belt)
            return;

        // This client can't check every component a belt asks for. What it is sure of goes first, the server sorts the rest.
        var items = _reach.Things
            .Where(thing => thing.Place.Kind != WGReachPlaceKind.Bag)
            .OrderByDescending(thing => _reach.BelongsIn(belt, thing.Uid))
            .Select(thing => thing.Uid);
        Request(WGReachAction.Fill, items, belt);
    }

    private void SendTo(WGReachPlaceId place, IEnumerable<EntityUid> items)
    {
        switch (place.Kind)
        {
            case WGReachPlaceKind.Bag:
            case WGReachPlaceKind.Storage:
                Request(WGReachAction.Store, items, place.Owner);
                break;
            case WGReachPlaceKind.Surface:
            case WGReachPlaceKind.Crate:
                Request(WGReachAction.Place, items, place.Owner);
                break;
            case WGReachPlaceKind.Floor when _player.LocalEntity is { } user:
                Request(WGReachAction.Drop, items, at: EntityManager.GetComponent<TransformComponent>(user).Coordinates);
                break;
        }
    }

    private void Request(WGReachAction action, IEnumerable<EntityUid> items, EntityUid? target = null, string? hand = null,
        EntityCoordinates? at = null)
    {
        var sent = items
            .Where(uid => !EntityManager.Deleted(uid) && !EntityManager.IsClientSide(uid))
            .Take(WGReachRequestEvent.MaxItems)
            .Select(uid => EntityManager.GetNetEntity(uid))
            .ToList();
        if (sent.Count == 0 && action != WGReachAction.Open || target is { } to && EntityManager.Deleted(to))
            return;

        EntityManager.RaisePredictiveEvent(new WGReachRequestEvent(action, sent, EntityManager.GetNetEntity(target), hand,
            EntityManager.GetNetCoordinates(at)));

        // Looked at again soon, but not now: what was just taken moves with the next tick.
        _wait = MathF.Min(_wait, 0.1f);
    }

    /// <summary>Today's right-click list for the spot, for what the window doesn't show.</summary>
    private void OpenFullList()
    {
        if (_player.LocalEntity is not { } user)
            return;

        var at = _spot is { } spot ? _transform.ToMapCoordinates(spot) : _transform.GetMapCoordinates(user);
        if (_verbs.TryGetEntityMenuEntities(at, out var entities))
            UIManager.GetUIController<ContextMenu.UI.EntityMenuUIController>().OpenRootMenu(entities, at);
    }

    private Color Accent()
    {
        return WolfgateSkins.Get(_cfg.GetCVar(WolfgateCVars.UiStyle)).Accent;
    }
}
