using System.Linq;
using System.Numerics;
using Content.Client._WG.Performance;
using Content.Client._WG.ShipAdmin;
using Content.Client._WG.UserInterface.Controls;
using Content.Client._WG.VgContracts;
using Content.Client.Shuttles.Systems;
using Content.Client.Shuttles.UI;
using Content.Client.UserInterface.Controls;
using Content.Client.Viewport;
using Content.Shared._NF.Bank;
using Content.Shared._WG.SearchDrone;
using Content.Shared.Shuttles.Components;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.SearchDrone;

/// <summary>The search drone console's window. Its state comes as a message to this viewer alone.</summary>
public sealed class WGSearchDroneBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private WGSearchDroneWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGSearchDroneWindow>();
        _window.SetInfoFromEntity(EntMan, Owner);
        _window.OnBuy += (drone, target, person) => SendMessage(new WGSearchDroneBuyMessage(drone, target, person));
        _window.OnOption += (id, option, on) => SendMessage(new WGSearchDroneOptionMessage(id, option, on));
        _window.OnCamera += id => SendMessage(new WGSearchDroneCameraMessage(id));
        _window.OnDestroy += id => SendMessage(new WGSearchDroneDestroyMessage(id));
        SendMessage(new WGSearchDroneRefreshMessage());
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        switch (message)
        {
            case WGSearchDroneStateMessage state:
                _window?.UpdateState(state);
                break;
            case WGSearchDroneTargetsMessage targets:
                _window?.UpdateTargets(targets.Targets);
                break;
        }
    }
}

/// <summary>
/// The console's window: on the left a target and the drones on sale, or what a drone's camera sees. On the right the
/// drones the Group owns, the toggles of the one picked, and the latest sightings.
/// </summary>
public sealed partial class WGSearchDroneWindow : FancyWindow
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    /// <summary>The metres the camera shows from the drone to its edge at the closest, and at the furthest.</summary>
    private const float MinReach = 4f;
    private const float MaxReach = 1000f;

    /// <summary>The furthest it shows a picture. The server sends nothing past it, so further out it shows shapes, as radar does.</summary>
    private const float PictureReach = 22.5f;

    /// <summary>The picture's size in pixels.</summary>
    private const int PictureSize = 480;

    private static readonly Color Band = Color.FromHex("#4a1212");
    private static readonly Color Panel = Color.FromHex("#1b1b21");
    private static readonly Color Dim = Color.FromHex("#9aa4b1");
    private static readonly Color Warn = Color.FromHex("#e0a33a");

    /// <summary>The toggles as the window groups them.</summary>
    private static readonly (string Heading, WGSearchDroneOptions[] Options)[] Groups =
    {
        ("wg-search-drone-group-search",
            new[] { WGSearchDroneOptions.Pause, WGSearchDroneOptions.StayCentral, WGSearchDroneOptions.QuietFlight }),
        ("wg-search-drone-group-find",
            new[] { WGSearchDroneOptions.Shadow, WGSearchDroneOptions.RetireOnFind, WGSearchDroneOptions.RadioCall }),
    };

    public event Action<EntProtoId, string, bool>? OnBuy;
    public event Action<int, WGSearchDroneOptions, bool>? OnOption;
    public event Action<int?>? OnCamera;
    public event Action<int>? OnDestroy;

    private readonly Label _places = new() { HorizontalExpand = true, StyleClasses = { "LabelHeading" } };
    private readonly Label _balance = new() { VerticalAlignment = VAlignment.Center };
    private readonly Button _ship;
    private readonly Button _person;
    private readonly WGShipAdminDropdown _picker = new() { HorizontalExpand = true };
    private readonly Label _note = new() { FontColorOverride = Warn, Visible = false };
    private readonly BoxContainer _offers = VgStyle.Column(6);
    private readonly BoxContainer _drones = VgStyle.Column(4);
    private readonly BoxContainer _toggles = VgStyle.Column(2);
    private readonly BoxContainer _buying = VgStyle.Column(6);
    private readonly BoxContainer _watching = VgStyle.Column(6);
    private readonly Label _watched = new() { ClipText = true, StyleClasses = { "LabelHeading" } };
    private readonly Label _where = new() { HorizontalAlignment = HAlignment.Center };
    private readonly Control _screen = new() { VerticalExpand = true };
    private readonly ScalingViewport _picture = new() { ViewportSize = new Vector2i(PictureSize, PictureSize), MouseFilter = MouseFilterMode.Ignore };
    private readonly WGSearchDroneChart _chart = new(MinReach, MaxReach, PictureReach);
    private readonly FixedEye _noPicture = new();
    private readonly Button _camera;
    private readonly WGWarnButton _destroy;
    private readonly Label _noDrones;
    private readonly Label _noSightings;
    private readonly BoxContainer _sightings = VgStyle.Column(4);

    private readonly List<(WGSearchDroneOffer Offer, Button Buy)> _rows = new();
    private readonly Dictionary<WGSearchDroneOptions, CheckBox> _boxes = new();
    private List<WGSearchDroneRow> _listed = new();
    private List<WGSearchDroneSighting> _found = new();
    private List<WGSearchDroneTarget> _targets = new();
    private List<WGSearchDroneTarget> _shown = new();
    private WGSearchDroneStateMessage? _state;
    private bool _people;
    private int? _picked;
    private float _reach = PictureReach;

    /// <summary>Whether the last press on the camera button turned it off.</summary>
    private bool _cameraOff;

    public WGSearchDroneWindow()
    {
        IoCManager.InjectDependencies(this);
        SetSize = new Vector2(820, 640);
        MinSize = new Vector2(750, 480);

        // No ButtonGroup here or for the drones, as a button leaves its group when the window is popped out.
        _ship = new Button { Text = Loc.GetString("wg-search-drone-kind-ship"), ToggleMode = true, Pressed = true, HorizontalExpand = true, StyleClasses = { "OpenRight" } };
        _person = new Button { Text = Loc.GetString("wg-search-drone-kind-person"), ToggleMode = true, HorizontalExpand = true, StyleClasses = { "OpenLeft" } };
        _ship.OnPressed += _ => SwitchKind(false);
        _person.OnPressed += _ => SwitchKind(true);
        _picker.OnItemSelected += _ => RefreshOffers();
        foreach (var label in _picker.Children.SelectMany(child => child.Children).OfType<Label>())
        {
            label.ClipText = true; // or a long name pushes the other column out of the window
        }

        _noDrones = new Label { Text = Loc.GetString("wg-search-drone-none"), FontColorOverride = Dim };
        _noSightings = new Label { Text = Loc.GetString("wg-search-drone-no-sightings"), FontColorOverride = Dim };
        _camera = new Button
        {
            Text = Loc.GetString("wg-search-drone-camera"),
            ToolTip = Loc.GetString("wg-search-drone-camera-tooltip"),
            ToggleMode = true,
        };
        _camera.OnToggled += args =>
        {
            _cameraOff = !args.Pressed;
            OnCamera?.Invoke(args.Pressed ? _picked : null);
        };
        _destroy = new WGWarnButton
        {
            Text = Loc.GetString("wg-search-drone-destroy"),
            Warning = Loc.GetString("wg-search-drone-destroy-warning"),
        };
        _destroy.OnConfirmed += _ =>
        {
            if (_picked is { } id)
                OnDestroy?.Invoke(id);
        };
        BuildToggles();

        var band = new PanelContainer { PanelOverride = new StyleBoxFlat(Band) { BorderColor = VgStyle.Viper, BorderThickness = new Thickness(0, 0, 0, 2) } };
        band.AddChild(Row(_places, _balance));

        _buying.SizeFlagsStretchRatio = 5;
        _buying.AddChild(Heading("wg-search-drone-buy-heading"));
        _buying.AddChild(Row(_ship, _person));
        _buying.AddChild(_picker);
        _buying.AddChild(_note);
        _buying.AddChild(_offers);

        _watching.SizeFlagsStretchRatio = 5;
        _watching.Visible = false;
        _watching.AddChild(_watched);
        _screen.AddChild(_picture);
        _screen.AddChild(_chart);
        _watching.AddChild(_screen);
        _watching.AddChild(_where);

        var owned = VgStyle.Column(6);
        owned.SizeFlagsStretchRatio = 6;
        owned.AddChild(Heading("wg-search-drone-owned-heading"));
        owned.AddChild(_noDrones);
        owned.AddChild(_drones);
        owned.AddChild(_toggles);
        owned.AddChild(Heading("wg-search-drone-sightings-heading"));
        owned.AddChild(_noSightings);
        var scroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, MinHeight = 100 };
        scroll.AddChild(_sightings);
        owned.AddChild(scroll);

        var columns = Row(_buying, _watching, owned);
        columns.SeparationOverride = 14;
        columns.VerticalExpand = true;
        var root = VgStyle.Column(0);
        root.AddChild(band);
        root.AddChild(columns);
        ContentsContainer.AddChild(root);
        FillPicker(null);
    }

    private static BoxContainer Row(params Control[] children)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(8, 6) };
        foreach (var child in children)
        {
            row.AddChild(child);
        }

        return row;
    }

    private static Label Heading(string key) => new() { Text = Loc.GetString(key), StyleClasses = { "LabelHeading" } };

    private void BuildToggles()
    {
        foreach (var (heading, options) in Groups)
        {
            _toggles.AddChild(new Label { Text = Loc.GetString(heading), FontColorOverride = Dim });
            var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 10 };
            foreach (var option in options)
            {
                var key = option.ToString().ToLowerInvariant();
                var box = new CheckBox
                {
                    Text = Loc.GetString($"wg-search-drone-option-{key}"),
                    ToolTip = Loc.GetString($"wg-search-drone-option-{key}-tooltip"),
                };
                box.OnToggled += args =>
                {
                    if (_picked is { } id)
                        OnOption?.Invoke(id, option, args.Pressed);
                };
                _boxes[option] = box;
                row.AddChild(box);
            }

            _toggles.AddChild(row);
        }

        _toggles.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6, Children = { _camera, _destroy },
        });
        _toggles.Visible = false;
    }

    private void SwitchKind(bool people)
    {
        _ship.Pressed = !people;
        _person.Pressed = people;
        if (people == _people)
            return;

        _people = people;
        FillPicker(null);
    }

    /// <summary>Lists the ships or the people to pick from under a first line that picks nothing, and picks a name again.</summary>
    private void FillPicker(string? keep)
    {
        _shown = _targets.Where(target => target.Person == _people).ToList();

        // What is typed in the search box stays while the list refreshes, but not for another kind of target.
        if (keep == null)
            _picker.OptionsScroll.Children.SelectMany(child => child.Children).OfType<LineEdit>().FirstOrDefault()?.SetText(string.Empty, true);

        _picker.Clear();
        _picker.AddItem(Loc.GetString("wg-search-drone-pick"), 0);
        for (var i = 0; i < _shown.Count; i++)
        {
            _picker.AddItem(_shown[i].Name, i + 1);
        }

        _picker.SelectId(_shown.FindIndex(target => target.Name == keep) + 1);
        _picker.Disabled = _shown.Count == 0;
        RefreshOffers();
    }

    public void UpdateTargets(List<WGSearchDroneTarget> targets)
    {
        if (_targets.SequenceEqual(targets))
            return;

        var keep = Target?.Name ?? string.Empty;
        _targets = targets;
        FillPicker(keep);
    }

    private WGSearchDroneTarget? Target => _picker.SelectedId > 0 && _picker.SelectedId <= _shown.Count ? _shown[_picker.SelectedId - 1] : null;

    public void UpdateState(WGSearchDroneStateMessage state)
    {
        _state = state;
        _places.Text = Loc.GetString("wg-search-drone-places", ("count", state.Drones.Count), ("max", state.Places));
        _balance.Text = state.Balance is { } balance
            ? Loc.GetString("wg-search-drone-balance", ("balance", BankSystemExtensions.ToSpesoString(balance)))
            : Loc.GetString("wg-search-drone-no-account");

        if (!_rows.Select(row => row.Offer).SequenceEqual(state.Offers))
            BuildOffers(state.Offers);
        RefreshOffers();
        RefreshDrones();
        RefreshSightings(state.Sightings);
        _camera.Pressed = state.Camera != null;
        _watching.Visible = state.Camera != null;
        _buying.Visible = state.Camera == null;

        // The answer may be to a press before the last one, so what the viewer wants now is asked for again.
        if (state.Camera != null && (_cameraOff || _listed.Find(drone => drone.Id == _picked).Flying != state.Camera))
            OnCamera?.Invoke(_cameraOff ? null : _picked);
    }

    /// <summary>
    /// Shows the drone's view and where it is. The drone may reach the client a moment after the word that its camera is on.
    /// </summary>
    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_state?.Camera is not { } camera || !_entities.TryGetEntity(camera, out var drone)
            || !_entities.TryGetComponent<EyeComponent>(drone, out var eye))
        {
            _picture.Eye = _noPicture;
            _chart.Centre = null;
            _where.Text = string.Empty;
            return;
        }

        _picture.Eye = eye.Eye;
        _picture.Eye.Zoom = new Vector2(_reach * 2f * EyeManager.PixelsPerMeter / PictureSize);
        // Over a ship it shows the shape alone, or it would look into the rooms below.
        _picture.Visible = _reach <= PictureReach && !_entities.System<SharedMapSystem>().TryFindGridAt(eye.Eye.Position, out _, out _);
        _chart.Centre = eye.Eye.Position;
        _chart.Reach = _reach;
        _chart.Visible = !_picture.Visible;
        var at = eye.Eye.Position.Position;
        _where.Text = Loc.GetString("wg-search-drone-camera-at", ("x", (int) MathF.Round(at.X)), ("y", (int) MathF.Round(at.Y)),
            ("reach", (int) MathF.Round(_reach)));
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        if (args.Handled || !_watching.Visible || !_screen.GlobalRect.Contains(args.GlobalPosition))
            return;

        _reach = Math.Clamp(_reach * MathF.Pow(1.3f, -args.Delta.Y), MinReach, MaxReach);
        args.Handle();
    }

    private void BuildOffers(List<WGSearchDroneOffer> offers)
    {
        _offers.RemoveAllChildren();
        _rows.Clear();
        foreach (var offer in offers)
        {
            var view = new EntityPrototypeView
            {
                SetSize = new Vector2(64, 64), Scale = new Vector2(2, 2), Stretch = SpriteView.StretchMode.None, VerticalAlignment = VAlignment.Center,
            };
            view.SetPrototype(offer.Drone);

            var text = VgStyle.Column(0);
            text.VerticalAlignment = VAlignment.Center;
            text.AddChild(new Label { Text = _proto.Index(offer.Drone).Name, ClipText = true });
            text.AddChild(new Label
            {
                Text = Loc.GetString("wg-search-drone-offer", ("speed", (int) offer.Speed), ("sensors", (int) MathF.Round(offer.Sensors * 100f))),
                FontColorOverride = Dim,
            });
            text.AddChild(new Label { Text = BankSystemExtensions.ToSpesoString(offer.Price) });

            var buy = new Button { Text = Loc.GetString("wg-search-drone-buy"), MinWidth = 70, VerticalAlignment = VAlignment.Center };
            buy.OnPressed += _ =>
            {
                if (Target is not { } target)
                    return;

                // The target is picked afresh for each drone, so a double click buys one.
                OnBuy?.Invoke(offer.Drone, target.Name, target.Person);
                _picker.SelectId(0);
                RefreshOffers();
            };

            var row = Row(view, text, buy);
            row.SeparationOverride = 10;
            _offers.AddChild(new PanelContainer
            {
                PanelOverride = new StyleBoxFlat(Panel), ToolTip = Loc.GetString("wg-search-drone-offer-tooltip"),
                MouseFilter = MouseFilterMode.Pass, Children = { row },
            });
            _rows.Add((offer, buy));
        }
    }

    /// <summary>What can be bought now, and a word about a target that needs no drone.</summary>
    private void RefreshOffers()
    {
        var target = Target;
        _picker.ToolTip = target?.Name;
        _note.Visible = _shown.Count == 0 || target is { Lit: true };
        _note.Text = _shown.Count > 0 ? Loc.GetString("wg-search-drone-target-lit")
            : Loc.GetString(_people ? "wg-search-drone-no-people" : "wg-search-drone-no-ships");

        foreach (var (offer, buy) in _rows)
        {
            buy.Disabled = _state == null || target == null || _state.Drones.Count >= _state.Places
                || _state.Balance is not { } balance || balance < offer.Price;
        }
    }

    private void RefreshDrones()
    {
        if (_state == null)
            return;

        if (!_state.Drones.Exists(drone => drone.Id == _picked))
            Pick(_state.Drones.Count > 0 ? _state.Drones[0].Id : null);

        // Rows made anew under the mouse would swallow the click.
        if (!_listed.SequenceEqual(_state.Drones))
        {
            _listed = _state.Drones;
            _drones.RemoveAllChildren();
            foreach (var drone in _listed)
            {
                _drones.AddChild(DroneRow(drone));
            }
        }

        for (var i = 0; i < _listed.Count; i++)
        {
            ((BaseButton) _drones.GetChild(i)).Pressed = _listed[i].Id == _picked;
        }

        if (_picked is { } picked)
        {
            var row = _listed.Find(drone => drone.Id == picked);
            foreach (var (option, box) in _boxes)
            {
                box.Pressed = (row.Options & option) != 0;
            }

            _camera.Disabled = row.Flying == null;
            _watched.Text = RowName(row);
        }

        _noDrones.Visible = _listed.Count == 0;
        _toggles.Visible = _picked != null;
    }

    /// <summary>Picks the drone the toggles and the destroy button act on. A press waiting for its second is forgotten.</summary>
    private void Pick(int? id)
    {
        if (id != _picked)
            _destroy.Disarm();
        _picked = id;
    }

    /// <summary>A drone's name and target, cut short if they must be, and its status, which never is.</summary>
    private Control DroneRow(WGSearchDroneRow drone)
    {
        var name = RowName(drone);
        var button = new ContainerButton { ToggleMode = true, HorizontalExpand = true, ToolTip = name, StyleClasses = { ContainerButton.StyleClassButton } };
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
        row.AddChild(new Label { Text = name, ClipText = true, HorizontalExpand = true });
        row.AddChild(new Label
        {
            Text = Loc.GetString($"wg-search-drone-status-{drone.Status.ToString().ToLowerInvariant()}"), FontColorOverride = Dim,
        });
        button.AddChild(row);
        button.OnPressed += _ =>
        {
            // The camera goes along to the drone picked.
            if (drone.Id != _picked && _state?.Camera != null && !_cameraOff)
                OnCamera?.Invoke(drone.Id);
            Pick(drone.Id);
            RefreshDrones();
        };
        return button;
    }

    private string RowName(WGSearchDroneRow drone)
    {
        return Loc.GetString("wg-search-drone-row", ("drone", _proto.Index(drone.Drone).Name), ("target", drone.Target));
    }

    private void RefreshSightings(List<WGSearchDroneSighting> sightings)
    {
        // Rows made anew under the mouse would close the tooltip.
        if (_found.SequenceEqual(sightings))
            return;

        _found = sightings;
        _noSightings.Visible = sightings.Count == 0;
        _sightings.RemoveAllChildren();
        foreach (var sighting in sightings)
        {
            var place = Loc.GetString(sighting.Lost ? "wg-search-drone-sighting-lost"
                    : sighting.Ship == null ? "wg-search-drone-sighting-ship" : "wg-search-drone-sighting-person",
                ("target", sighting.Target), ("ship", sighting.Ship ?? string.Empty));
            var entry = VgStyle.Column(0);
            entry.Margin = new Thickness(8, 4);
            entry.AddChild(new Label { Text = place, ClipText = true });
            entry.AddChild(new Label
            {
                Text = Loc.GetString("wg-search-drone-sighting-where", ("time", sighting.At.ToString(@"h\:mm\:ss")),
                    ("x", (int) sighting.Position.X), ("y", (int) sighting.Position.Y),
                    ("drone", _proto.Index(sighting.Drone).Name)),
                FontColorOverride = Dim,
                ClipText = true,
            });
            // A long line is cut short, so the tooltip has all of it.
            _sightings.AddChild(new PanelContainer
            {
                PanelOverride = new StyleBoxFlat(Panel), ToolTip = place, MouseFilter = MouseFilterMode.Pass, Children = { entry },
            });
        }
    }
}

/// <summary>
/// The drone's camera zoomed out: the shapes of ships, stations, wrecks and rocks round it in radar's colours, with no names.
/// A cloaked ship isn't shown. Every client knows these shapes for its radar, so the server sends nothing for it.
/// </summary>
public sealed class WGSearchDroneChart : BaseShuttleControl
{
    private readonly ShuttleSystem _shuttles;
    private readonly SharedTransformSystem _transform;
    private readonly WGAsteroidFieldSystem _fields;
    private List<Entity<MapGridComponent>> _grids = new();
    private readonly List<(Entity<MapGridComponent> Grid, Matrix3x2 ToView, Color Color)> _hulls = new();
    private readonly List<WGFarRock> _rocks = new();

    /// <summary>The colour radar gives rocks, and the radius of the largest.</summary>
    private static readonly Color RockColor = Color.FromHex("#d67e27");
    private const float RockRadius = 12f;

    /// <summary>Where the drone is, or null for nothing to show.</summary>
    public MapCoordinates? Centre;

    /// <summary>The metres shown from the drone to the edge.</summary>
    public float Reach
    {
        set => ActualRadarRange = Math.Clamp(value, WorldMinRange, WorldMaxRange);
    }

    public WGSearchDroneChart(float minReach, float maxReach, float reach) : base(minReach, maxReach, reach)
    {
        _shuttles = EntManager.System<ShuttleSystem>();
        _transform = EntManager.System<SharedTransformSystem>();
        _fields = EntManager.System<WGAsteroidFieldSystem>();

        // It fills its place in the window, which also does its zooming.
        WgFitInstrument = true;
        SetSize = new Vector2(float.NaN, float.NaN);
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        DrawBacking(handle);
        if (Centre is not { } centre)
            return;

        var worldToView = Matrix3Helpers.CreateTranslation(-centre.Position)
                          * Matrix3x2.CreateScale(new Vector2(MinimapScale, -MinimapScale))
                          * Matrix3x2.CreateTranslation(MidPointVector);
        var view = Box2.CenteredAround(centre.Position, WorldRangeVector * 2f);
        _grids.Clear();
        _hulls.Clear();
        Maps.FindGridsIntersecting(centre.MapId, view, ref _grids, true, false);
        foreach (var grid in _grids)
        {
            // The view may be longer than it is wide, but shows nothing past its furthest reach.
            var toWorld = _transform.GetWorldMatrix(grid);
            var nearest = toWorld.TransformBox(grid.Comp.LocalAABB).ClosestPoint(centre.Position);
            EntManager.TryGetComponent<IFFComponent>(grid, out var iff);
            if ((nearest - centre.Position).Length() > WorldMaxRange || !_shuttles.CanDraw(grid, iffComp: iff))
                continue;

            // White for a ship that hides its colour, as on radar. Wrecks and rocks have no name but show theirs.
            var dark = iff != null && (iff.Flags & (IFFFlags.HideLabel | IFFFlags.AlwaysShowColor)) == IFFFlags.HideLabel;
            _hulls.Add((grid, toWorld * worldToView, dark ? Color.White : _shuttles.GetIFFColor(grid, component: iff)));
        }

        foreach (var fill in new[] { true, false })
        {
            foreach (var (grid, toView, color) in _hulls)
            {
                DrawGrid(handle, toView, grid, color, drawFill: fill, queue: true);
            }
        }

        // The rocks of a field are known by their place and shape alone until someone comes near.
        _rocks.Clear();
        _fields.GetFarRocks(centre.MapId, view.Enlarged(RockRadius), _rocks);
        foreach (var rock in _rocks)
        {
            if ((rock.Rock.Position - centre.Position).Length() > WorldMaxRange || _fields.GetShape(rock.Proto, rock.Rock.Variant) is not { } shape)
                continue;

            var toView = Matrix3Helpers.CreateTransform(rock.Rock.Position, new Angle(rock.Rock.Rotation)) * worldToView;
            WgQueue(handle, DrawPrimitiveTopology.LineList, shape.Lines, 0, shape.Lines.Count, toView, RockColor);
        }

        WgFlushGrids(handle);
        DrawCircles(handle);
        handle.DrawCircle(MidPointVector, 3f * UIScale, VgStyle.Viper);
    }
}
