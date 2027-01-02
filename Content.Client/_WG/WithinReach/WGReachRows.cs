using Content.Shared._WG.WithinReach;

namespace Content.Client._WG.WithinReach;

/// <summary>A row of the list: things that are the same.</summary>
public sealed class WGReachRow(WGReachKey key, WGItemKinds kinds)
{
    public readonly WGReachKey Key = key;

    /// <summary>The kinds of its things. They can change, as when this client has only just read them all.</summary>
    public WGItemKinds Kinds = kinds;

    public readonly List<EntityUid> Items = new();

    /// <summary>What the picture shows. Kept when the last item is gone.</summary>
    public EntityUid Shown;

    /// <summary>Whether nothing of it is left, and it only stands there so that the others don't move.</summary>
    public bool Gone => Items.Count == 0;
}

/// <summary>What the window lists: the filters, and the rows that hold still while the pointer is on them.</summary>
public sealed class WGReachRows
{
    private readonly Dictionary<WGReachKey, WGReachRow> _byKey = new();
    private readonly List<WGReachRow> _rows = new();

    public IReadOnlyList<WGReachRow> Rows => _rows;

    /// <summary>The number of items in all rows.</summary>
    public int Count { get; private set; }

    /// <summary>Whether a thing passes the filters.</summary>
    public static bool Fits(WGReachThing thing, WGReachPlaceId place, WGItemKinds kind, string search)
    {
        var there = place.Kind switch
        {
            WGReachPlaceKind.Everything => thing.Place.Kind != WGReachPlaceKind.Bag,
            WGReachPlaceKind.Spot => thing.AtSpot,
            _ => thing.Place == place,
        };

        return there && (kind == WGItemKinds.None || (thing.Kinds & kind) != 0) &&
               (search.Length == 0 || thing.Key.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>
    /// Puts the things that pass the filters into rows. While held, every row keeps its place: one whose things are gone
    /// stays as such, and new ones go to the end.
    /// </summary>
    public void Update(IReadOnlyList<WGReachThing> things, WGReachPlaceId place, WGItemKinds kind, string search, bool hold)
    {
        foreach (var row in _rows)
        {
            row.Items.Clear();
        }

        Count = 0;
        foreach (var thing in things)
        {
            if (!Fits(thing, place, kind, search))
                continue;

            if (!_byKey.TryGetValue(thing.Key, out var row))
            {
                _byKey[thing.Key] = row = new WGReachRow(thing.Key, thing.Kinds);
                _rows.Add(row);
            }

            row.Kinds = row.Gone ? thing.Kinds : row.Kinds | thing.Kinds;
            row.Items.Add(thing.Uid);
            Count++;
        }

        foreach (var row in _rows)
        {
            // The lookup gives them in any order, and the picture shouldn't change with it.
            row.Items.Sort();
            if (!row.Gone && !row.Items.Contains(row.Shown))
                row.Shown = row.Items[0];
        }

        if (hold)
            return;

        for (var i = _rows.Count - 1; i >= 0; i--)
        {
            if (!_rows[i].Gone)
                continue;

            _byKey.Remove(_rows[i].Key);
            _rows.RemoveAt(i);
        }

        _rows.Sort(Compare);
    }

    public void Clear()
    {
        _rows.Clear();
        _byKey.Clear();
        Count = 0;
    }

    private static int Compare(WGReachRow a, WGReachRow b)
    {
        var order = SharedWGItemKindSystem.Order(a.Kinds).CompareTo(SharedWGItemKindSystem.Order(b.Kinds));
        if (order == 0)
            order = string.Compare(a.Key.Name, b.Key.Name, StringComparison.CurrentCultureIgnoreCase);
        if (order == 0)
            order = string.CompareOrdinal(a.Key.Description, b.Key.Description);

        return order == 0 ? a.Key.Looks.CompareTo(b.Key.Looks) : order;
    }
}
