using System.Linq;
using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Client._WG.FontAwesome;
using Content.Shared._WG.Cyborgs;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.Themes;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Cyborgs;

/// <summary>
/// SS13-style cyborg HUD drawn over the game screen: the modular interface (PDA) icon, the three numbered module
/// slots, the store button and the model/equipment-tray icon share a bottom row, and the tray grid opens above it.
/// </summary>
public sealed partial class WGBorgHud : LayoutContainer
{
    private const string RsiPath = "/Textures/_WG/Cyborgs/Hud/screen_cyborg.rsi";
    private const string StorageRsiPath = "/Textures/_WG/Cyborgs/Hud/storage_theme.rsi";
    private const string PdaRsiPath = "/Textures/_WG/Cyborgs/Hud/modular_pda.rsi";
    private const int TileSize = 72;
    private const int IconSize = 56;
    private const int ModelIconSize = 60;
    private const int SidebarWidth = 41;
    private const int GridColumns = 9;
    private const float BarGap = 4f;
    private const float GridGap = 0f;
    private const float BottomMargin = 14f;
    private const float PanelGap = 18f;
    private const float PanelMaxHeight = 480f;

    private static readonly Color[] SlotNumberColors =
    {
        Color.FromHex("#FF0000"),
        Color.FromHex("#FF9900"),
        Color.FromHex("#00CC00"),
    };

    private static readonly Color Unavailable = new(0.55f, 0.55f, 0.55f, 0.6f);

    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private SpriteSystem Sprite => _entMan.System<SpriteSystem>();
    private readonly WGBorgHudClientSystem _client;
    private readonly RSI _rsi;
    private readonly RSI _storageRsi;
    private readonly RSI _pdaRsi;
    private readonly PanelContainer _trayPanel;
    private readonly ScrollContainer _trayScroll;
    private readonly BoxContainer _traySidebar;
    private readonly GridContainer _trayGrid;
    private readonly BoxContainer _bottomBar;
    private string _storageTheme = "midnight";
    private Texture? _storageCell;
    private Texture? _storageClose;
    private Texture? _storageCornerTopLeft;
    private Texture? _storageCornerTopRight;
    private Texture? _storageCornerBottomLeft;
    private Texture? _storageCornerBottomRight;
    private Texture? _slotHighlight;
    private Color _themeTextColor = Color.White;
    private WGBorgHudStateEvent? _state;
    private HotbarGui? _hiddenHotbar;
    private string _traySignature = string.Empty;
    private string _barSignature = string.Empty;
    private bool _trayOpen;
    private bool _hadState;
    private string _modelIconState = string.Empty;

    public bool TrayOpen => _trayOpen;

    public int SlotButtonCount { get; private set; }

    public int TrayItemCount => _state?.Tray.Count ?? 0;

    public string ModelIconState => _modelIconState;

    public Vector2 BottomBarPosition => _bottomBar.Position;

    public Vector2 BottomBarSize => _bottomBar.Size;

    public WGBorgHud(WGBorgHudClientSystem client)
    {
        _client = client;
        IoCManager.InjectDependencies(this);
        _rsi = _cache.GetResource<RSIResource>(new ResPath(RsiPath)).RSI;
        _storageRsi = _cache.GetResource<RSIResource>(new ResPath(StorageRsiPath)).RSI;
        _pdaRsi = _cache.GetResource<RSIResource>(new ResPath(PdaRsiPath)).RSI;
        LoadThemeTextures(_ui.CurrentTheme);

        Name = "WGBorgHud";
        MouseFilter = MouseFilterMode.Ignore;
        HorizontalExpand = true;
        VerticalExpand = true;
        Visible = false;

        _trayGrid = new GridContainer
        {
            Columns = GridColumns,
            HSeparationOverride = (int) GridGap,
            VSeparationOverride = (int) GridGap,
            HorizontalExpand = true,
            VerticalExpand = true,
        };

        _trayScroll = new ScrollContainer
        {
            HScrollEnabled = false,
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(0),
            MouseFilter = MouseFilterMode.Stop,
        };
        _trayScroll.AddChild(_trayGrid);

        _traySidebar = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 0,
            HorizontalExpand = false,
            VerticalExpand = true,
            MinWidth = SidebarWidth,
            MouseFilter = MouseFilterMode.Ignore,
        };

        var trayContent = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 0,
            HorizontalExpand = true,
            VerticalExpand = true,
            MouseFilter = MouseFilterMode.Ignore,
        };
        trayContent.AddChild(_trayScroll);
        trayContent.AddChild(_traySidebar);

        _trayPanel = new PanelContainer
        {
            Visible = false,
            MouseFilter = MouseFilterMode.Stop,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#1B1F1DCC"),
            },
        };
        _trayPanel.AddChild(trayContent);
        AddChild(_trayPanel);

        _bottomBar = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = (int) BarGap,
            Visible = false,
            MouseFilter = MouseFilterMode.Ignore,
        };
        AddChild(_bottomBar);
    }

    protected override void OnThemeUpdated()
    {
        base.OnThemeUpdated();
        LoadThemeTextures(Theme ?? _ui.CurrentTheme);
        if (_state == null)
            return;

        _traySignature = string.Empty;
        _barSignature = string.Empty;
        RebuildBottomBar(_state);
        RebuildTray(_state);
        RebuildTraySidebar();
    }

    private void LoadThemeTextures(UITheme theme)
    {
        _storageTheme = theme.ID switch
        {
            "SS14OperativeTheme" => "operative",
            "SS14RetroTheme" or "WGRetroTheme" => "retro",
            "SS14PlasmafireTheme" => "plasmafire",
            "SS14SlimecoreTheme" => "slimecore",
            "SS14ClockworkTheme" => "clockwork",
            "SS14MinimalistTheme" => "glass",
            "SS14DefaultTheme" or "SS14AshenTheme" or "WGTheme" => "midnight",
            _ => "midnight",
        };
        _storageCell = ResolveStorageTexture("cell");
        _storageClose = ResolveStorageTexture("close");
        _storageCornerTopLeft = ResolveStorageTexture("corner_topleft");
        _storageCornerTopRight = ResolveStorageTexture("corner_topright");
        _storageCornerBottomLeft = ResolveStorageTexture("corner_bottomleft");
        _storageCornerBottomRight = ResolveStorageTexture("corner_bottomright");
        _slotHighlight = theme.ResolveTextureOrNull("slot_highlight")?.Texture;
        _themeTextColor = theme.ResolveColorOrSpecified("whiteText", Color.White);
    }

    private Texture? ResolveStorageTexture(string suffix)
    {
        if (_storageRsi.TryGetState($"{_storageTheme}_{suffix}", out var state))
            return state.Frame0;

        return _storageRsi.TryGetState($"midnight_{suffix}", out state) ? state.Frame0 : null;
    }

    /// <summary>Applies the latest server state, or hides the HUD when there is none.</summary>
    public void SetState(WGBorgHudStateEvent? state)
    {
        if (state == null || !state.Visible)
        {
            _state = null;
            _hadState = false;
            _trayOpen = false;
            _traySignature = string.Empty;
            _barSignature = string.Empty;
            Visible = false;
            _trayPanel.Visible = false;
            _bottomBar.Visible = false;
            RestoreHotbar();
            return;
        }

        var becameActive = !_hadState;
        _state = state;
        _hadState = true;
        if (becameActive)
            _trayOpen = false;

        Visible = true;
        _bottomBar.Visible = true;
        ApplyHotbar();
        RebuildBottomBar(state);
        RebuildTray(state);
        _trayPanel.Visible = _trayOpen;
        PositionHud();
    }

    /// <summary>Opens or closes the equipment tray grid.</summary>
    public void ToggleTray()
    {
        _trayOpen = !_trayOpen;
        if (_state == null)
            return;

        _trayPanel.Visible = _trayOpen;
        PositionHud();
    }

    /// <summary>Restores the stock hand hotbar when the HUD is removed.</summary>
    public void RestoreHotbar()
    {
        if (_hiddenHotbar != null)
        {
            _hiddenHotbar.WgSetBorgHud(false);
            _hiddenHotbar = null;
        }
    }

    private void ApplyHotbar()
    {
        var hotbar = _ui.GetActiveUIWidgetOrNull<HotbarGui>();
        if (hotbar == _hiddenHotbar)
            return;

        _hiddenHotbar?.WgSetBorgHud(false);
        _hiddenHotbar = hotbar;
        _hiddenHotbar?.WgSetBorgHud(true);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (!VisibleInTree)
            return;

        ApplyHotbar();
        PositionHud();
    }

    private void PositionHud()
    {
        if (Size.X <= 0f || Size.Y <= 0f)
            return;

        var view = GameViewBounds();
        if (view.Width <= 0f || view.Height <= 0f)
            return;

        var barWidth = _bottomBar.ChildCount > 0
            ? _bottomBar.ChildCount * TileSize + (_bottomBar.ChildCount - 1) * BarGap
            : 0f;
        var barX = view.Left + MathF.Max(8f, (view.Width - barWidth) / 2f);
        var barPos = new Vector2(barX, view.Bottom - TileSize - BottomMargin);
        Place(_bottomBar, barPos, new Vector2(barWidth, TileSize));

        if (!_trayPanel.Visible)
            return;

        var count = TrayItemCount;
        var cols = Math.Max(1, Math.Min(GridColumns, count));
        var rows = Math.Max(1, (count + GridColumns - 1) / GridColumns);
        var gridWidth = count == 0 ? 200f : cols * TileSize + (cols - 1) * GridGap;
        var gridHeight = rows * TileSize + (rows - 1) * GridGap;
        var panelWidth = gridWidth + SidebarWidth;
        var panelHeight = MathF.Min(PanelMaxHeight, gridHeight);
        var panelX = Math.Clamp(
            view.Left + (view.Width - panelWidth) / 2f,
            view.Left + 8f,
            MathF.Max(view.Left + 8f, view.Right - panelWidth - 8f));
        var panelPos = new Vector2(panelX, MathF.Max(view.Top + 8f, barPos.Y - panelHeight - PanelGap));
        Place(_trayPanel, panelPos, new Vector2(panelWidth, panelHeight));
    }

    /// <summary>
    /// Center on the game view itself rather than the whole window: the separated-chat layout puts the chat panel
    /// on the right, which would otherwise drag the HUD toward the health doll.
    /// </summary>
    private UIBox2 GameViewBounds()
    {
        if (_ui.ActiveScreen?.GetWidget<MainViewport>() is { VisibleInTree: true, Width: > 0f, Height: > 0f } viewport)
            return UIBox2.FromDimensions(viewport.GlobalPosition - GlobalPosition, viewport.Size);
        return new UIBox2(Vector2.Zero, Size);
    }

    private static void Place(Control control, Vector2 position, Vector2 size)
    {
        LayoutContainer.SetPosition(control, position);
        LayoutContainer.SetMarginRight(control, position.X + size.X);
        LayoutContainer.SetMarginBottom(control, position.Y + size.Y);
    }

    private void RebuildTray(WGBorgHudStateEvent state)
    {
        var signature = string.Join("|", state.Tray.Select(entry =>
            $"{entry.Module}:{entry.Index}:{entry.Droppable}:{entry.Prototype}:{entry.Active}:{entry.Available}:{entry.StackCount}:{entry.Refillable}"));
        if (_traySignature == signature)
            return;

        _traySignature = signature;
        _trayGrid.Children.Clear();

        if (state.Tray.Count > 0)
        {
            var rows = Math.Max(1, (state.Tray.Count + GridColumns - 1) / GridColumns);
            for (var visualRow = 0; visualRow < rows; visualRow++)
            {
                // Settle entries from the bottom row upward; the top row is the only partial one.
                var rowFromBottom = rows - 1 - visualRow;
                var rowStart = rowFromBottom * GridColumns;
                var rowCount = Math.Min(GridColumns, state.Tray.Count - rowStart);
                for (var col = 0; col < GridColumns; col++)
                {
                    if (col >= rowCount)
                    {
                        _trayGrid.AddChild(new Control
                        {
                            MinSize = new Vector2(TileSize, TileSize),
                            MouseFilter = MouseFilterMode.Ignore,
                        });
                        continue;
                    }

                    var entryIndex = rowStart + col;
                    var entry = state.Tray[entryIndex];
                    var module = entry.Module;
                    var index = entry.Index;
                    var droppable = entry.Droppable;
                    var tooltip = !entry.Available
                        ? Loc.GetString("wg-borg-ui-tray-unavailable", ("name", entry.Name))
                        : entry.StackCount > 0
                            ? Loc.GetString(entry.Refillable
                                    ? "wg-borg-ui-tray-tooltip-stack-refill"
                                    : "wg-borg-ui-tray-tooltip-stack",
                                ("name", entry.Name),
                                ("count", entry.StackCount))
                            : Loc.GetString("wg-borg-ui-tray-tooltip", ("name", entry.Name));
                    var button = WgMakeGridTile(entry.Prototype, tooltip, entry.Active, entry.Available,
                        entry.StackCount,
                        visualRow == 0 && col == 0,
                        visualRow == 0 && col == rowCount - 1,
                        visualRow == rows - 1 && col == 0,
                        visualRow == rows - 1 && col == rowCount - 1);
                    button.OnPressed += _ => _client.Select(module, index, droppable);
                    _trayGrid.AddChild(button);
                }
            }
        }

        if (state.Tray.Count == 0)
        {
            _trayGrid.AddChild(new Label
            {
                Text = Loc.GetString("wg-borg-hud-tray-empty"),
                FontColorOverride = Color.FromHex("#A8B2AB"),
                Margin = new Thickness(8),
                MouseFilter = MouseFilterMode.Ignore,
            });
        }

        RebuildTraySidebar();
    }

    private void RebuildTraySidebar()
    {
        _traySidebar.Children.Clear();

        // Keep the close tab on the last row: the tray rows grow upward from the bottom.
        _traySidebar.AddChild(new Control
        {
            VerticalExpand = true,
            MouseFilter = MouseFilterMode.Ignore,
        });

        var close = new Button
        {
            ToolTip = Loc.GetString("wg-borg-hud-tray-close-tooltip"),
            MinSize = new Vector2(SidebarWidth, TileSize),
            SetSize = new Vector2(SidebarWidth, TileSize),
            HorizontalExpand = false,
            VerticalExpand = false,
            RectClipContent = true,
            StyleBoxOverride = new StyleBoxFlat { BackgroundColor = Color.Transparent },
            MouseFilter = MouseFilterMode.Stop,
        };
        if (_storageClose != null)
        {
            close.AddChild(new TextureRect
            {
                Texture = _storageClose,
                Stretch = TextureRect.StretchMode.Scale,
                SetSize = new Vector2(TileSize, TileSize),
                MinSize = new Vector2(TileSize, TileSize),
                HorizontalAlignment = Control.HAlignment.Left,
                VerticalAlignment = Control.VAlignment.Top,
                MouseFilter = MouseFilterMode.Ignore,
            });
        }
        else
        {
            var arrow = WGFontAwesome.Label("chevron-right", 14);
            arrow.FontColorOverride = _themeTextColor;
            arrow.HorizontalAlignment = Control.HAlignment.Center;
            arrow.VerticalAlignment = Control.VAlignment.Center;
            arrow.MouseFilter = MouseFilterMode.Ignore;
            close.AddChild(arrow);
        }

        close.OnPressed += _ => CloseTray();
        _traySidebar.AddChild(close);
    }

    /// <summary>Closes the equipment tray from the sidebar arrow.</summary>
    public void CloseTray()
    {
        if (!_trayOpen)
            return;

        _trayOpen = false;
        if (_state == null)
            return;

        _trayPanel.Visible = false;
        PositionHud();
    }

    private void RebuildBottomBar(WGBorgHudStateEvent state)
    {
        var signature = string.Join("|", new[]
        {
            state.ModelIcon,
            state.ActiveSlot.ToString(),
            string.Join(",", state.SlotPrototypes),
            string.Join(",", state.SlotNames),
            string.Join(",", state.SlotAvailable),
            string.Join(",", state.SlotStackCounts),
            string.Join(",", state.SlotRefillable),
        });
        if (_barSignature == signature)
            return;

        _barSignature = signature;
        _bottomBar.Children.Clear();

        var pdaButton = WgMakePdaButton();
        pdaButton.OnPressed += _ => _client.OpenPda();
        _bottomBar.AddChild(pdaButton);

        SlotButtonCount = state.SlotCount;
        for (var i = 0; i < state.SlotCount; i++)
        {
            var prototype = i < state.SlotPrototypes.Count ? state.SlotPrototypes[i] : string.Empty;
            var name = i < state.SlotNames.Count ? state.SlotNames[i] : string.Empty;
            var available = i >= state.SlotAvailable.Count || state.SlotAvailable[i];
            var stackCount = i < state.SlotStackCounts.Count ? state.SlotStackCounts[i] : 0;
            var refillable = i < state.SlotRefillable.Count && state.SlotRefillable[i];
            var filled = !string.IsNullOrEmpty(prototype) && !string.IsNullOrEmpty(name);
            var active = i == state.ActiveSlot;
            var slot = i;
            var tooltip = !filled
                ? Loc.GetString("wg-borg-ui-slot-empty", ("slot", i + 1))
                : !available
                    ? Loc.GetString("wg-borg-ui-slot-missing", ("slot", i + 1), ("name", name))
                    : stackCount > 0
                        ? Loc.GetString(refillable
                                ? "wg-borg-ui-slot-tooltip-stack-refill"
                                : "wg-borg-ui-slot-tooltip-stack",
                            ("slot", i + 1),
                            ("name", name),
                            ("count", stackCount))
                        : Loc.GetString("wg-borg-ui-slot-tooltip", ("slot", i + 1), ("name", name));
            var button = WgMakeSlotButton(i, prototype, filled, available, active, stackCount, tooltip);
            if (filled)
                button.OnPressed += _ => _client.ActivateSlot(slot);
            _bottomBar.AddChild(button);
        }

        var storeButton = WgMakeIconButton(_rsi, "store", Loc.GetString("wg-borg-hud-store-tooltip"));
        storeButton.OnPressed += _ => _client.StoreActive();
        _bottomBar.AddChild(storeButton);

        var trayButton = WgMakeTrayButton(state.ModelIcon);
        trayButton.OnPressed += _ => ToggleTray();
        _bottomBar.AddChild(trayButton);
    }

    private Button WgMakeTrayButton(string modelIcon)
    {
        var button = WgMakeEmptyTile(Loc.GetString("wg-borg-hud-tray-tooltip"));
        var iconName = _rsi.TryGetState(modelIcon, out _) ? modelIcon : "standard";
        _modelIconState = iconName;
        if (_rsi.TryGetState(iconName, out var state))
        {
            button.AddChild(new TextureRect
            {
                Texture = state.Frame0,
                Stretch = TextureRect.StretchMode.Scale,
                SetSize = new Vector2(ModelIconSize, ModelIconSize),
                MinSize = new Vector2(ModelIconSize, ModelIconSize),
                HorizontalAlignment = Control.HAlignment.Center,
                VerticalAlignment = Control.VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            });
        }

        return button;
    }

    private Button WgMakePdaButton()
    {
        var button = WgMakeEmptyTile(Loc.GetString("wg-borg-hud-pda-tooltip"));
        if (_rsi.TryGetState("template", out var background))
        {
            button.AddChild(new TextureRect
            {
                Texture = background.Frame0,
                Stretch = TextureRect.StretchMode.Scale,
                SetSize = new Vector2(IconSize, IconSize),
                MinSize = new Vector2(IconSize, IconSize),
                HorizontalAlignment = Control.HAlignment.Center,
                VerticalAlignment = Control.VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            });
        }

        if (_pdaRsi.TryGetState("tablet-silicon", out var tablet))
        {
            button.AddChild(new TextureRect
            {
                Texture = tablet.Frame0,
                Stretch = TextureRect.StretchMode.Scale,
                SetSize = new Vector2(IconSize, IconSize),
                MinSize = new Vector2(IconSize, IconSize),
                HorizontalAlignment = Control.HAlignment.Center,
                VerticalAlignment = Control.VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            });
        }

        return button;
    }

    private Button WgMakeIconButton(RSI rsi, string stateName, string tooltip)
    {
        var button = WgMakeEmptyTile(tooltip);
        if (rsi.TryGetState(stateName, out var state))
        {
            button.AddChild(new TextureRect
            {
                Texture = state.Frame0,
                Stretch = TextureRect.StretchMode.Scale,
                SetSize = new Vector2(IconSize, IconSize),
                MinSize = new Vector2(IconSize, IconSize),
                HorizontalAlignment = Control.HAlignment.Center,
                VerticalAlignment = Control.VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            });
        }

        return button;
    }

    private Button WgMakeSlotButton(int slot,
        string prototype,
        bool filled,
        bool available,
        bool active,
        int stackCount,
        string tooltip)
    {
        var button = WgMakeEmptyTile(tooltip);
        var backgroundName = active ? $"inv{slot + 1}-active" : $"inv{slot + 1}";
        if (_rsi.TryGetState(backgroundName, out var background))
        {
            button.AddChild(new TextureRect
            {
                Texture = background.Frame0,
                Stretch = TextureRect.StretchMode.Scale,
                SetSize = new Vector2(TileSize, TileSize),
                MinSize = new Vector2(TileSize, TileSize),
                HorizontalAlignment = Control.HAlignment.Center,
                VerticalAlignment = Control.VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            });
        }

        if (filled)
        {
            var icon = new TextureRect
            {
                Texture = Sprite.Frame0(new SpriteSpecifier.EntityPrototype(prototype)),
                Stretch = TextureRect.StretchMode.Scale,
                SetSize = new Vector2(IconSize, IconSize),
                MinSize = new Vector2(IconSize, IconSize),
                HorizontalAlignment = Control.HAlignment.Center,
                VerticalAlignment = Control.VAlignment.Center,
                Modulate = available ? Color.White : Unavailable,
                MouseFilter = MouseFilterMode.Ignore,
            };
            button.AddChild(icon);
        }

        button.AddChild(new Label
        {
            Text = (slot + 1).ToString(),
            StyleClasses = { "LabelBig" },
            FontColorOverride = SlotNumberColors[slot % SlotNumberColors.Length],
            HorizontalAlignment = Control.HAlignment.Left,
            VerticalAlignment = Control.VAlignment.Top,
            Margin = new Thickness(4, 0, 0, 0),
            MouseFilter = MouseFilterMode.Ignore,
        });

        if (stackCount > 0)
            WgAddStackLabel(button, stackCount);

        return button;
    }

    private static void WgAddStackLabel(Button button, int count)
    {
        button.AddChild(new Label
        {
            Text = count.ToString(),
            FontColorOverride = Color.White,
            HorizontalAlignment = Control.HAlignment.Right,
            VerticalAlignment = Control.VAlignment.Bottom,
            Margin = new Thickness(0, 0, 5, 0),
            MouseFilter = MouseFilterMode.Ignore,
        });
    }

    private static Button WgMakeEmptyTile(string tooltip)
    {
        return new Button
        {
            MinSize = new Vector2(TileSize, TileSize),
            SetSize = new Vector2(TileSize, TileSize),
            StyleBoxOverride = new StyleBoxFlat { BackgroundColor = Color.Transparent },
            ToolTip = tooltip,
            MouseFilter = MouseFilterMode.Stop,
        };
    }

    private Button WgMakeGridTile(string prototype,
        string tooltip,
        bool active,
        bool available,
        int stackCount,
        bool isTopLeft,
        bool isTopRight,
        bool isBottomLeft,
        bool isBottomRight)
    {
        var button = new Button
        {
            MinSize = new Vector2(TileSize, TileSize),
            SetSize = new Vector2(TileSize, TileSize),
            ToolTip = tooltip,
            MouseFilter = MouseFilterMode.Stop,
            StyleBoxOverride = new StyleBoxFlat { BackgroundColor = Color.Transparent },
        };

        if (_storageCell != null)
        {
            button.AddChild(new TextureRect
            {
                Texture = _storageCell,
                Stretch = TextureRect.StretchMode.Scale,
                SetSize = new Vector2(TileSize, TileSize),
                MinSize = new Vector2(TileSize, TileSize),
                HorizontalAlignment = Control.HAlignment.Center,
                VerticalAlignment = Control.VAlignment.Center,
                Modulate = available ? Color.White : Unavailable,
                MouseFilter = MouseFilterMode.Ignore,
            });
        }

        var cornerSize = new Vector2(TileSize, TileSize);
        if (isTopLeft)
            WgAddTrayCorner(button, _storageCornerTopLeft, cornerSize, Control.HAlignment.Left, Control.VAlignment.Top, available);
        if (isTopRight)
            WgAddTrayCorner(button, _storageCornerTopRight, cornerSize, Control.HAlignment.Right, Control.VAlignment.Top, available);
        if (isBottomLeft)
            WgAddTrayCorner(button, _storageCornerBottomLeft, cornerSize, Control.HAlignment.Left, Control.VAlignment.Bottom, available);
        if (isBottomRight)
            WgAddTrayCorner(button, _storageCornerBottomRight, cornerSize, Control.HAlignment.Right, Control.VAlignment.Bottom, available);

        if (!string.IsNullOrEmpty(prototype))
        {
            var icon = new TextureRect
            {
                Texture = Sprite.Frame0(new SpriteSpecifier.EntityPrototype(prototype)),
                Stretch = TextureRect.StretchMode.Scale,
                SetSize = new Vector2(IconSize, IconSize),
                MinSize = new Vector2(IconSize, IconSize),
                HorizontalAlignment = Control.HAlignment.Center,
                VerticalAlignment = Control.VAlignment.Center,
                Modulate = available ? Color.White : Unavailable,
                MouseFilter = MouseFilterMode.Ignore,
            };
            button.AddChild(icon);
        }

        if (active && _slotHighlight != null)
        {
            button.AddChild(new TextureRect
            {
                Texture = _slotHighlight,
                Stretch = TextureRect.StretchMode.Scale,
                SetSize = new Vector2(TileSize, TileSize),
                MinSize = new Vector2(TileSize, TileSize),
                HorizontalAlignment = Control.HAlignment.Center,
                VerticalAlignment = Control.VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            });
        }

        if (stackCount > 0)
            WgAddStackLabel(button, stackCount);

        return button;
    }

    private static void WgAddTrayCorner(Button button,
        Texture? texture,
        Vector2 size,
        Control.HAlignment horizontal,
        Control.VAlignment vertical,
        bool available)
    {
        if (texture == null)
            return;

        button.AddChild(new TextureRect
        {
            Texture = texture,
            Stretch = TextureRect.StretchMode.Scale,
            SetSize = size,
            MinSize = size,
            HorizontalAlignment = horizontal,
            VerticalAlignment = vertical,
            Modulate = available ? Color.White : Unavailable,
            MouseFilter = MouseFilterMode.Ignore,
        });
    }
}
