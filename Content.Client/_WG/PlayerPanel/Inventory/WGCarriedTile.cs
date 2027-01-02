using System.Linq;
using System.Numerics;
using Content.Shared._WG.PlayerPanel.Inventory;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.PlayerPanel.Inventory;

/// <summary>Where something dragged goes when it is let go of.</summary>
/// <param name="Place">Null for the viewer's own hands.</param>
public sealed record WGCarriedDrop(WGCarriedPlace? Place);

/// <summary>A control something can be dropped on.</summary>
public interface IWGCarriedTarget
{
    /// <summary>What dropping on it does; null while it takes nothing.</summary>
    WGCarriedDrop? Drop { get; }

    /// <summary>Whether something is held over it.</summary>
    void SetAimed(bool aimed);
}

/// <summary>Names and pictures of things from their prototypes, so what is in a bag needn't be sent to be drawn.</summary>
public sealed class WGCarriedLooks(IEntityManager entities, IPrototypeManager prototypes)
{
    private static readonly List<Texture> Nothing = new();
    private readonly Dictionary<string, List<Texture>> _pictures = new();

    public string NameOf(WGCarriedItem item)
    {
        return item.Name ?? (prototypes.TryIndex<EntityPrototype>(item.Prototype, out var prototype) ? prototype.Name : item.Prototype);
    }

    /// <summary>The name with how many there are.</summary>
    public string Title(WGCarriedItem item)
    {
        return item.Amount > 1
            ? Loc.GetString("wg-player-panel-inventory-amount", ("item", NameOf(item)), ("amount", item.Amount))
            : NameOf(item);
    }

    public List<Texture> PictureOf(string id)
    {
        if (_pictures.TryGetValue(id, out var known))
            return known;

        var picture = prototypes.TryIndex<EntityPrototype>(id, out var prototype) && entities.TrySystem(out SpriteSystem? sprites)
            ? sprites.GetPrototypeTextures(prototype).Select(layer => layer.Default).ToList()
            : Nothing;
        _pictures[id] = picture;
        return picture;
    }
}

/// <summary>A slot, a hand or a part of a cyborg on the figure, with a picture of what is in it as it looks now.</summary>
public sealed class WGCarriedTile : ContainerButton, IWGCarriedTarget
{
    public const float Side = 44;
    public const float Gap = 4;

    /// <summary>Fainter than what is worn, which is what staff look for.</summary>
    private readonly TextureRect _empty = new()
    {
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        MouseFilter = MouseFilterMode.Ignore,
        Modulate = Color.White.WithAlpha(0.35f),
    };

    private readonly WGPanelIcon _icon = new(null, WGPanelStyle.Muted, Side, 16) { HorizontalAlignment = HAlignment.Center };
    private readonly SpriteView _thing;
    private readonly Label _amount = WGPlayerPanelParts.Label(string.Empty, WGPanelStyle.Tiny, WGPanelStyle.Text);
    private readonly WGPanelIcon _lock = new("lock", WGPanelStyle.Caution, WGPlayerPanelSizes.Flag, WGPlayerPanelSizes.SmallIcon)
    {
        HorizontalAlignment = HAlignment.Right,
        VerticalAlignment = VAlignment.Top,
    };

    private readonly WGCarriedDrop _drop;
    private string _texture = string.Empty;
    private NetEntity? _shown;

    /// <summary>What it shows; null for the two that only take something.</summary>
    public WGCarriedSpot? Spot { get; private set; }

    public WGCarriedDrop? Drop => Spot is { Item.Never: true } or { Place.Kind: WGCarriedKind.Brain } ? null : _drop;

    public WGCarriedTile(WGCarriedDrop drop, string? icon = null)
    {
        _drop = drop;
        SetSize = new Vector2(Side, Side);
        AddStyleClass(WGPanelStyle.Tile);
        _thing = new SpriteView
        {
            OverrideDirection = Direction.South,
            // Most things fill half of their picture, so its empty edge is cut off.
            Scale = new Vector2(1.75f, 1.75f),
            Stretch = SpriteView.StretchMode.None,
            SetSize = new Vector2(Side - 4, Side - 4),
            RectClipContent = true,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore,
        };
        _icon.Set(icon, WGPanelStyle.Muted);
        _amount.HorizontalAlignment = HAlignment.Right;
        _amount.VerticalAlignment = VAlignment.Bottom;
        _amount.Visible = false;
        _lock.Visible = false;
        var face = new Control { Children = { _empty, _icon, _thing, _amount, _lock } };
        AddChild(face);
        WGPanelToolTip.Use(this, false);
    }

    /// <summary>Shows a slot and what is in it.</summary>
    public void Display(WGCarriedSpot spot, WGCarriedLooks looks)
    {
        Spot = spot;
        if (_texture != spot.Texture)
        {
            _texture = spot.Texture;
            ShowEmpty();
        }

        var item = spot.Item;
        _empty.Visible = item == null;
        _icon.Visible = item == null;
        _thing.Visible = item != null;
        if (_shown != item?.Uid)
        {
            _shown = item?.Uid;
            if (item != null)
                _thing.SetEntity(item.Uid);
            else
                _thing.SetEntity((EntityUid?) null);
        }

        _amount.Visible = item is { Amount: > 1 };
        _amount.Text = item?.Amount.ToString();
        _lock.Visible = item?.Held != null;
        ToolTip = item == null
            ? spot.Name
            : string.Concat(spot.Name, "\n", looks.Title(item), item.Held == null ? string.Empty : string.Concat("\n", item.Held));
    }

    public void SetPicked(bool picked) => WGPanelStyle.Toggle(this, WGPanelStyle.TilePicked, picked);

    public void SetAimed(bool aimed) => WGPanelStyle.Toggle(this, WGPanelStyle.TileAimed, aimed);

    protected override void OnThemeUpdated()
    {
        base.OnThemeUpdated();
        ShowEmpty();
    }

    private void ShowEmpty()
    {
        _empty.Texture = _texture.Length == 0 ? null : Theme.ResolveTextureOrNull($"Slots/{_texture}")?.Texture;
    }
}

/// <summary>The slots, each where the strip window has it. One whose place is taken goes to the first free one.</summary>
public sealed class WGCarriedFigure : Container
{
    private const float Step = WGCarriedTile.Side + WGCarriedTile.Gap;
    private const int Columns = 4;
    private readonly Dictionary<Control, Vector2i> _cells = new();

    public void Fill(IEnumerable<(Control Tile, Vector2i Cell)> tiles)
    {
        RemoveAllChildren();
        _cells.Clear();
        var taken = new HashSet<Vector2i>();
        foreach (var (tile, wanted) in tiles)
        {
            var cell = new Vector2i(Math.Max(0, wanted.X), Math.Max(0, wanted.Y));
            for (var i = 0; !taken.Add(cell); i++)
            {
                cell = new Vector2i(i % Columns, i / Columns);
            }

            _cells[tile] = cell;
            AddChild(tile);
        }
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var size = Vector2.Zero;
        foreach (var child in Children)
        {
            child.Measure(new Vector2(WGCarriedTile.Side, WGCarriedTile.Side));
            size = Vector2.Max(size, (Vector2) _cells[child] * Step + new Vector2(WGCarriedTile.Side, WGCarriedTile.Side));
        }

        return size;
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        foreach (var child in Children)
        {
            child.Arrange(UIBox2.FromDimensions((Vector2) _cells[child] * Step, new Vector2(WGCarriedTile.Side, WGCarriedTile.Side)));
        }

        return finalSize;
    }
}
