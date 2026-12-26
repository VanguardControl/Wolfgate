using System.Linq;
using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Shared._WG.Ghost;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.Ghost;

/// <summary>
/// The ghost menu's Wide view: everybody in one table that sorts by any column. Admins get usernames and playtimes in it. Like
/// the list, it keeps its rows and moves none of them under the pointer.
/// </summary>
public sealed class GhostOrbitTable : BoxContainer
{
    public enum Column : byte
    {
        Character,
        Username,
        Job,
        Faction,
        Ship,
        Place,
        Health,
        Playtime,
    }

    /// <summary>The columns in order, with the share of the width each gets.</summary>
    private static readonly (Column Column, float Share, bool Admin)[] Columns =
    {
        (Column.Character, 150, false),
        (Column.Username, 120, true),
        (Column.Job, 120, false),
        (Column.Faction, 64, false),
        (Column.Ship, 150, false),
        (Column.Place, 90, false),
        (Column.Health, 76, false),
        (Column.Playtime, 76, true),
    };

    private readonly GhostOrbitLook _look;
    private readonly GhostOrbitSystem _orbit;
    private readonly BoxContainer _headings;
    private readonly ScrollContainer _scroll;
    private readonly BoxContainer _body;
    private readonly Label _empty;
    private readonly Dictionary<Column, Button> _keys = new();
    private readonly Dictionary<NetEntity, Row> _rows = new();
    private bool? _admin;
    private Column _sort = Column.Character;
    private bool _descending;
    private bool _held;
    private NetEntity _picked;

    /// <summary>Raised when somebody is clicked.</summary>
    public event Action<NetEntity>? Chosen;

    /// <summary>The rows, in the order they should stand in.</summary>
    public IEnumerable<GhostOrbitRowButton> Rows => _body.Children.OfType<GhostOrbitRowButton>();

    /// <summary>Everybody in the table, top to bottom.</summary>
    public IEnumerable<GhostOrbitTarget> Shown => _body.Children.OfType<Row>().Select(row => row.Target);

    /// <summary>Whoever was picked with a click or the arrow keys, or null.</summary>
    public GhostOrbitTarget? Picked => _rows.TryGetValue(_picked, out var row) ? row.Target : null;

    public GhostOrbitTable(GhostOrbitLook look, GhostOrbitSystem orbit)
    {
        _look = look;
        _orbit = orbit;
        Orientation = LayoutOrientation.Vertical;
        VerticalExpand = true;
        HorizontalExpand = true;

        _headings = GhostOrbitLook.Across(2);
        _headings.Margin = new Thickness(11, 3, 8, 3);
        AddChild(_headings);

        _scroll = new ScrollContainer { HScrollEnabled = false, VerticalExpand = true, HorizontalExpand = true };
        AddChild(_scroll);
        var column = GhostOrbitLook.Down();
        _scroll.AddChild(column);
        _body = GhostOrbitLook.Down();
        column.AddChild(_body);
        _empty = GhostOrbitLook.Text(look.Skin.TextMuted);
        _empty.Margin = new Thickness(12, 10);
        _empty.Visible = false;
        column.AddChild(_empty);
    }

    /// <summary>Shows everybody the search and the filters leave.</summary>
    /// <param name="settle">Take the new order at once, because the player asked for it.</param>
    /// <param name="empty">What to say when nobody is left.</param>
    public void Show(bool settle, string empty)
    {
        var model = _orbit.Model;
        if (_admin != model.Admin)
            BuildHeadings(model.Admin);

        var frozen = !settle && PointerInside();
        _held = frozen;

        var people = Sorted(model.People());
        var byEntity = new Dictionary<NetEntity, GhostOrbitTarget>();
        foreach (var person in people)
        {
            byEntity[person.Entity] = person;
        }

        foreach (var gone in _rows.Keys.Where(entity => !byEntity.ContainsKey(entity)).ToList())
        {
            _body.RemoveChild(_rows[gone]);
            _rows.Remove(gone);
        }

        var order = GhostOrbitModel.KeepOrder(Shown.Select(person => person.Entity).ToList(), people.Select(person => person.Entity).Distinct().ToList(), frozen);
        for (var i = 0; i < order.Count; i++)
        {
            var entity = order[i];
            if (!_rows.TryGetValue(entity, out var row))
            {
                row = new Row(_look, _orbit, model.Admin);
                row.OnPressed += _ => Press(entity);
                _rows[entity] = row;
                _body.AddChild(row);
            }

            GhostOrbitLook.MoveTo(row, i);

            row.Update(byEntity[entity]);
            row.Picked = entity == _picked;
        }

        _empty.Visible = order.Count == 0;
        GhostOrbitLook.Set(_empty, empty);
    }

    /// <summary>Sorts by a column, and the other way round when it already does.</summary>
    public void SortBy(Column column)
    {
        _descending = _sort == column && !_descending;
        _sort = column;
        foreach (var (of, key) in _keys)
        {
            Caption(key, of);
        }

        Show(settle: true, _empty.Text ?? string.Empty);
        ScrollToTop();
    }

    /// <summary>Moves the picked row up or down, without warping to it.</summary>
    public void Move(int step)
    {
        var rows = _body.Children.OfType<Row>().ToList();
        if (rows.Count == 0)
            return;

        var at = rows.FindIndex(shown => shown.Target.Entity == _picked);
        var row = rows[at < 0 ? step > 0 ? 0 : rows.Count - 1 : Math.Clamp(at + step, 0, rows.Count - 1)];
        Pick(row.Target.Entity);

        var top = row.GlobalPosition.Y - _scroll.GlobalPosition.Y;
        if (top < 0f)
            _scroll.SetScrollValue(new Vector2(0f, _scroll.VScroll + top));
        else if (top + row.Height > _scroll.Height)
            _scroll.SetScrollValue(new Vector2(0f, _scroll.VScroll + top + row.Height - _scroll.Height));
    }

    /// <summary>Takes over the order of the table this one stands in for.</summary>
    public void SortLike(GhostOrbitTable other) => (_sort, _descending) = (other._sort, other._descending);

    public void ScrollToTop() => _scroll.SetScrollValue(Vector2.Zero);

    /// <summary>Lets go of the picked row.</summary>
    public void Unpick() => Pick(NetEntity.Invalid);

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_held && !PointerInside())
            Show(settle: false, _empty.Text ?? string.Empty);
    }

    private void Press(NetEntity entity)
    {
        Pick(entity);
        Chosen?.Invoke(entity);
    }

    private void Pick(NetEntity entity)
    {
        _picked = entity;
        foreach (var (of, row) in _rows)
        {
            row.Picked = of == entity;
        }
    }

    /// <summary>The headings for an admin's table or anybody else's. The rows have other cells then, so they go.</summary>
    private void BuildHeadings(bool admin)
    {
        _admin = admin;
        _headings.RemoveAllChildren();
        _keys.Clear();
        _body.RemoveAllChildren();
        _rows.Clear();
        if (!admin && _sort is Column.Username or Column.Playtime)
            _sort = Column.Character;

        foreach (var (column, share, forAdmins) in Columns)
        {
            if (forAdmins && !admin)
                continue;

            var key = GhostOrbitLook.Key(string.Empty, () => SortBy(column));
            key.ClipText = true;
            key.HorizontalExpand = true;
            key.SizeFlagsStretchRatio = share;
            _keys[column] = key;
            _headings.AddChild(key);
            Caption(key, column);
        }
    }

    private void Caption(Button key, Column column)
    {
        var name = Loc.GetString($"wg-ghost-orbit-column-{column.ToString().ToLowerInvariant()}");
        var sorted = column == _sort;
        GhostOrbitLook.Set(key.Label, sorted
            ? Loc.GetString(_descending ? "wg-ghost-orbit-column-descending" : "wg-ghost-orbit-column-ascending", ("column", name))
            : name);
        key.Label.FontColorOverride = sorted ? _look.Skin.Accent : null;
        key.ToolTip = name;
    }

    private List<GhostOrbitTarget> Sorted(List<GhostOrbitTarget> people)
    {
        var words = StringComparer.CurrentCultureIgnoreCase;
        var ordered = _sort switch
        {
            Column.Health => Order(people, person => person.Damage is { } damage ? 1f - damage : 1f, Comparer<float>.Default),
            Column.Playtime => Order(people, person => person.Playtime ?? TimeSpan.Zero, Comparer<TimeSpan>.Default),
            Column.Username => Order(people, person => person.Username ?? string.Empty, words),
            Column.Job => Order(people, person => person.Detail ?? string.Empty, words),
            Column.Faction => Order(people, person => GhostOrbitModel.Tag(person), words),
            Column.Ship => Order(people, person => _orbit.Model.HullName(person.Hull) ?? string.Empty, words),
            Column.Place => Order(people, person => GhostOrbitModel.PlaceName(person.Place), words),
            _ => Order(people, person => person.Name, words),
        };
        return ordered.ThenBy(person => person.Name, words).ToList();
    }

    private IOrderedEnumerable<GhostOrbitTarget> Order<T>(List<GhostOrbitTarget> people, Func<GhostOrbitTarget, T> key, IComparer<T> comparer)
    {
        return _descending ? people.OrderByDescending(key, comparer) : people.OrderBy(key, comparer);
    }

    private bool PointerInside()
    {
        for (var control = UserInterfaceManager.CurrentlyHovered; control != null; control = control.Parent)
        {
            if (control == _scroll)
                return true;
        }

        return false;
    }

    /// <summary>One person in the table.</summary>
    private sealed class Row : GhostOrbitRowButton
    {
        private readonly GhostOrbitLook _look;
        private readonly GhostOrbitSystem _orbit;
        private readonly Dictionary<Column, GhostOrbitText> _cells = new();
        private readonly Label _star;
        private readonly Label _antagonist;
        private readonly GhostOrbitTag _tag;

        public GhostOrbitTarget Target { get; private set; }

        public Row(GhostOrbitLook look, GhostOrbitSystem orbit, bool admin) : base(look)
        {
            _look = look;
            _orbit = orbit;
            MinHeight = 22;
            var line = GhostOrbitLook.Across(2);
            AddChild(line);

            _star = WGFontAwesome.Label("star", 8);
            _star.FontColorOverride = look.Skin.Accent;
            _antagonist = GhostOrbitLook.Text(look.Skin.Staff, look.Mono);
            _antagonist.Text = Loc.GetString("wg-ghost-orbit-mark-antagonist");
            _tag = new GhostOrbitTag(look);

            foreach (var (column, share, forAdmins) in Columns)
            {
                if (forAdmins && !admin)
                    continue;

                // The margin keeps what is at the end of a cell off the next column.
                var cell = new GhostOrbitNameLine { SizeFlagsStretchRatio = share, Margin = new Thickness(0, 0, 8, 0) };
                line.AddChild(cell);
                if (column == Column.Faction)
                {
                    cell.AddChild(_tag);
                    continue;
                }

                var font = column is Column.Username or Column.Health or Column.Playtime ? look.Mono : null;
                var text = GhostOrbitLook.Fitted(forAdmins ? look.Skin.Staff : look.Skin.Text, font);
                text.Natural = true;
                cell.AddChild(text);
                _cells[column] = text;
                if (column != Column.Character)
                    continue;

                cell.AddChild(_star);
                cell.AddChild(_antagonist);
            }
        }

        public void Update(GhostOrbitTarget target)
        {
            Target = target;
            var skin = _look.Skin;
            var alive = GhostOrbitModel.IsAlive(target);
            var well = alive && target.Category != GhostOrbitCategory.Critical;
            var own = _orbit.Model.OwnedShip(target);

            Say(Column.Character, target.Name, alive ? skin.Text : skin.TextMuted);
            Say(Column.Username, target.Username ?? string.Empty);
            Say(Column.Job, target.Detail ?? string.Empty);
            Say(Column.Ship, _orbit.Model.HullName(target.Hull) ?? string.Empty);
            Say(Column.Place, GhostOrbitModel.PlaceName(target.Place));
            Say(Column.Health, well && target.Damage is { } damage
                ? Loc.GetString("wg-ghost-orbit-percent", ("percent", (int) MathF.Round((1 - damage) * 100)))
                : GhostOrbitModel.Status(target),
                well ? target.Damage is { } hurt ? _look.HealthColor(hurt) : skin.Text : _look.StatusColor(target));
            Say(Column.Playtime, target.Playtime is { } played ? Loc.GetString("wg-ghost-orbit-hours", ("hours", (int) played.TotalHours)) : string.Empty);

            _tag.Set(GhostOrbitModel.Tag(target), target.FactionColor);
            Edge = _look.Edge(target);
            _star.Visible = own != null;
            _antagonist.Visible = target.Antagonist;

            // What a narrow column cuts can be read here.
            var name = own is { } ship ? Loc.GetString("wg-ghost-orbit-owns-tooltip", ("name", target.Name), ("ship", ship.Name)) : target.Name;
            ToolTip = string.Join("\n", new[] { name, target.Username, target.Detail, _orbit.Model.HullName(target.Hull) }.Where(text => !string.IsNullOrEmpty(text)));
        }

        private void Say(Column column, string text, Color? color = null)
        {
            if (!_cells.TryGetValue(column, out var cell))
                return;

            cell.Text = text;
            if (color is { } shade)
                cell.FontColorOverride = shade;
        }
    }
}
