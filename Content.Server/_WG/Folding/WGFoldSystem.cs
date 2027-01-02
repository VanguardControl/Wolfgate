using System.Numerics;
using Content.Server._CE.ZLevels.Core;
using Content.Server.Parallax;
using Content.Shared.GameTicking;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Projectiles;
using Robust.Server.Player;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Folding;

/// <summary>
/// Deletes untouched walls, rails and lamps while nobody is near, and lays them again before anyone can see.
/// Only pieces made wholly of plain components (WGFoldSystem.Plain.cs) that nothing has changed since they were made.
/// </summary>
public sealed partial class WGFoldSystem : EntitySystem
{
    /// <summary>Tiles to a side of the squares that are folded.</summary>
    public const int Side = 8;

    /// <summary>Tiles from a viewer within which everything stands. A screen reaches ten, and what a player is sent some twenty.</summary>
    public const float Reach = 24f;

    /// <summary>Tiles from a viewer within which a square is laid at once, and not a little at a time.</summary>
    private const float Seen = 14f;

    /// <summary>Tiles beyond the reach before a square counts as left.</summary>
    private const float Leave = 12f;

    /// <summary>Tiles moved between two looks from which somebody was put there, and didn't walk.</summary>
    private const float Jump = 4f;

    /// <summary>How long nobody has been near before a square is put away.</summary>
    public static readonly TimeSpan Idle = TimeSpan.FromMinutes(2);

    /// <summary>How often it is looked at who is near what.</summary>
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.5);

    /// <summary>Milliseconds a tick for what is about to be seen, for what may be, and for putting away and looking over.</summary>
    private const double SeenMs = 6, LayMs = 1.5, AwayMs = 1;

    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private CEZLevelsSystem _levels = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [Dependency] private EntityQuery<BiomeComponent> _biomes = default!;
    [Dependency] private EntityQuery<EyeComponent> _eyes = default!;
    [Dependency] private EntityQuery<CEZMapComponent> _layers = default!;
    [Dependency] private EntityQuery<TransformComponent> _xforms = default!;

    /// <summary>Squares to lay, nearest first, and those to put away, as of the last look.</summary>
    private readonly List<(float Distance, Entity<WGFoldedGridComponent, MapGridComponent> Grid, Vector2i Square, WGFold Fold)> _lay = new();
    private readonly Queue<(Entity<WGFoldedGridComponent> Grid, WGFold Fold)> _put = new();

    /// <summary>Where anybody looks from, by map, each place once, and how far they see.</summary>
    private readonly Dictionary<EntityUid, Dictionary<Vector2i, float>> _viewers = new();

    /// <summary>The bounds of every hull on or coming down to one of those maps. She needs whatever she might land on to be there.</summary>
    private readonly List<(EntityUid Map, Box2 Bounds)> _hulls = new();

    /// <summary>Where each player was at the last look.</summary>
    private readonly Dictionary<ICommonSession, (EntityUid Map, Vector2 At)> _last = new();
    private List<Entity<MapGridComponent>> _over = new();

    private readonly System.Diagnostics.Stopwatch _watch = new();
    private readonly HashSet<EntityUid> _found = new();
    private readonly HashSet<Vector2i> _taken = new();
    private TimeSpan _next;
    private int _laid;

    /// <summary>Whether anything is put away. Turned off, everything is laid again.</summary>
    public bool Enabled { get; private set; } = true;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Enabled = true);
        InitializePlain();
    }

    /// <summary>Folds a grid from now on. Changes made before <paramref name="after"/> has passed are kept.</summary>
    public void Take(EntityUid grid, TimeSpan after)
    {
        var folded = EnsureComp<WGFoldedGridComponent>(grid);
        folded.From = _timing.CurTime + after;
        folded.Filing = null;
    }

    /// <summary>Notes a piece that isn't there yet, to be laid when somebody comes near.</summary>
    public void Note(EntityUid grid, EntProtoId proto, Vector2 at)
    {
        var folded = EnsureComp<WGFoldedGridComponent>(grid);
        FoldAt(folded, at).Away.Add(new WGFoldedPiece(proto, at, Angle.Zero, true));
    }

    /// <summary>How many pieces of a grid stand and could be put away, and how many are.</summary>
    public (int Standing, int Away) Count(EntityUid grid)
    {
        var (standing, away) = (0, 0);
        if (TryComp<WGFoldedGridComponent>(grid, out var folded))
        {
            foreach (var fold in folded.Folds.Values)
            {
                standing += fold.Standing.Count;
                away += fold.Away.Count;
            }
        }

        return (standing, away);
    }

    /// <summary>Turns the folding on, or off with everything laid again at once.</summary>
    public void SetEnabled(bool enabled)
    {
        Enabled = enabled;
        if (enabled)
            return;

        _put.Clear();
        var grids = EntityQueryEnumerator<WGFoldedGridComponent, MapGridComponent>();
        while (grids.MoveNext(out var uid, out var folded, out var grid))
        {
            LayAll((uid, folded, grid));
        }
    }

    /// <summary>Lays everything that is put away on a grid, in one tick.</summary>
    public void LayAll(Entity<WGFoldedGridComponent?, MapGridComponent?> grid)
    {
        if (!Resolve(grid, ref grid.Comp1, ref grid.Comp2, false))
            return;

        foreach (var (square, fold) in grid.Comp1.Folds)
        {
            fold.Near = _timing.CurTime;
            Lay((grid, grid.Comp1, grid.Comp2), square, fold, double.MaxValue);
        }
    }

    /// <summary>Lays everything within some tiles of a place, in one tick, for what happens there with nobody near, such as a blast.</summary>
    public void LayAround(EntityCoordinates place, float reach)
    {
        if (_transform.GetGrid(place) is not { } uid || !TryComp<WGFoldedGridComponent>(uid, out var folded) || !TryComp<MapGridComponent>(uid, out var grid))
            return;

        var at = _transform.WithEntityId(place, uid).Position;
        var low = Square(at - new Vector2(reach));
        var high = Square(at + new Vector2(reach));
        for (var x = low.X; x <= high.X; x++)
        for (var y = low.Y; y <= high.Y; y++)
        {
            var square = new Vector2i(x, y);
            if (!folded.Folds.TryGetValue(square, out var fold))
                continue;

            fold.Near = _timing.CurTime;
            Lay((uid, folded, grid), square, fold, double.MaxValue);
        }
    }

    /// <summary>Puts away everything on a grid that can be, in one tick, whoever is near.</summary>
    public void PutAllAway(Entity<WGFoldedGridComponent?> grid)
    {
        if (!Resolve(grid, ref grid.Comp, false))
            return;

        while (grid.Comp.Filing is { Count: > 0 } filing)
        {
            File((grid, grid.Comp), filing.Dequeue());
        }

        foreach (var fold in grid.Comp.Folds.Values)
        {
            while (fold.Standing.Count > 0)
            {
                PutLast((grid, grid.Comp), fold);
            }
        }
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now >= _next || AnyJumped())
        {
            _next = now + LookEvery;
            Look(now);
        }

        LayNear();
        if (Enabled)
            PutLeft(now);
    }

    /// <summary>Finds who is near what: what they need laid, and what nobody has been near for long enough.</summary>
    private void Look(TimeSpan now)
    {
        _lay.Clear();
        _laid = 0;
        _put.Clear();
        _viewers.Clear();
        var maps = EntityQueryEnumerator<WGFoldedGridComponent, TransformComponent>();
        while (maps.MoveNext(out _, out var xform))
        {
            if (xform.MapUid is { } map)
                _viewers.TryAdd(map, new Dictionary<Vector2i, float>());
        }

        if (_viewers.Count == 0)
            return;

        FindViewers();
        FindHulls();
        var grids = EntityQueryEnumerator<WGFoldedGridComponent, MapGridComponent, TransformComponent>();
        while (grids.MoveNext(out var uid, out var folded, out var grid, out var xform))
        {
            // Nothing is put away before it has been looked over.
            Begin((uid, folded), xform, now);
            if (folded.Folds.Count == 0)
                continue;

            if (xform.MapUid is { } map && _viewers.TryGetValue(map, out var viewers))
            {
                var inverse = _transform.GetInvWorldMatrix(xform);
                foreach (var (tile, sees) in viewers)
                {
                    Near((uid, folded, grid), Vector2.Transform(tile + new Vector2(0.5f, 0.5f), inverse), sees, now);
                }

                foreach (var (under, bounds) in _hulls)
                {
                    if (under == map)
                        Under((uid, folded, grid), inverse.TransformBox(bounds), now);
                }
            }

            foreach (var fold in folded.Folds.Values)
            {
                if (fold.Standing.Count > 0 && now - fold.Near > Idle)
                    _put.Enqueue(((uid, folded), fold));
            }
        }

        _lay.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
    }

    /// <summary>Whether somebody has been put down somewhere else on one of the maps since the last look.</summary>
    private bool AnyJumped()
    {
        if (_viewers.Count == 0)
            return false;

        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is { } body && _xforms.TryComp(body, out var xform) && xform.MapUid is { } map && _viewers.ContainsKey(map)
                && (!_last.TryGetValue(session, out var last) || last.Map != map || (_transform.GetWorldPosition(xform) - last.At).LengthSquared() > Jump * Jump))
                return true;
        }

        return false;
    }

    private void FindHulls()
    {
        _hulls.Clear();
        var hulls = EntityQueryEnumerator<MapGridComponent, TransformComponent>();
        while (hulls.MoveNext(out var uid, out var hull, out var xform))
        {
            if (xform.MapUid is not { } map || uid == map || HasComp<WGFoldedGridComponent>(uid))
                continue;

            var here = _viewers.ContainsKey(map);
            var below = _layers.TryComp(map, out var layer) && _levels.TryMapOffset((map, layer), -1, out var lower) && _viewers.ContainsKey(lower) ? lower : (EntityUid?) null;
            // Between two storeys she is on a map of her own.
            if (TryComp<CEZTransitMapComponent>(map, out var gap) && gap.LowerMap is { } foot && _viewers.ContainsKey(foot))
                below = foot;
            if (!here && below == null)
                continue;

            var bounds = _transform.GetWorldMatrix(xform).TransformBox(hull.LocalAABB).Enlarged(Side);
            if (here)
                _hulls.Add((map, bounds));
            if (below is { } ground)
                _hulls.Add((ground, bounds));
        }
    }

    /// <summary>Has every square laid that a hull is over.</summary>
    private void Under(Entity<WGFoldedGridComponent, MapGridComponent> grid, Box2 hull, TimeSpan now)
    {
        var low = Square(hull.BottomLeft);
        var high = Square(hull.TopRight);
        for (var x = low.X; x <= high.X; x++)
        for (var y = low.Y; y <= high.Y; y++)
        {
            var square = new Vector2i(x, y);
            if (!grid.Comp1.Folds.TryGetValue(square, out var fold))
                continue;

            fold.Near = now;
            if (fold.Away.Count > 0)
                _lay.Add((0f, grid, square, fold));
        }
    }

    /// <summary>Everybody who looks at one of the maps in question, and every shot on them, which has to have something to hit.</summary>
    private void FindViewers()
    {
        _last.Clear();
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is { } body)
            {
                AddViewer(body);
                if (_xforms.TryComp(body, out var at) && at.MapUid is { } where)
                    _last[session] = (where, _transform.GetWorldPosition(at));
            }

            foreach (var eye in session.ViewSubscriptions)
            {
                AddViewer(eye);
            }
        }

        var shots = EntityQueryEnumerator<ProjectileComponent, TransformComponent>();
        while (shots.MoveNext(out var shot, out var xform))
        {
            // A spear or a loaf is one only once it has been shot.
            if (!shot.OnlyCollideWhenShot || shot.Weapon != null)
                AddShot(xform);
        }

        return;

        void AddShot(TransformComponent xform)
        {
            if (xform.MapUid is { } map && _viewers.TryGetValue(map, out var tiles))
                tiles.TryAdd(_transform.GetWorldPosition(xform).Floored(), 0f);
        }
    }

    private void AddViewer(EntityUid uid)
    {
        if (!_xforms.TryComp(uid, out var xform) || xform.MapUid is not { } map)
            return;

        // Whoever has a wider view is sent more, and an eye on another storey less.
        var sees = _eyes.TryComp(uid, out var eye) ? Math.Max(Seen - Reach, (eye.PvsScale - 1f) * Seen) : 0f;
        var tile = _transform.GetWorldPosition(xform).Floored();
        AddViewer(map, tile, sees);
        if (!_layers.TryComp(map, out var layer))
            return;

        // The storeys over and under them are a stair or a fall away. Whoever sees down to one has an eye there.
        for (var off = -1; off <= 1; off += 2)
        {
            if (_levels.TryMapOffset((map, layer), off, out var other))
                AddViewer(other, tile, Seen - Reach);
        }
    }

    private void AddViewer(EntityUid map, Vector2i tile, float sees)
    {
        if (_viewers.TryGetValue(map, out var tiles))
            tiles[tile] = tiles.TryGetValue(tile, out var known) ? Math.Max(sees, known) : sees;
    }

    /// <summary>Marks every square within a viewer's reach, and has those laid that are put away.</summary>
    private void Near(Entity<WGFoldedGridComponent, MapGridComponent> grid, Vector2 at, float sees, TimeSpan now)
    {
        var reach = Reach + sees;
        var low = Square(at - new Vector2(reach + Leave));
        var high = Square(at + new Vector2(reach + Leave));
        for (var x = low.X; x <= high.X; x++)
        for (var y = low.Y; y <= high.Y; y++)
        {
            var square = new Vector2i(x, y);
            if (!grid.Comp1.Folds.TryGetValue(square, out var fold))
                continue;

            fold.Near = now;
            if (fold.Away.Count == 0)
                continue;

            var corner = (Vector2) square * Side;
            var off = Vector2.Max(Vector2.Max(corner - at, at - corner - new Vector2(Side)), Vector2.Zero);
            var distance = Math.Max(off.X, off.Y) - sees;
            if (distance <= Reach)
                _lay.Add((distance, grid, square, fold));
        }
    }

    /// <summary>Lays what is wanted, nearest first, within the tick's time.</summary>
    private void LayNear()
    {
        if (_laid >= _lay.Count)
            return;

        _watch.Restart();
        while (_laid < _lay.Count)
        {
            var (distance, grid, square, fold) = _lay[_laid];
            var most = distance <= Seen ? SeenMs : LayMs;
            if (_watch.Elapsed.TotalMilliseconds >= most)
                return;

            if (TerminatingOrDeleted(grid) || Lay(grid, square, fold, most))
                _laid++;
        }
    }

    /// <summary>Lays a square's pieces until the time is up; false if some are still to come.</summary>
    private bool Lay(Entity<WGFoldedGridComponent, MapGridComponent> grid, Vector2i square, WGFold fold, double most)
    {
        if (fold.Away.Count == 0)
            return true;

        FindTaken(grid, square);
        for (var i = fold.Away.Count - 1; i >= 0; i--)
        {
            if (_watch.Elapsed.TotalMilliseconds >= most)
                return false;

            var piece = fold.Away[i];
            // Whoever stands where it goes isn't walled in: it waits until they have moved.
            if (_taken.Contains(piece.At.Floored()))
                continue;

            fold.Away.RemoveSwap(i);
            // Its floor has gone from under it meanwhile.
            if (piece.Anchored && (!_maps.TryGetTileRef(grid, grid.Comp2, piece.At.Floored(), out var tile) || tile.Tile.IsEmpty))
                continue;

            var uid = SpawnAttachedTo(piece.Proto, new EntityCoordinates(grid, piece.At), rotation: piece.Turn);
            var xform = Transform(uid);
            if (piece.Anchored && !xform.Anchored)
                _transform.AnchorEntity(uid, xform);
            else if (!piece.Anchored && xform.Anchored)
                _transform.Unanchor(uid, xform);

            // What starts up with it may mark it once more on the next tick.
            fold.Standing.Add((uid, new GameTick(_timing.CurTick.Value + 1)));
        }

        return true;
    }

    /// <summary>The tiles of a square that somebody stands on, or a hull.</summary>
    private void FindTaken(EntityUid grid, Vector2i square)
    {
        _taken.Clear();
        _found.Clear();
        _lookup.GetLocalEntitiesIntersecting(grid, Box2.FromDimensions((Vector2) square * Side, new Vector2(Side)), _found, LookupFlags.Dynamic);
        foreach (var uid in _found)
        {
            if ((HasComp<MobStateComponent>(uid) || HasComp<InputMoverComponent>(uid)) && Transform(uid) is { } xform && xform.ParentUid == grid)
                _taken.Add(xform.LocalPosition.Floored());
        }

        var corner = square * Side;
        _over.Clear();
        _maps.FindGridsIntersecting(Transform(grid).MapID, _transform.GetWorldMatrix(grid).TransformBox(Box2.FromDimensions(corner, new Vector2(Side))), ref _over, approx: true, includeMap: false);
        foreach (var hull in _over)
        {
            if (hull.Owner == grid || HasComp<WGFoldedGridComponent>(hull))
                continue;

            for (var x = 0; x < Side; x++)
            for (var y = 0; y < Side; y++)
            {
                var tile = corner + new Vector2i(x, y);
                var at = _transform.ToMapCoordinates(new EntityCoordinates(grid, tile + new Vector2(0.5f, 0.5f)));
                if (_maps.TryGetTileRef(hull, hull.Comp, _maps.MapToGrid(hull, at).Position.Floored(), out var deck) && !deck.Tile.IsEmpty)
                    _taken.Add(tile);
            }
        }
    }

    /// <summary>Looks over what stands on the grids taken, and puts away what has been left, within the tick's time.</summary>
    private void PutLeft(TimeSpan now)
    {
        _watch.Restart();
        var grids = EntityQueryEnumerator<WGFoldedGridComponent>();
        while (grids.MoveNext(out var uid, out var folded))
        {
            while (folded.Filing is { Count: > 0 } filing)
            {
                File((uid, folded), filing.Dequeue(), now);
                if (_watch.Elapsed.TotalMilliseconds >= AwayMs)
                    return;
            }
        }

        while (_put.TryPeek(out var next))
        {
            var (grid, fold) = next;
            if (TerminatingOrDeleted(grid) || fold.Standing.Count == 0)
            {
                _put.Dequeue();
                continue;
            }

            PutLast(grid, fold);
            if (_watch.Elapsed.TotalMilliseconds >= AwayMs)
                return;
        }
    }

    private void Begin(Entity<WGFoldedGridComponent> grid, TransformComponent xform, TimeSpan now)
    {
        if (grid.Comp.Filing != null || grid.Comp.From == TimeSpan.Zero || now < grid.Comp.From)
            return;

        grid.Comp.Filing = new Queue<EntityUid>(xform.ChildCount);
        var children = xform.ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            grid.Comp.Filing.Enqueue(child);
        }
    }

    /// <summary>Notes a piece as one that can be put away, if it is.</summary>
    private void File(Entity<WGFoldedGridComponent> grid, EntityUid uid, TimeSpan now = default)
    {
        if (TerminatingOrDeleted(uid) || !_xforms.TryComp(uid, out var xform) || xform.ParentUid != grid.Owner || !IsPlain(uid, xform))
            return;

        // What the ground grows is put away with it.
        if (_biomes.TryComp(grid, out var biome) && _biome.WgIsBiomeSpawned((grid, biome), uid, xform.LocalPosition.Floored()))
            return;

        var fold = FoldAt(grid.Comp, xform.LocalPosition);
        if (fold.Near == TimeSpan.Zero)
            fold.Near = now;
        fold.Standing.Add((uid, MetaData(uid).EntityLastModifiedTick));
    }

    /// <summary>Puts away the last piece on a square's list, or strikes it off if anything has happened to it.</summary>
    private void PutLast(Entity<WGFoldedGridComponent> grid, WGFold fold)
    {
        var (uid, made) = fold.Standing[^1];
        fold.Standing.RemoveAt(fold.Standing.Count - 1);
        if (TerminatingOrDeleted(uid) || !_xforms.TryComp(uid, out var xform) || xform.ParentUid != grid.Owner
            || MetaData(uid).EntityLastModifiedTick > made || !IsPlain(uid, xform))
            return;

        fold.Away.Add(new WGFoldedPiece(MetaData(uid).EntityPrototype!.ID, xform.LocalPosition, xform.LocalRotation, xform.Anchored));
        Del(uid);
    }

    private static WGFold FoldAt(WGFoldedGridComponent folded, Vector2 at)
    {
        return folded.Folds.GetOrNew(Square(at));
    }

    private static Vector2i Square(Vector2 at)
    {
        return new Vector2i((int) MathF.Floor(at.X / Side), (int) MathF.Floor(at.Y / Side));
    }
}
