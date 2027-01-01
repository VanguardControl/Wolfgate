using System.Linq;
using System.Numerics;
using Content.Client._WG.Administration.UI.SpawnOutfit;
using Content.Client._WG.AHelpTickets;
using Content.Client._WG.Inspector;
using Content.Client._WG.PlayerPanel.Inventory;
using Content.Shared._WG.PlayerPanel;
using Content.Shared._WG.PlayerPanel.Inventory;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.PlayerPanel.Sections;

/// <summary>
/// The Inventory tab: a figure with every slot and hand on the left, what is picked and everything they carry on the
/// right. Things move by drag, or with the buttons of the picked one.
/// </summary>
public sealed partial class WGInventoryControl : WGPlayerPanelSectionControl
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    /// <summary>The list never shows fewer rows than this; the page scrolls instead.</summary>
    private const int ListMin = 7;

    /// <summary>How long after the last key a search is sent, in seconds.</summary>
    private const float SearchDelay = 0.25f;

    private readonly List<WGCarriedOpened> _open = new();
    private readonly List<(WGCarriedPlace Place, WGCarriedTile Tile)> _tiles = new();
    private readonly WGCarriedFigure _figure = new();
    private readonly WrapContainer _hands = new() { SeparationOverride = (int) WGCarriedTile.Gap, CrossSeparationOverride = (int) WGCarriedTile.Gap };
    private readonly WrapContainer _parts = new() { SeparationOverride = (int) WGCarriedTile.Gap, CrossSeparationOverride = (int) WGCarriedTile.Gap };
    private readonly Label _partsCaption = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Small);
    private readonly WGCarriedTile _floorTile = new(new WGCarriedDrop(new WGCarriedPlace(WGCarriedKind.Floor)), "shoe-prints");
    private readonly WGCarriedTile _youTile = new(new WGCarriedDrop(null), "hand-holding");
    private readonly LineEdit _search = new() { HorizontalExpand = true, SetHeight = WGPlayerPanelSizes.Button, MinWidth = WGPlayerPanelSizes.SearchMin };

    private WGCarriedLooks _looks = default!;
    private WGCarriedList _list = default!;
    private WGCarriedPicked _picked = default!;
    private BoxContainer _left = default!;
    private BoxContainer _right = default!;
    private WGPanelBlock _bags = default!;
    private Control _wearSaved = default!;
    private Button _wearSavedButton = default!;
    private Button _dress = default!;
    private Button _loadout = default!;
    private WGCarriedData? _data;
    private ScrollContainer? _page;

    /// <summary>How many things on the floor are asked for; 0 while that is closed.</summary>
    private int _floor;
    private float? _searchIn;

    /// <summary>What is picked: a tile's place, or a thing in the list.</summary>
    private WGCarriedPlace? _place;
    private NetEntity? _thing;

    /// <summary>Windows that ask something about the player who is open, closed when that changes.</summary>
    private readonly List<BaseWindow> _asking = new();

    public override string Id => WGCarriedIds.Section;

    /// <summary>The parts, for tests.</summary>
    public IReadOnlyList<(WGCarriedPlace Place, WGCarriedTile Tile)> Tiles => _tiles;
    public WGCarriedList List => _list;
    public WGCarriedPicked Picked => _picked;

    protected override void Build()
    {
        _looks = new WGCarriedLooks(_entMan, _prototypes);
        _list = new WGCarriedList(_looks) { SetHeight = ListMin * WGCarriedList.RowHeight };
        _list.OnPressed += PressedRow;
        _list.OnGrabbed += item => Grab(item);
        _list.OnLetGo += LetGo;

        _floorTile.ToolTip = Loc.GetString("wg-player-panel-inventory-floor-tooltip");
        _floorTile.OnPressed += _ => Pick(new WGCarriedPlace(WGCarriedKind.Floor), null);
        _youTile.ToolTip = Loc.GetString("wg-player-panel-inventory-you-tooltip");

        _search.PlaceHolder = Loc.GetString("wg-player-panel-inventory-search");
        _search.OnTextChanged += args => _searchIn = args.Text.Trim().Length == 0 ? 0 : SearchDelay;

        _picked = new WGCarriedPicked(_looks, new[]
        {
            ActionButton(WGCarriedIds.Move, "arrow-down", () => _thing is { } item ? new WGCarriedMoveArgs(item, new WGCarriedPlace(WGCarriedKind.Floor)) : null,
                text: Loc.GetString("wg-player-panel-inventory-to-floor")),
            ActionButton(WGCarriedIds.Take, "hand-holding", ThingArgs, Loc.GetString("wg-player-panel-inventory-take-tooltip")),
            ActionButton(WGCarriedIds.ForceOff, "hand-fist", ThingArgs, Loc.GetString("wg-player-panel-inventory-force-tooltip")),
            MakeButton(Loc.GetString("wg-player-panel-inventory-give"), null, _ => AskForThing(), "plus"),
            MakeButton(Loc.GetString("wg-player-panel-inventory-put-in"), null, _ => AskForThing(true), "plus"),
            ActionButton(WGCarriedIds.Charge, "bolt"),
            MakeButton(Loc.GetString("wg-player-panel-inspect"), null, _ => Inspect(), "magnifying-glass"),
            ActionButton(WGCarriedIds.Delete, "trash", ThingArgs),
        });

        _wearSavedButton = ActionButton(WGCarriedIds.WearOutfit, "clock-rotate-left", wide: true);
        _wearSaved = new Control { Children = { _wearSavedButton }, Visible = false };
        var outfits = WGPlayerPanelParts.Stack(2);
        _dress = MakeButton(Loc.GetString("wg-player-panel-inventory-dress"), null, _ => AskForOutfit(), "user-tie", wide: true);
        _loadout = MakeButton(Loc.GetString("wg-player-panel-inventory-loadout"), null, _ => AskForLoadout(), "suitcase",
            Loc.GetString("wg-player-panel-inventory-loadout-tooltip"), true);
        outfits.AddChild(_dress);
        outfits.AddChild(_loadout);
        outfits.AddChild(ActionButton(WGCarriedIds.Strip, "box-archive", toolTip: Loc.GetString("wg-player-panel-inventory-strip-tooltip"), wide: true));
        outfits.AddChild(ActionButton(WGCarriedIds.SaveOutfit, "floppy-disk", toolTip: Loc.GetString("wg-player-panel-inventory-save-tooltip"), wide: true));
        outfits.AddChild(_wearSaved);
        foreach (var button in outfits.Children.OfType<Button>().Append(_wearSavedButton))
        {
            WGPanelToolTip.Use(button, false);
        }

        _left = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 6, SetWidth = LeftWidth, VerticalAlignment = VAlignment.Top };
        foreach (var control in new Control[] { _figure, _partsCaption, _parts, _hands, outfits })
        {
            _left.AddChild(control);
        }

        _bags = new WGPanelBlock(Loc.GetString("wg-player-panel-inventory-heading-carried"), WGPlayerPanelSizes.SearchMax, _search);
        _bags.AddChild(_list);
        _right = WGPlayerPanelParts.Stack(WGPlayerPanelSizes.BlockGap);
        _right.VerticalAlignment = VAlignment.Top;
        _right.AddChild(_picked);
        AddChild(new WGPanelTextRow(16, _right, _left, _right));
        ShowPicked();
    }

    /// <summary>Four tiles and the gaps between them.</summary>
    private const float LeftWidth = 4 * WGCarriedTile.Side + 3 * WGCarriedTile.Gap;

    private WGPlayerPanelArgs? ThingArgs() => _thing is { } item ? new WGCarriedItemArgs(item) : null;

    protected override void WidthChanged()
    {
        // The list stands beside the figure with room, and under it without.
        _bags.Orphan();
        if (Wide)
            _right.AddChild(_bags);
        else
            AddChild(_bags);
    }

    protected override void SubjectChanged()
    {
        _open.Clear();
        _floor = 0;
        _searchIn = null;
        _search.Text = string.Empty;
        _place = null;
        _thing = null;
        EndDrag();
        CloseAsking();
    }

    protected override void ViewChanged()
    {
        WGPlayerPanelParts.SetOff(_dress, !Allowed(WGCarriedIds.Dress));
        _dress.ToolTip = Reason(WGCarriedIds.Dress) ?? Loc.GetString("wg-player-panel-inventory-dress-tooltip");
        // The loadout's window is the ticket panel's, for those who may answer the player.
        _loadout.Visible = View.Sections.Any(section => section.Id == "Assist");
        ShowOutfit();
        ShowPicked();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        EndDrag();
        CloseAsking();
    }

    protected override void Show(WGPlayerPanelData data)
    {
        if (data is not WGCarriedData carried)
            return;

        _data = carried;
        ShowTiles(carried);
        ShowOutfit();
        // A picked slot stays picked whatever is in it now, and a thing for as long as it is there.
        var before = _thing;
        if (_place != null && _place.Kind != WGCarriedKind.Floor)
            _thing = SpotOf(_place)?.Item?.Uid;
        else if (_thing is { } thing && ItemOf(thing) == null)
            _thing = null;

        // A first press was meant for what was there then.
        if (_thing != before)
            Disarm(_picked);

        ShowRows();
        ShowPicked();
    }

    /// <summary>Offers the saved outfit, if there is one.</summary>
    private void ShowOutfit()
    {
        _wearSaved.Visible = _data?.Outfit != null;
        if (_data?.Outfit is { } outfit)
        {
            _wearSavedButton.ToolTip = Reason(WGCarriedIds.WearOutfit) ?? Loc.GetString("wg-player-panel-inventory-wear-tooltip",
                ("by", outfit.By), ("time", outfit.At.ToString("hh\\:mm\\:ss")), ("count", outfit.Pieces));
        }
    }

    #region Figure

    private void ShowTiles(WGCarriedData data)
    {
        // The parts of a cyborg have an empty place more for the next module.
        var spots = data.Spots.ToList();
        var modules = spots.Count(spot => spot.Place.Kind == WGCarriedKind.Module);
        if (data.Cyborg && modules < data.MaxModules)
        {
            spots.Insert(spots.FindLastIndex(spot => spot.Place.Kind is WGCarriedKind.Module or WGCarriedKind.Hand or WGCarriedKind.Slot) + 1,
                new WGCarriedSpot(new WGCarriedPlace(WGCarriedKind.Module), Loc.GetString("wg-player-panel-inventory-free-module"), string.Empty, default, default, null));
        }

        if (!_tiles.Select(tile => tile.Place).SequenceEqual(spots.Select(spot => spot.Place)))
        {
            _tiles.Clear();
            _hands.RemoveAllChildren();
            _parts.RemoveAllChildren();
            foreach (var spot in spots)
            {
                var tile = MakeTile(spot);
                _tiles.Add((spot.Place, tile));
                if (spot.Place.Kind == WGCarriedKind.Hand)
                    _hands.AddChild(tile);
                else if (spot.Place.Kind != WGCarriedKind.Slot)
                    _parts.AddChild(tile);
            }

            _figure.Fill(_tiles.Zip(spots).Where(pair => pair.First.Place.Kind == WGCarriedKind.Slot).Select(pair => ((Control) pair.First.Tile, pair.Second.Cell)));
            _hands.AddChild(_floorTile);
            _hands.AddChild(_youTile);
        }

        for (var i = 0; i < spots.Count; i++)
        {
            _tiles[i].Tile.Display(spots[i], _looks);
        }

        _partsCaption.Visible = data.Cyborg;
        _parts.Visible = data.Cyborg;
        _partsCaption.Text = data.Charge is { } charge
            ? Loc.GetString("wg-player-panel-inventory-parts-charged", ("count", modules), ("max", data.MaxModules), ("charge", charge))
            : Loc.GetString("wg-player-panel-inventory-parts", ("count", modules), ("max", data.MaxModules));
    }

    private WGCarriedTile MakeTile(WGCarriedSpot spot)
    {
        var icon = spot.Place.Kind switch
        {
            WGCarriedKind.Hand => "hand",
            WGCarriedKind.Module => "plus",
            WGCarriedKind.Cell => "battery-empty",
            WGCarriedKind.Brain => "brain",
            _ => null,
        };
        var tile = new WGCarriedTile(new WGCarriedDrop(spot.Place), icon);
        tile.OnPressed += _ =>
        {
            if (tile.Spot is { } shown)
                Pick(shown.Place, shown.Item?.Uid);
        };
        tile.OnKeyBindDown += args =>
        {
            if (args.Function == EngineKeyFunctions.UIClick && tile.Spot?.Item is { } item)
                Grab(item);
        };
        tile.OnKeyBindUp += args =>
        {
            if (args.Function == EngineKeyFunctions.UIClick)
                LetGo(args);
        };
        return tile;
    }

    #endregion

    #region List

    private void ShowRows()
    {
        if (_data == null)
            return;

        var rows = new List<WGCarriedRow>();
        if (_search.Text.Trim().Length > 0)
        {
            if (_data.Search.Length > 0)
                AddHits(rows, _data);
            else
                rows.Add(Words(0, Loc.GetString("wg-player-panel-loading")));
        }
        else
        {
            AddBags(rows, _data);
        }

        _list.SetRows(rows, _thing);
        MarkTiles();
    }

    private void AddHits(List<WGCarriedRow> rows, WGCarriedData data)
    {
        foreach (var hit in data.Hits)
        {
            rows.Add(new WGCarriedRow(0, hit.Item, _looks.Title(hit.Item), hit.Path, DropInto(hit.Item)));
        }

        if (data.HitsTotal == 0)
            rows.Add(Words(0, Loc.GetString("wg-player-panel-inventory-no-hits")));
        else if (data.HitsTotal > data.Hits.Count)
            rows.Add(Words(0, Loc.GetString("wg-player-panel-inventory-more-hits", ("count", data.HitsTotal - data.Hits.Count))));
    }

    private void AddBags(List<WGCarriedRow> rows, WGCarriedData data)
    {
        foreach (var spot in data.Spots)
        {
            // What holds nothing is on the figure already.
            if (spot.Item is { } worn && (worn.Holds || worn.Inside > 0))
                AddThing(rows, data, worn, 0, spot.Name, null);
        }

        foreach (var implant in data.Implants)
        {
            AddThing(rows, data, implant, 0, Loc.GetString("wg-player-panel-inventory-place-implant"), null);
        }

        rows.Add(new WGCarriedRow(0, null, Loc.GetString("wg-player-panel-inventory-floor"), data.Floor == null || _floor == 0 ? string.Empty : data.Floor.Total.ToString(),
            new WGCarriedDrop(new WGCarriedPlace(WGCarriedKind.Floor)), true, _floor > 0, true));
        if (_floor > 0)
            AddBranch(rows, data, data.Floor, 1, NetEntity.Invalid);
    }

    private void AddThing(List<WGCarriedRow> rows, WGCarriedData data, WGCarriedItem item, int depth, string where, WGCarriedDrop? around)
    {
        var opens = item.Inside > 0;
        var open = opens && _open.Any(opened => opened.Holder == item.Uid);
        var detail = opens
            ? where.Length > 0 ? Loc.GetString("wg-player-panel-inventory-detail", ("place", where), ("count", item.Inside)) : Count(item.Inside)
            : where;
        rows.Add(new WGCarriedRow(depth, item, _looks.Title(item), detail, DropInto(item) ?? around, opens, open));
        if (open)
            AddBranch(rows, data, data.Open.Find(branch => branch.Holder == item.Uid), depth + 1, item.Uid);
    }

    private void AddBranch(List<WGCarriedRow> rows, WGCarriedData data, WGCarriedBranch? branch, int depth, NetEntity holder)
    {
        if (branch == null)
        {
            rows.Add(Words(depth, Loc.GetString("wg-player-panel-loading")));
            return;
        }

        // Dropped between the things in a bag, something goes into the bag.
        var around = new WGCarriedDrop(holder.IsValid() ? new WGCarriedPlace(WGCarriedKind.Inside, string.Empty, holder) : new WGCarriedPlace(WGCarriedKind.Floor));
        foreach (var item in branch.Items)
        {
            AddThing(rows, data, item, depth, string.Empty, around);
        }

        if (branch.Total == 0)
            rows.Add(Words(depth, Loc.GetString("wg-player-panel-inventory-nothing")));
        else if (branch.Total > branch.Items.Count && branch.Items.Count >= WGCarriedLook.MaxRows)
            rows.Add(Words(depth, Loc.GetString("wg-player-panel-inventory-more-not-listed", ("count", branch.Total - branch.Items.Count))));
        else if (branch.Total > branch.Items.Count)
            rows.Add(new WGCarriedRow(depth, null, Loc.GetString("wg-player-panel-inventory-more", ("count", branch.Total - branch.Items.Count)), string.Empty, around, More: holder));
    }

    private static WGCarriedRow Words(int depth, string text) => new(depth, null, text, string.Empty, null);

    private static string Count(int things) => Loc.GetString("wg-player-panel-inventory-count", ("count", things));

    private static WGCarriedDrop? DropInto(WGCarriedItem item)
    {
        return item.Holds ? new WGCarriedDrop(new WGCarriedPlace(WGCarriedKind.Inside, string.Empty, item.Uid)) : null;
    }

    private void PressedRow(WGCarriedRow row, bool arrow)
    {
        if (row.More is { } holder)
        {
            if (!holder.IsValid())
            {
                _floor += WGCarriedLook.RowStep;
            }
            else
            {
                var at = _open.FindIndex(opened => opened.Holder == holder);
                if (at >= 0)
                    _open[at] = _open[at] with { Rows = _open[at].Rows + WGCarriedLook.RowStep };
            }

            SendLook();
            return;
        }

        if (row.Floor)
        {
            if (!arrow)
                Pick(new WGCarriedPlace(WGCarriedKind.Floor), null);

            _floor = _floor > 0 ? 0 : WGCarriedLook.RowStep;
            ShowRows();
            SendLook();
            return;
        }

        if (row.Item is not { } item)
            return;

        if (!arrow)
        {
            Pick(null, item.Uid);
            return;
        }

        if (_open.RemoveAll(opened => opened.Holder == item.Uid) == 0)
        {
            // The server answers for so many; the one opened first closes.
            if (_open.Count >= WGCarriedLook.MaxOpen)
                _open.RemoveAt(0);

            _open.Add(new WGCarriedOpened(item.Uid, WGCarriedLook.RowStep));
        }

        ShowRows();
        SendLook();
    }

    /// <summary>Searches as if it had been typed.</summary>
    public void Search(string text)
    {
        _search.Text = text;
        _searchIn = null;
        ShowRows();
        SendLook();
    }

    private void SendLook()
    {
        Look(new WGCarriedLook { Open = _open.ToList(), Floor = _floor, Search = _search.Text.Trim() });
    }

    #endregion

    #region Picked

    /// <summary>Picks a place, a thing in the list, or both.</summary>
    public void Pick(WGCarriedPlace? place, NetEntity? thing)
    {
        if (_place != place || _thing != thing)
            Disarm(_picked);

        _place = place;
        _thing = thing;
        ShowRows();
        ShowPicked();
    }

    private WGCarriedSpot? SpotOf(WGCarriedPlace place)
    {
        // The modules of a cyborg share one place, so what is picked tells them apart.
        var spots = _data?.Spots.Where(spot => spot.Place == place).ToList();
        return spots?.Find(spot => spot.Item?.Uid == _thing) ?? (place.Kind == WGCarriedKind.Module ? null : spots?.FirstOrDefault());
    }

    private WGCarriedItem? ItemOf(NetEntity uid)
    {
        if (_data == null)
            return null;

        return _data.Spots.Select(spot => spot.Item)
            .Concat(_data.Implants)
            .Concat(_data.Open.SelectMany(branch => branch.Items))
            .Concat(_data.Floor?.Items ?? Enumerable.Empty<WGCarriedItem>())
            .Concat(_data.Hits.Select(hit => hit.Item))
            .FirstOrDefault(item => item?.Uid == uid);
    }

    private void MarkTiles()
    {
        foreach (var (place, tile) in _tiles)
        {
            tile.SetPicked(_place == place && tile.Spot?.Item?.Uid == _thing || _thing != null && tile.Spot?.Item?.Uid == _thing);
        }

        _floorTile.SetPicked(_place is { Kind: WGCarriedKind.Floor });
    }

    private void ShowPicked()
    {
        var item = _thing is { } thing ? ItemOf(thing) : null;
        var spot = _place is { } place ? SpotOf(place) : null;
        var floor = _place is { Kind: WGCarriedKind.Floor };
        var where = floor
            ? Loc.GetString("wg-player-panel-inventory-floor")
            : spot?.Name ?? (_place is { Kind: WGCarriedKind.Module }
                ? Loc.GetString("wg-player-panel-inventory-free-module")
                // What the search found says where it is.
                : _data?.Hits.Find(hit => hit.Item.Uid == _thing)?.Path ?? string.Empty);
        _picked.Display(item, where, Loc.GetString(floor ? "wg-player-panel-inventory-floor-note" : "wg-player-panel-inventory-empty"));

        var free = item is { Held: null };
        _picked.Offer(WGCarriedButton.ToFloor, free && !OnFloor(item));
        _picked.Offer(WGCarriedButton.Take, free);
        _picked.Offer(WGCarriedButton.ForceOff, item is { Held: not null, Never: false });
        // Something new for a slot takes the place of what is there. For the floor there is always room.
        _picked.Offer(WGCarriedButton.Give, _place is { Kind: not (WGCarriedKind.Brain or WGCarriedKind.Implant) } && (item == null || item.Held == null && _place.Kind != WGCarriedKind.Module));
        _picked.Offer(WGCarriedButton.PutIn, item is { Holds: true });
        _picked.Offer(WGCarriedButton.Charge, spot?.Place.Kind == WGCarriedKind.Cell && item != null);
        _picked.Offer(WGCarriedButton.Inspect, item != null && Allowed("Inspect", WGPlayerPanelIds.Header));
        _picked.Offer(WGCarriedButton.Delete, item is { Never: false });
        _picked.Rename(WGCarriedButton.Give, Loc.GetString(item == null ? "wg-player-panel-inventory-give" : "wg-player-panel-inventory-swap"));
        foreach (var give in new[] { WGCarriedButton.Give, WGCarriedButton.PutIn })
        {
            _picked.SetOff(give, !Allowed(WGCarriedIds.Give), Reason(WGCarriedIds.Give));
        }
    }

    private bool OnFloor(WGCarriedItem? item)
    {
        return item != null && (_data?.Floor?.Items.Any(lying => lying.Uid == item.Uid) ?? false);
    }

    private void Inspect()
    {
        if (_thing is { } thing)
            _entMan.System<WGInspectorSystem>().Open(thing);
    }

    #endregion

    #region Asking

    /// <summary>Opens the list of things to pick from, for the picked place or for the inside of the picked thing.</summary>
    private void AskForThing(bool inside = false)
    {
        var place = inside
            ? _thing is { } holder ? new WGCarriedPlace(WGCarriedKind.Inside, string.Empty, holder) : null
            : _place;
        if (place == null)
            return;

        var spot = inside ? null : SpotOf(place);
        var fits = spot?.Fits ?? default;
        var choices = _prototypes.EnumeratePrototypes<EntityPrototype>()
            .Where(prototype => WGCarriedRules.CanGive(prototype, _factory)
                                && !prototype.HideSpawnMenu
                                && WGCarriedRules.CouldGo(prototype, place.Kind, fits, _factory, _prototypes))
            .Select(prototype => new WGInspectorChoice(prototype.ID, prototype.Name, prototype))
            .ToList();
        var name = inside && _thing is { } into && ItemOf(into) is { } item ? _looks.NameOf(item)
            : place.Kind == WGCarriedKind.Floor ? Loc.GetString("wg-player-panel-inventory-floor")
            : spot?.Name ?? Loc.GetString("wg-player-panel-inventory-free-module");
        Ask(new WGInspectorPicker(Loc.GetString("wg-player-panel-inventory-pick-title", ("place", name)), choices,
            id => Run(WGCarriedIds.Give, new WGCarriedGiveArgs(id, place))));
    }

    private void AskForOutfit()
    {
        var menu = new SpawnOutfitMenu(OutfitMenuMode.Pick)
        {
            Title = Loc.GetString("wg-player-panel-inventory-dress"),
            ConfirmText = Loc.GetString("wg-player-panel-inventory-dress-confirm"),
        };
        menu.OnPicked += gear => Run(WGCarriedIds.Dress, new WGPlayerPanelTextArgs(gear));
        Ask(menu);
    }

    private void AskForLoadout()
    {
        Ask(WGLoadoutGrantWindow.Open(_entMan, View.User, View.Username));
    }

    private void Ask(BaseWindow window)
    {
        CloseAsking();
        _asking.Add(window);
        if (!window.IsOpen)
            window.OpenCentered();
    }

    private void CloseAsking()
    {
        foreach (var window in _asking.ToList())
        {
            window.Close();
        }

        _asking.Clear();
    }

    #endregion

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_searchIn is { } wait)
        {
            _searchIn = wait - args.DeltaSeconds;
            if (_searchIn <= 0)
            {
                _searchIn = null;
                ShowRows();
                SendLook();
            }
        }

        UpdateDrag();
        FitList();
    }

    /// <summary>Gives the list what the page has left, so picking something in a long one doesn't scroll its buttons away.</summary>
    private void FitList()
    {
        for (var parent = Parent; _page == null && parent != null; parent = parent.Parent)
        {
            _page = parent as ScrollContainer;
        }

        if (_page == null || !IsArrangeValid || !_list.IsArrangeValid)
            return;

        var above = _list.GlobalPosition.Y - GlobalPosition.Y;
        var room = _page.Height - 2 * WGPlayerPanelSizes.PagePadding - above;
        // Whole rows, so none is cut at the end.
        var height = Math.Max(ListMin, (int) (room / WGCarriedList.RowHeight)) * WGCarriedList.RowHeight;
        if (!MathHelper.CloseTo(_list.SetHeight, height))
            _list.SetHeight = height;
    }
}
