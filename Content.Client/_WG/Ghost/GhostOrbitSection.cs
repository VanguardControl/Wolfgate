using System.Linq;
using Content.Client._WG.FontAwesome;
using Content.Shared._WG.Ghost;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Ghost;

/// <summary>
/// One group of the ghost menu: a printed plate that folds it, with a button to the ship or place itself, the owner when they
/// are elsewhere, and its rows. Rows are kept by target, so an update never swaps one out from under the pointer.
/// </summary>
public sealed class GhostOrbitSection : BoxContainer
{
    private readonly GhostOrbitLook _look;
    private readonly GhostOrbitSystem _orbit;
    private readonly ContainerButton _header;
    private readonly Label _chevron;
    private readonly Label _title;
    private readonly GhostOrbitTag _tag;
    private readonly Label _count;
    private readonly ContainerButton _jump;
    private readonly GhostOrbitRowButton _owner;
    private readonly Label _ownerName;
    private readonly Label _ownerUsername;
    private readonly Label _ownerWhere;
    private readonly BoxContainer _body;
    private readonly Dictionary<GhostOrbitRowKey, GhostOrbitRow> _rows = new();
    private bool? _shownOpen;
    private bool _hovered;
    private GhostOrbitGroup _group;

    /// <summary>Raised when the header is clicked.</summary>
    public event Action<GhostOrbitSection>? Folded;

    /// <summary>Raised when a row is clicked.</summary>
    public event Action<GhostOrbitSection, GhostOrbitRow>? RowPressed;

    /// <summary>Raised to warp to the group's ship or place, or to its owner.</summary>
    public event Action<NetEntity>? Jumped;

    public string Key => _group.Key;
    public ContainerButton Header => _header;
    public bool Open => _body.Visible;

    /// <summary>The rows as they stand, top to bottom.</summary>
    public IEnumerable<GhostOrbitRow> Rows => _body.Children.OfType<GhostOrbitRow>();

    public GhostOrbitSection(GhostOrbitLook look, GhostOrbitSystem orbit, GhostOrbitGroup group)
    {
        _look = look;
        _orbit = orbit;
        _group = group;
        Orientation = LayoutOrientation.Vertical;
        var skin = look.Skin;

        _header = new ContainerButton { StyleBoxOverride = look.HeaderBox(group, false), MinHeight = 26 };
        _header.OnPressed += _ => Folded?.Invoke(this);
        _header.OnMouseEntered += _ => Paint(true);
        _header.OnMouseExited += _ => Paint(false);
        AddChild(_header);

        var plate = GhostOrbitLook.Across();
        _header.AddChild(plate);
        _chevron = new Label { FontColorOverride = skin.Text, MinWidth = 10 };
        _title = GhostOrbitLook.Text(skin.Text, look.Heading, clip: true);
        _tag = new GhostOrbitTag(look);
        _count = GhostOrbitLook.Text(skin.Text, look.Mono);
        _jump = look.IconKey("location-arrow", Loc.GetString("wg-ghost-orbit-jump-tooltip"), () => Jumped?.Invoke(_group.Jump));
        plate.AddChild(_chevron);
        plate.AddChild(_title);
        plate.AddChild(_tag);
        plate.AddChild(_count);
        plate.AddChild(_jump);

        _owner = new GhostOrbitRowButton(look) { MinHeight = 22 };
        _owner.OnPressed += _ =>
        {
            if (_group.Owner.Valid)
                Jumped?.Invoke(_group.Owner);
        };
        AddChild(_owner);

        var line = GhostOrbitLook.Across();
        _owner.AddChild(line);
        var star = WGFontAwesome.Label("star", 8);
        star.FontColorOverride = skin.TextMuted;
        star.MinWidth = 18;
        line.AddChild(star);
        _ownerName = GhostOrbitLook.Text(skin.TextMuted, clip: true);
        _ownerName.SizeFlagsStretchRatio = 3;
        _ownerUsername = GhostOrbitLook.Text(skin.Staff, look.Mono);
        _ownerWhere = GhostOrbitLook.Text(skin.TextMuted, clip: true);
        _ownerWhere.SizeFlagsStretchRatio = 2;
        _ownerWhere.Align = Label.AlignMode.Right;
        line.AddChild(_ownerName);
        line.AddChild(_ownerUsername);
        line.AddChild(_ownerWhere);

        _body = GhostOrbitLook.Down();
        AddChild(_body);
    }

    private void Paint(bool hovered)
    {
        _hovered = hovered;
        _header.StyleBoxOverride = _look.HeaderBox(_group, hovered);
    }

    public GhostOrbitRow? Row(GhostOrbitRowKey key) => _rows.GetValueOrDefault(key);

    /// <summary>Shows a group as it is now.</summary>
    /// <param name="group">The group; the same key for the life of the section.</param>
    /// <param name="open">Whether its rows show.</param>
    /// <param name="frozen">Keep the rows where they are, with new ones at the end.</param>
    /// <param name="picked">The row picked with a click or the arrow keys, if it is in this section.</param>
    /// <param name="expanded">Whether that row is unfolded.</param>
    public void Update(GhostOrbitGroup group, bool open, bool frozen, GhostOrbitRowKey? picked, bool expanded)
    {
        _group = group;
        if (_shownOpen != open)
        {
            _shownOpen = open;
            WGFontAwesome.SetIcon(_chevron, open ? "chevron-down" : "chevron-right", 9);
        }

        GhostOrbitLook.Set(_title, group.Title);
        _header.ToolTip = group.Title;
        _title.FontColorOverride = _look.HeaderText(group);
        Paint(_hovered);
        _tag.Set(group.Tag, group.TagColor);
        GhostOrbitLook.Set(_count, Count(group));
        _jump.Visible = group.Jump.Valid;
        ShowOwner(group, open);

        _body.Visible = open;
        if (!open)
        {
            // A folded group costs nothing.
            _body.RemoveAllChildren();
            _rows.Clear();
            return;
        }

        var targets = new Dictionary<GhostOrbitRowKey, GhostOrbitTarget>();
        var wanted = new List<GhostOrbitRowKey>(group.Rows.Count);
        foreach (var target in group.Rows)
        {
            var key = GhostOrbitRowKey.Of(target);
            if (targets.TryAdd(key, target))
                wanted.Add(key);
        }

        foreach (var key in _rows.Keys.Where(key => !targets.ContainsKey(key)).ToList())
        {
            _body.RemoveChild(_rows[key]);
            _rows.Remove(key);
        }

        var shown = Rows.Select(row => GhostOrbitRowKey.Of(row.Target)).ToList();
        var order = GhostOrbitModel.KeepOrder(shown, wanted, frozen);
        for (var i = 0; i < order.Count; i++)
        {
            var key = order[i];
            if (!_rows.TryGetValue(key, out var row))
            {
                row = new GhostOrbitRow(_look, _orbit);
                row.Pressed += pressed => RowPressed?.Invoke(this, pressed);
                _rows[key] = row;
                _body.AddChild(row);
            }

            if (row.GetPositionInParent() != i)
                row.SetPositionInParent(i);

            var isPicked = picked == key;
            row.Update(targets[key], group.Owner.Valid && key.Entity == group.Owner, isPicked, isPicked && expanded);
        }
    }

    private void ShowOwner(GhostOrbitGroup group, bool open)
    {
        _owner.Visible = open && !group.OwnerAboard && !string.IsNullOrEmpty(group.OwnerName);
        if (!_owner.Visible)
            return;

        GhostOrbitLook.Set(_ownerName, Loc.GetString("wg-ghost-orbit-ship-owner", ("owner", group.OwnerName!)));
        _ownerUsername.Visible = group.OwnerUsername != null;
        GhostOrbitLook.Set(_ownerUsername, group.OwnerUsername ?? string.Empty);
        GhostOrbitLook.Set(_ownerWhere, group.OwnerWhere ?? string.Empty);
        _owner.Disabled = !group.Owner.Valid;
        _owner.ToolTip = Loc.GetString(group.Owner.Valid ? "wg-ghost-orbit-owner-tooltip" : "wg-ghost-orbit-owner-unknown-tooltip");
    }

    private static string Count(GhostOrbitGroup group)
    {
        var parts = new List<string> { group.Count.ToString() };
        if (group.Distance is { } metres and < float.MaxValue)
            parts.Add(GhostOrbitLook.Distance(metres));
        if (group.Note != null)
            parts.Add(group.Note);

        return string.Join(" · ", parts);
    }
}
