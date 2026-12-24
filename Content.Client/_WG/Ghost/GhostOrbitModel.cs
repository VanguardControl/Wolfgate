using System.Linq;
using System.Numerics;
using Content.Shared._WG.Ghost;
using Robust.Shared.Map;

namespace Content.Client._WG.Ghost;

/// <summary>
/// What the ghost menu knows and how it is grouped, apart from any control: the last list, the search and filters, pins and
/// recent targets, and how far each ship and site is.
/// </summary>
public sealed class GhostOrbitModel
{
    /// <summary>The most recent targets kept, and the most of them shown.</summary>
    private const int RecentCount = 12;
    private const int RecentShown = 5;

    /// <summary>NPC rows past this wait for a narrower search.</summary>
    public const int MaxNpcRows = 150;

    public readonly GhostOrbitFilter Filter = new();
    public GhostMenuGrouping Grouping;

    /// <summary>The key of the group the ghost last picked somebody from, for Next and Previous, or null.</summary>
    public string? TourGroup;

    /// <summary>Pinned targets and the ones orbited last, newest first. They last for the round.</summary>
    public readonly List<NetEntity> Pins = new();
    public readonly List<NetEntity> Recent = new();

    public List<GhostOrbitTarget> Targets { get; private set; } = new();
    public int Npcs { get; private set; }
    public bool NpcsListed { get; private set; }
    public bool Admin { get; private set; }

    private readonly Dictionary<NetEntity, GhostOrbitSite> _sites = new();

    /// <summary>Each target by entity, events left out, and what the search looks through, in the order of <see cref="Targets"/>.</summary>
    private readonly Dictionary<NetEntity, GhostOrbitTarget> _byEntity = new();
    private readonly List<string> _haystacks = new();
    private readonly List<GhostOrbitTarget> _notices = new();

    /// <summary>Distances as last measured. Following somebody would reorder the list all the time otherwise.</summary>
    private readonly Dictionary<NetEntity, float?> _distances = new();
    private MapCoordinates _origin = MapCoordinates.Nullspace;
    private bool _measureNext;

    private int _burrowedLarva;

    /// <summary>Takes in a new list.</summary>
    public void Set(GhostOrbitTargetsEvent ev)
    {
        Targets = ev.Targets;
        Npcs = ev.Npcs;
        NpcsListed = ev.NpcsListed;
        Admin = ev.Admin;
        _burrowedLarva = ev.BurrowedLarva;

        // The distances asked for last were worked out from an older list.
        if (_measureNext)
            _distances.Clear();
        _measureNext = false;

        _sites.Clear();
        foreach (var site in ev.Sites)
        {
            _sites[site.Grid] = site;
        }

        _byEntity.Clear();
        foreach (var target in Targets)
        {
            if (target.Category != GhostOrbitCategory.Interest)
                _byEntity[target.Entity] = target;
        }

        _haystacks.Clear();
        foreach (var target in Targets)
        {
            _haystacks.Add(Haystack(target));
        }

        // The server leaves out what is old or gone, so its notices replace the ones here.
        _notices.Clear();
        foreach (var notice in ev.Notices)
        {
            AddNotice(notice);
        }
    }

    /// <summary>Forgets the list, and with it everything only an admin may know.</summary>
    public void Clear()
    {
        Set(new GhostOrbitTargetsEvent(new List<GhostOrbitTarget>()));
        _distances.Clear();
    }

    /// <summary>Forgets the round.</summary>
    public void Reset()
    {
        Clear();
        Pins.Clear();
        Recent.Clear();
        TourGroup = null;
        Filter.ClearButtons();
        _origin = MapCoordinates.Nullspace;
    }

    /// <summary>Adds a ghost notice to the live events, in place of the same one sent before.</summary>
    public void AddNotice(GhostNoticeEvent notice)
    {
        _notices.RemoveAll(known => known.Entity == notice.Source && known.Name == notice.Title);
        _notices.Insert(0, new GhostOrbitTarget
        {
            Entity = notice.Source,
            Name = notice.Title,
            Detail = notice.Text,
            Prototype = notice.Prototype,
            Category = GhostOrbitCategory.Interest,
            StartedAt = notice.SentAt,
        });

        if (_notices.Count > 16)
            _notices.RemoveAt(_notices.Count - 1);
    }

    public bool TryGet(NetEntity entity, out GhostOrbitTarget target) => _byEntity.TryGetValue(entity, out target);

    /// <summary>The name of a listed ship or site, or null.</summary>
    public string? HullName(NetEntity hull)
    {
        if (!hull.Valid)
            return null;
        if (_sites.TryGetValue(hull, out var site))
            return site.Name;

        return _byEntity.TryGetValue(hull, out var ship) ? ship.Name : null;
    }

    /// <summary>Where a target is: the ship or site it is aboard, else its place.</summary>
    public string Where(GhostOrbitTarget target)
    {
        return (target.Category == GhostOrbitCategory.Ship ? null : HullName(target.Hull)) ?? PlaceName(target.Place);
    }

    /// <summary>The listed ship whose owner a target is, other than the one it is aboard.</summary>
    public GhostOrbitTarget? OwnedShip(GhostOrbitTarget target)
    {
        foreach (var ship in Targets)
        {
            if (ship.Category == GhostOrbitCategory.Ship && ship.Owner.Valid && ship.Owner == target.Entity)
                return ship;
        }

        return null;
    }

    /// <summary>Puts a target at the head of the recent ones.</summary>
    public void Remember(NetEntity entity)
    {
        Recent.Remove(entity);
        Recent.Insert(0, entity);
        if (Recent.Count > RecentCount)
            Recent.RemoveAt(Recent.Count - 1);
    }

    /// <summary>Pins a target, or lets a pinned one go.</summary>
    public void TogglePin(NetEntity entity)
    {
        if (!Pins.Remove(entity))
            Pins.Add(entity);
    }

    /// <summary>Works out how far every ship and site is from here. Until the next call the order rests on it.</summary>
    public void Measure(MapCoordinates origin)
    {
        _origin = origin;
        _measureNext = true;
        _distances.Clear();
    }

    public static bool IsPerson(GhostOrbitTarget target)
    {
        return target.Category is GhostOrbitCategory.Alive or GhostOrbitCategory.Critical or GhostOrbitCategory.Xenonid
            or GhostOrbitCategory.Disconnected or GhostOrbitCategory.Dead;
    }

    public static bool IsAlive(GhostOrbitTarget target)
    {
        return !target.Disconnected && target.Category is GhostOrbitCategory.Alive or GhostOrbitCategory.Critical or GhostOrbitCategory.Xenonid;
    }

    /// <summary>A target's status in a word.</summary>
    public static string Status(GhostOrbitTarget target)
    {
        var category = target.Disconnected ? GhostOrbitCategory.Disconnected : target.Category;
        return Loc.GetString($"wg-ghost-orbit-status-{category.ToString().ToLowerInvariant()}");
    }

    /// <summary>A target's faction tag; the unaligned have one too.</summary>
    public static string Tag(GhostOrbitTarget target)
    {
        return target.FactionTag ?? Loc.GetString("wg-ghost-orbit-tag-independent");
    }

    public static string PlaceName(string? place) => place ?? Loc.GetString("wg-ghost-orbit-place-unknown");

    /// <summary>Everybody the search and the filters leave, for the table.</summary>
    public List<GhostOrbitTarget> People()
    {
        var people = new List<GhostOrbitTarget>();
        for (var i = 0; i < Targets.Count; i++)
        {
            if (IsPerson(Targets[i]) && Shown(i))
                people.Add(Targets[i]);
        }

        return people;
    }

    /// <summary>The menu's sections in order, with only what the search and the filters leave.</summary>
    public List<GhostOrbitGroup> Build()
    {
        var groups = new List<GhostOrbitGroup>();
        AddEvents(groups);
        AddPinned(groups);

        switch (Grouping)
        {
            case GhostMenuGrouping.Faction:
                AddFactions(groups);
                break;
            case GhostMenuGrouping.Status:
                AddStatuses(groups);
                break;
            default:
                AddHulls(groups);
                break;
        }

        AddCategory(groups, GhostOrbitGroup.Ghosts, GhostOrbitCategory.Ghost);
        AddNpcs(groups);
        return groups;
    }

    /// <summary>
    /// The row the search most likely means: a name that is or starts with it, then a name or username with a word that
    /// does, then anything else that matched; the living before the dead.
    /// </summary>
    public GhostOrbitTarget? BestMatch(List<GhostOrbitGroup> groups)
    {
        GhostOrbitTarget? best = null;
        var bestScore = int.MaxValue;
        var query = string.Join(' ', Filter.Words);
        foreach (var group in groups)
        {
            if (group.Key == GhostOrbitGroup.Pinned)
                continue;

            foreach (var row in group.Rows)
            {
                Consider(row);
            }

            // A ship with nobody aboard has a header and no row.
            if (group.Jump.Valid && _byEntity.TryGetValue(group.Jump, out var hull))
                Consider(hull);
        }

        return best;

        void Consider(GhostOrbitTarget target)
        {
            var score = Score(target, query);
            if (score >= bestScore)
                return;

            bestScore = score;
            best = target;
        }
    }

    private static int Score(GhostOrbitTarget target, string query)
    {
        var name = target.Name.ToLowerInvariant();
        var username = target.Username?.ToLowerInvariant() ?? string.Empty;
        var score = 8;
        if (query.Length > 0)
        {
            if (name == query || username == query)
                score = 0;
            else if (name.StartsWith(query, StringComparison.Ordinal))
                score = 2;
            else if (username.StartsWith(query, StringComparison.Ordinal) || name.Split(' ').Any(word => word.StartsWith(query, StringComparison.Ordinal)))
                score = 4;
            else if (name.Contains(query, StringComparison.Ordinal))
                score = 6;
        }

        return target.Category is GhostOrbitCategory.Dead or GhostOrbitCategory.Npc or GhostOrbitCategory.Ghost ? score + 1 : score;
    }

    /// <summary>Whom Next or Previous goes to from a target, by the player's setting. Null when there is nobody else.</summary>
    public NetEntity? Step(List<GhostOrbitGroup> groups, NetEntity from, int step, GhostMenuNext mode)
    {
        var tour = Tour(groups, from, mode);
        if (tour.Count == 0)
            return null;

        var at = tour.IndexOf(from);
        var next = at < 0 ? step > 0 ? 0 : tour.Count - 1 : (at + step + tour.Count) % tour.Count;
        return tour[next] == from ? null : tour[next];
    }

    private List<NetEntity> Tour(List<GhostOrbitGroup> groups, NetEntity from, GhostMenuNext mode)
    {
        switch (mode)
        {
            case GhostMenuNext.MostWatched:
                return Targets.Where(t => t.Category is not (GhostOrbitCategory.Location or GhostOrbitCategory.PlanetPoi or GhostOrbitCategory.Ghost))
                    .OrderByDescending(t => t.Followers)
                    .ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(t => t.Entity)
                    .Distinct()
                    .ToList();
            case GhostMenuNext.EveryoneAlive:
                return PeopleIn(groups, IsAlive);
        }

        // A search is one tour across every group it left.
        if (Filter.Searching)
            return PeopleIn(groups, IsPerson);

        // The group they were picked from. Failing that the one they are in, which for a person is not the events.
        var candidates = groups.Where(group => group.Key == TourGroup)
            .Concat(groups.Where(group => group.Key is not (GhostOrbitGroup.Pinned or GhostOrbitGroup.Events)))
            .Concat(groups.Where(group => group.Key == GhostOrbitGroup.Events && !_byEntity.ContainsKey(from)));
        foreach (var group in candidates)
        {
            var rows = group.Rows.Select(row => row.Entity).Distinct().ToList();
            if (rows.Count > 1 && rows.Contains(from))
                return rows;
        }

        // From a ship, the next ship. From somebody alone in their group, everybody.
        var hulls = groups.Where(group => group.Jump.Valid).Select(group => group.Jump).ToList();
        return hulls.Contains(from) ? hulls : PeopleIn(groups, IsPerson);
    }

    private static List<NetEntity> PeopleIn(List<GhostOrbitGroup> groups, Func<GhostOrbitTarget, bool> which)
    {
        return groups.Where(group => group.Key != GhostOrbitGroup.Pinned)
            .SelectMany(group => group.Rows)
            .Where(which)
            .Select(row => row.Entity)
            .Distinct()
            .ToList();
    }

    /// <summary>
    /// The order to show things in. While it is frozen, what is there keeps its place, what is gone leaves and what is new
    /// goes to the end.
    /// </summary>
    public static List<T> KeepOrder<T>(IReadOnlyList<T> shown, List<T> wanted, bool frozen) where T : notnull
    {
        if (!frozen)
            return wanted;

        var left = new HashSet<T>(wanted);
        var order = new List<T>(wanted.Count);
        foreach (var item in shown)
        {
            if (left.Remove(item))
                order.Add(item);
        }

        foreach (var item in wanted)
        {
            if (left.Remove(item))
                order.Add(item);
        }

        return order;
    }

    private bool Shown(int index)
    {
        var target = Targets[index];
        return Filter.Matches(_haystacks[index]) && Filter.Allows(target, Tag(target), PlaceName(target.Place));
    }

    private string Haystack(GhostOrbitTarget target)
    {
        var words = new List<string>
        {
            target.Name,
            Loc.GetString($"wg-ghost-orbit-search-{(target.Disconnected ? GhostOrbitCategory.Disconnected : target.Category).ToString().ToLowerInvariant()}"),
            PlaceName(target.Place),
        };
        Add(target.Detail);
        Add(target.Faction);
        Add(HullName(target.Hull));
        Add(target.OwnerName);
        Add(target.Username);
        if (IsPerson(target) || target.Category == GhostOrbitCategory.Ship)
            words.Add(Tag(target));

        return string.Join(' ', words).ToLowerInvariant();

        void Add(string? text)
        {
            if (!string.IsNullOrEmpty(text))
                words.Add(text);
        }
    }

    private void AddEvents(List<GhostOrbitGroup> groups)
    {
        if (Filter.Count > 0)
            return;

        var group = new GhostOrbitGroup(GhostOrbitGroup.Events, Loc.GetString("wg-ghost-orbit-group-events"));
        for (var i = 0; i < Targets.Count; i++)
        {
            if (Targets[i].Category == GhostOrbitCategory.Interest && Filter.Matches(_haystacks[i]))
                group.Rows.Add(Targets[i]);
        }

        // A notice about something still listed as an event says nothing new.
        foreach (var notice in _notices)
        {
            if (group.Rows.All(row => row.Entity != notice.Entity) && Filter.Matches($"{notice.Name} {notice.Detail}".ToLowerInvariant()))
                group.Rows.Add(notice);
        }

        var ordered = group.Rows.OrderByDescending(row => row.Urgency)
            .ThenByDescending(row => row.StartedAt ?? TimeSpan.Zero)
            .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        group.Rows.Clear();
        group.Rows.AddRange(ordered);
        AddCounted(groups, group);
    }

    private void AddPinned(List<GhostOrbitGroup> groups)
    {
        if (Filter.Narrowed)
            return;

        var group = new GhostOrbitGroup(GhostOrbitGroup.Pinned, Loc.GetString("wg-ghost-orbit-group-pinned"));
        foreach (var entity in Pins)
        {
            if (_byEntity.TryGetValue(entity, out var target))
                group.Rows.Add(target);
        }

        var recent = 0;
        foreach (var entity in Recent)
        {
            if (recent >= RecentShown)
                break;
            if (Pins.Contains(entity) || !_byEntity.TryGetValue(entity, out var target))
                continue;

            group.Rows.Add(target);
            recent++;
        }

        AddCounted(groups, group);
    }

    /// <summary>A group for each ship and site, nearest first, then one for everybody afloat or on foot in each place.</summary>
    private void AddHulls(List<GhostOrbitGroup> groups)
    {
        var hulls = new Dictionary<string, GhostOrbitGroup>();
        for (var i = 0; i < Targets.Count; i++)
        {
            var target = Targets[i];
            if (target.Category is GhostOrbitCategory.Ghost or GhostOrbitCategory.Npc or GhostOrbitCategory.Interest || !Shown(i))
                continue;

            var group = HullGroup(hulls, target);
            if (target.Category == GhostOrbitCategory.Ship)
                continue;

            group.Rows.Add(target);
            if (IsPerson(target))
                group.Count++;
        }

        foreach (var group in hulls.Values)
        {
            Settle(group);
        }

        groups.AddRange(hulls.Values
            .OrderBy(group => group.Distance == null)
            .ThenBy(group => group.Distance ?? 0f)
            .ThenBy(group => group.PlaceOrder)
            .ThenBy(group => group.Place, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(group => !group.Jump.Valid)
            .ThenBy(group => group.Title, StringComparer.CurrentCultureIgnoreCase));
    }

    private GhostOrbitGroup HullGroup(Dictionary<string, GhostOrbitGroup> hulls, GhostOrbitTarget target)
    {
        var place = PlaceName(target.Place);
        var known = target.Hull.Valid && (_sites.ContainsKey(target.Hull) || _byEntity.ContainsKey(target.Hull));
        var key = known ? $"hull:{target.Hull}" : $"place:{place}";
        if (hulls.TryGetValue(key, out var group))
            return group;

        if (!known)
        {
            // Afloat or on foot. As near as the ghost's own map, after every hull there is a distance to.
            group = new GhostOrbitGroup(key, Loc.GetString("wg-ghost-orbit-group-on-foot", ("place", place)))
            {
                Place = place,
                PlaceOrder = target.PlaceOrder,
                Distance = target.Map == _origin.MapId && target.Map != MapId.Nullspace ? float.MaxValue : null,
            };
        }
        else if (_sites.TryGetValue(target.Hull, out var site))
        {
            group = new GhostOrbitGroup(key, site.Name)
            {
                Place = PlaceName(site.Place),
                PlaceOrder = site.PlaceOrder,
                Jump = site.Grid,
                Distance = DistanceTo(site.Grid, site.Map, site.Position),
            };
        }
        else
        {
            var ship = _byEntity[target.Hull];
            group = new GhostOrbitGroup(key, ship.Name)
            {
                Place = PlaceName(ship.Place),
                PlaceOrder = ship.PlaceOrder,
                Jump = ship.Entity,
                Tag = Tag(ship),
                TagColor = ship.FactionColor,
                OwnerName = ship.OwnerName,
                OwnerUsername = ship.Username,
                Owner = ship.Owner,
                Distance = DistanceTo(ship.Entity, ship.Map, ship.Position),
            };
        }

        hulls[key] = group;
        return group;
    }

    /// <summary>Orders a hull's rows, the owner first, and finds its owner when they are elsewhere.</summary>
    private void Settle(GhostOrbitGroup group)
    {
        group.OwnerAboard = group.Owner.Valid && group.Rows.Any(row => row.Entity == group.Owner);
        if (!group.OwnerAboard && group.Owner.Valid && _byEntity.TryGetValue(group.Owner, out var owner))
            group.OwnerWhere = Where(owner);

        var rows = group.Rows.OrderBy(row => row.Entity != group.Owner)
            .ThenBy(Rank)
            .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        group.Rows.Clear();
        group.Rows.AddRange(rows);

        // The header already goes to a site's only warp point.
        var points = rows.Where(row => row.Category == GhostOrbitCategory.Location).ToList();
        if (points.Count == 0 || !group.Jump.Valid)
            return;

        group.Jump = points[0].Entity;
        if (points.Count == 1)
            group.Rows.Remove(points[0]);
    }

    private float? DistanceTo(NetEntity hull, MapId map, Vector2 position)
    {
        if (_distances.TryGetValue(hull, out var known))
            return known;

        float? distance = map == _origin.MapId && map != MapId.Nullspace ? Vector2.Distance(position, _origin.Position) : null;
        _distances[hull] = distance;
        return distance;
    }

    private void AddFactions(List<GhostOrbitGroup> groups)
    {
        var independent = Loc.GetString("wg-ghost-orbit-faction-independent");
        var members = new List<GhostOrbitTarget>();
        for (var i = 0; i < Targets.Count; i++)
        {
            if ((IsPerson(Targets[i]) && Targets[i].Category != GhostOrbitCategory.Xenonid || Targets[i].Category == GhostOrbitCategory.Ship) && Shown(i))
                members.Add(Targets[i]);
        }

        foreach (var faction in members.GroupBy(t => t.Faction ?? string.Empty)
                     .OrderBy(g => g.Key.Length == 0)
                     .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            var first = faction.First();
            var group = new GhostOrbitGroup($"faction:{faction.Key}", faction.Key.Length > 0 ? faction.Key : independent)
            {
                Tag = Tag(first),
                TagColor = first.FactionColor,
                Count = faction.Count(IsPerson),
            };
            group.Rows.AddRange(faction.OrderBy(Rank).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase));
            groups.Add(group);
        }

        AddCategory(groups, "xenonid", GhostOrbitCategory.Xenonid);
        AddCategory(groups, "places", GhostOrbitCategory.Location, GhostOrbitCategory.PlanetPoi);
    }

    private void AddStatuses(List<GhostOrbitGroup> groups)
    {
        AddCategory(groups, "alive", GhostOrbitCategory.Alive);
        AddCategory(groups, "critical", GhostOrbitCategory.Critical);
        AddCategory(groups, "disconnected", GhostOrbitCategory.Disconnected);
        AddCategory(groups, "dead", GhostOrbitCategory.Dead);
        AddCategory(groups, "xenonid", GhostOrbitCategory.Xenonid);
        AddCategory(groups, "ship", GhostOrbitCategory.Ship);
        AddCategory(groups, "places", GhostOrbitCategory.Location, GhostOrbitCategory.PlanetPoi);
    }

    private void AddCategory(List<GhostOrbitGroup> groups, string key, GhostOrbitCategory category, GhostOrbitCategory? also = null)
    {
        var rows = new List<GhostOrbitTarget>();
        for (var i = 0; i < Targets.Count; i++)
        {
            if ((Targets[i].Category == category || Targets[i].Category == also) && Shown(i))
                rows.Add(Targets[i]);
        }

        // Queen and king first, then by tier; everything else has no order of its own.
        var group = new GhostOrbitGroup(key, Loc.GetString($"wg-ghost-orbit-category-{category.ToString().ToLowerInvariant()}"));
        group.Rows.AddRange(rows.OrderBy(row => row.Order).ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase));
        if (category == GhostOrbitCategory.Xenonid && _burrowedLarva > 0)
            group.Note = Loc.GetString("wg-ghost-orbit-xenonid-larva", ("count", _burrowedLarva));
        AddCounted(groups, group);
    }

    /// <summary>The NPCs: a count until somebody opens the group or searches, and never more rows than are any use.</summary>
    private void AddNpcs(List<GhostOrbitGroup> groups)
    {
        if (Npcs == 0 || Filter.Narrowed && !Filter.Searching)
            return;

        var group = new GhostOrbitGroup(GhostOrbitGroup.Npcs, Loc.GetString("wg-ghost-orbit-category-npc"));
        var found = 0;
        for (var i = 0; i < Targets.Count; i++)
        {
            if (Targets[i].Category != GhostOrbitCategory.Npc || !Shown(i))
                continue;

            found++;
            if (group.Rows.Count < MaxNpcRows)
                group.Rows.Add(Targets[i]);
        }

        if (Filter.Searching && found == 0)
            return;

        group.Count = NpcsListed ? found : Npcs;
        if (found > group.Rows.Count)
            group.Note = Loc.GetString("wg-ghost-orbit-npcs-more", ("count", found - group.Rows.Count));
        groups.Add(group);
    }

    private static void AddCounted(List<GhostOrbitGroup> groups, GhostOrbitGroup group)
    {
        if (group.Rows.Count == 0)
            return;

        group.Count = group.Rows.Count;
        groups.Add(group);
    }

    /// <summary>Players alive first, then critical, xenonids, disconnected and dead; ships and places after them.</summary>
    private static int Rank(GhostOrbitTarget target)
    {
        return target.Category switch
        {
            GhostOrbitCategory.Alive => 0,
            GhostOrbitCategory.Critical => 1,
            GhostOrbitCategory.Xenonid => 2,
            GhostOrbitCategory.Disconnected => 3,
            GhostOrbitCategory.Dead => 4,
            GhostOrbitCategory.Ship => 5,
            _ => 6,
        };
    }
}
