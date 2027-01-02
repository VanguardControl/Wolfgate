using System.Linq;
using System.Numerics;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared._WG.Psionics.Response;
using Content.Shared.Mobs.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server._WG.Psionics.Lab;

/// <summary>
/// After hours. Now and then the empty floor lights by itself: a trail crosses it to a cell that burnt out, stays there a
/// while and goes. The console's switch makes no difference to it.
/// </summary>
public sealed partial class WGLivingFloorSystem
{
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>Its light: no colour anyone has been assigned.</summary>
    private static readonly Color VisitorColour = Color.FromHex("#C9D2DC");

    private const string VisitorPrototype = "WGFloorVisitor";
    private const string VisitorWord = "STILL";
    private const float VisitorStrength = 0.7f;
    private const float WriteChance = 0.35f;
    private const float WatchRange = 12f;

    private static readonly TimeSpan VisitCheck = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Stride = TimeSpan.FromSeconds(1.1);
    private static readonly TimeSpan Linger = TimeSpan.FromSeconds(7);
    private static readonly Vector2i[] Steps = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

    private TimeSpan _nextVisit;

    /// <summary>Local projections use one row per word, so the full phrase fits in the test bay.</summary>
    public bool Project(Entity<MapGridComponent> grid, Vector2i near, WGFieldResponseFloorAct act)
    {
        if (act == WGFieldResponseFloorAct.Visit)
            return Visit(grid, near) != null;

        var phrase = act switch
        {
            WGFieldResponseFloorAct.Still => Loc.GetString("wg-response-panel-floor-still"),
            WGFieldResponseFloorAct.Listen => Loc.GetString("wg-response-panel-floor-listen"),
            WGFieldResponseFloorAct.Enough => Loc.GetString("wg-response-panel-floor-enough"),
            _ => string.Empty,
        };

        var cells = Cells(grid, near);
        cells.RemoveWhere(c => CellAt(grid, c) is { Comp.Mended: false });
        var letters = LayWords(cells, phrase);
        if (letters.Count == 0)
            return false;

        var ev = new WGFloorWritingEvent(GetNetEntity(grid), letters, WGPsionics.FieldBlue, 6f);
        RaiseNetworkEvent(ev, Filter.Pvs(_map.GridTileToLocal(grid, grid, letters[0].At), entityMan: EntityManager));
        return true;
    }

    /// <summary>Fit the complete inscription around the middle without crossing gaps or dead cells.</summary>
    internal static List<WGFloorLetter> LayWords(HashSet<Vector2i> cells, string phrase)
    {
        var letters = new List<WGFloorLetter>();
        var words = phrase.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || words.Any(word => !word.All(char.IsAsciiLetter)))
            return letters;

        var middle = Middle(cells);
        var distance = float.MaxValue;
        Vector2i? centre = null;
        var offsets = new List<WGFloorLetter>();
        for (var row = 0; row < words.Length; row++)
        {
            var word = words[row];
            for (var i = 0; i < word.Length; i++)
                offsets.Add(new WGFloorLetter(new Vector2i(i - word.Length / 2, words.Length / 2 - row), word[i]));
        }

        foreach (var cell in cells)
        {
            var d = Vector2.DistanceSquared(cell, middle);
            if (d >= distance || !offsets.All(letter => cells.Contains(cell + letter.At)))
                continue;
            centre = cell;
            distance = d;
        }

        if (centre is { } at)
        {
            foreach (var letter in offsets)
                letters.Add(new WGFloorLetter(at + letter.At, letter.Letter));
        }
        return letters;
    }

    private void UpdateVisitors()
    {
        var now = _timing.CurTime;
        var visitors = EntityQueryEnumerator<WGFloorVisitorComponent, TransformComponent>();
        while (visitors.MoveNext(out var uid, out var visitor, out var xform))
        {
            if (now >= visitor.NextStep && !Step((uid, visitor), xform, now))
                continue;

            Feel(uid, VisitorColour, VisitorStrength, visitor.Path.Count == 0);
        }

        if (now < _nextVisit)
            return;

        _nextVisit = now + VisitCheck;
        var chance = _cfg.GetCVar(WGPsionicsCVars.FloorVisitChance);
        if (chance <= 0f)
            return;

        var consoles = EntityQueryEnumerator<WGEsperLabControlComponent>();
        while (consoles.MoveNext(out var uid, out var console))
        {
            if (_random.Prob(Math.Min(chance, 1f)) && Nearest(uid, (int) console.Range) is { } floor && Watched(floor.Grid, floor.At))
                Visit(floor.Grid, floor.At);
        }
    }

    /// <summary>Moves a trail on one cell. False once it has gone.</summary>
    private bool Step(Entity<WGFloorVisitorComponent> ent, TransformComponent xform, TimeSpan now)
    {
        if (ent.Comp.Path.TryDequeue(out var next))
        {
            _transform.SetLocalPosition(ent, new Vector2(next.X + 0.5f, next.Y + 0.5f), xform);
            ent.Comp.NextStep = now + (ent.Comp.Path.Count == 0 ? Linger : Stride);
            return true;
        }

        if (ent.Comp.Writes && xform.GridUid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
            Write((gridUid, grid), _map.TileIndicesFor(gridUid, grid, xform.Coordinates), VisitorWord, VisitorColour);
        QueueDel(ent);
        return false;
    }

    /// <summary>Nobody is on the floor, and somebody living is near enough to see it.</summary>
    private bool Watched(Entity<MapGridComponent> grid, Vector2i at)
    {
        var cells = Cells(grid, at);
        var watched = false;
        var people = EntityQueryEnumerator<ActorComponent, MobStateComponent, TransformComponent>();
        while (people.MoveNext(out var uid, out _, out var state, out var xform))
        {
            if (xform.GridUid != grid.Owner || !_mobs.IsAlive(uid, state))
                continue;

            var here = _map.TileIndicesFor(grid, grid, xform.Coordinates);
            if (cells.Contains(here))
                return false;
            watched |= cells.Any(c => ((Vector2) (c - here)).Length() <= WatchRange);
        }

        return watched;
    }

    /// <summary>Lights a trail across the floor: from its edge to a burnt cell, or to the middle if it has none.</summary>
    public EntityUid? Visit(Entity<MapGridComponent> grid, Vector2i near, bool? writes = null)
    {
        var cells = Cells(grid, near);
        if (cells.Count < 2)
            return null;

        var broken = cells.Where(c => CellAt(grid, c) is { Comp.Mended: false }).ToList();
        var walkable = cells.Except(broken).ToHashSet();
        var edge = walkable.Where(c => Steps.Any(s => !cells.Contains(c + s))).ToList();
        if (edge.Count == 0)
            return null;

        var from = _random.Pick(edge);
        var goal = broken.Count > 0 ? (Vector2) _random.Pick(broken) : Middle(cells);
        var path = Path(walkable, from, goal);
        var visitor = SpawnAttachedTo(VisitorPrototype, _map.GridTileToLocal(grid, grid, from));
        var comp = EnsureComp<WGFloorVisitorComponent>(visitor);
        comp.Path = path;
        comp.Writes = writes ?? _random.Prob(WriteChance);
        comp.NextStep = _timing.CurTime + Stride;
        return visitor;
    }

    /// <summary>The steps from one cell to the walkable one nearest a goal, without the cell they start on.</summary>
    private static Queue<Vector2i> Path(HashSet<Vector2i> walkable, Vector2i from, Vector2 goal)
    {
        var came = new Dictionary<Vector2i, Vector2i> { [from] = from };
        var next = new Queue<Vector2i>();
        next.Enqueue(from);
        var end = from;
        while (next.TryDequeue(out var at))
        {
            if ((at - goal).LengthSquared() < (end - goal).LengthSquared())
                end = at;

            foreach (var step in Steps)
            {
                if (walkable.Contains(at + step) && came.TryAdd(at + step, at))
                    next.Enqueue(at + step);
            }
        }

        var path = new List<Vector2i>();
        for (var at = end; at != from; at = came[at])
            path.Add(at);
        path.Reverse();
        return new Queue<Vector2i>(path);
    }
}

/// <summary>A trail of light that crosses the sensor floor by itself.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGFloorVisitorComponent : Component
{
    /// <summary>The cells it has still to cross.</summary>
    public Queue<Vector2i> Path = new();

    /// <summary>The floor writes a word where it ended.</summary>
    public bool Writes;

    [DataField, AutoPausedField]
    public TimeSpan NextStep;
}
