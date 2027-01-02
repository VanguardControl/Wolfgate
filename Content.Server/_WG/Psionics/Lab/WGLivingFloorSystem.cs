using System.Linq;
using System.Numerics;
using Content.Server._WG.Noise;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.Mobs.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Lab;

/// <summary>
/// Decides whom the lab's sensor floor feels. The light itself is the client's: this only marks the bodies that make it.
/// The floor needs no power, since whoever stands on it brings their own.
/// </summary>
public sealed partial class WGLivingFloorSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private MapSystem _map = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGEsperLabSystem _lab = default!;
    [Dependency] private WGMeditationChamberSystem _chamber = default!;
    [Dependency] private WGNoiseSystem _noise = default!;

    private const float Tick = 0.2f;

    /// <summary>The most cells looked at when the floor is searched, whatever its size.</summary>
    private const int Largest = 600;

    /// <summary>What the cat gives off, in each of the places she is.</summary>
    private static readonly Color CatColour = Color.FromHex("#CDBEFF");
    private const float CatStrength = 0.45f;

    private float _accumulator;
    private readonly HashSet<EntityUid> _felt = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicBlackoutEvent>(OnBlackout);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _accumulator += frameTime;
        if (_accumulator < Tick)
            return;

        _accumulator = 0f;
        _felt.Clear();
        var psions = EntityQueryEnumerator<WGPsionComponent, TransformComponent>();
        while (psions.MoveNext(out var uid, out var psion, out var xform))
        {
            if (OnFloor((uid, xform), WGLivingFloor.Near))
                Feel(uid, WGLivingFloor.Readable(psion.Colour), Strength((uid, psion), xform), psion.Still);
        }

        // One cat is only a cat. The floor notices when there are two of her.
        var cats = EntityQueryEnumerator<WGEsperLabCatComponent, TransformComponent>();
        while (cats.MoveNext(out var uid, out var cat, out var xform))
        {
            if (cat.Other != null && OnFloor((uid, xform), 0))
                Feel(uid, CatColour, CatStrength, false);
        }

        UpdateVisitors();

        var felt = EntityQueryEnumerator<WGFloorPresenceComponent>();
        while (felt.MoveNext(out var uid, out _))
        {
            if (!_felt.Contains(uid))
                RemCompDeferred<WGFloorPresenceComponent>(uid);
        }
    }

    private void Feel(EntityUid uid, Color colour, float strength, bool still)
    {
        if (strength <= 0f)
            return;

        _felt.Add(uid);
        var presence = EnsureComp<WGFloorPresenceComponent>(uid);
        if (presence.Colour == colour && presence.Still == still && MathHelper.CloseTo(presence.Strength, strength))
            return;

        presence.Colour = colour;
        presence.Strength = strength;
        presence.Still = still;
        Dirty(uid, presence);
    }

    /// <summary>
    /// How much of an Esper reaches the floor, 0 to 1. Everybody who has awakened lights it, faintly if the field can
    /// hardly pass through them. A latent never does, so nobody is found out by crossing a room.
    /// </summary>
    private float Strength(Entity<WGPsionComponent> ent, TransformComponent xform)
    {
        var psion = ent.Comp;
        if (psion.Rank <= 0 || _mobs.IsDead(ent) || HasComp<WGPsionicSunkComponent>(ent) || _chamber.SealedIn(ent) != null
            || !SwitchedOn(ent, xform))
            return 0f;

        if (psion.BurnoutRemaining > 0f || psion.StilledUntil > _timing.CurTime
            || psion.Interference >= WGEsperInterferenceLevel.Suppress)
            return WGLivingFloor.Faint;

        var strength = WGLivingFloor.Quiet(_lab.Band(_noise.LoudnessFor(ent)));
        return psion.Interference == WGEsperInterferenceLevel.Dampen ? Math.Max(WGLivingFloor.Faint, strength * 0.6f) : strength;
    }

    /// <summary>Whether no console in reach has the floor turned off.</summary>
    private bool SwitchedOn(EntityUid uid, TransformComponent xform)
    {
        var here = _transform.GetWorldPosition(xform);
        var consoles = EntityQueryEnumerator<WGEsperLabControlComponent, TransformComponent>();
        while (consoles.MoveNext(out _, out var console, out var other))
        {
            if (!console.Floor && other.GridUid == xform.GridUid
                               && (_transform.GetWorldPosition(other) - here).Length() <= console.Range)
                return false;
        }

        return true;
    }

    private bool Sensitive(Entity<MapGridComponent> grid, Vector2i at)
    {
        return _map.TryGetTileRef(grid, grid, at, out var found)
               && _prototypes.HasIndex<WGLivingTilePrototype>(_tiles[found.Tile.TypeId].ID);
    }

    /// <summary>Whether something stands on the sensor floor, or within this many tiles of it.</summary>
    public bool OnFloor(Entity<TransformComponent> ent, int near)
    {
        if (ent.Comp.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        var at = _map.TileIndicesFor(gridUid, grid, ent.Comp.Coordinates);
        for (var x = -near; x <= near; x++)
        for (var y = -near; y <= near; y++)
        {
            if (Sensitive((gridUid, grid), at + new Vector2i(x, y)))
                return true;
        }

        return false;
    }

    /// <summary>Every cell of the floor joined to this one.</summary>
    public HashSet<Vector2i> Cells(Entity<MapGridComponent> grid, Vector2i from)
    {
        var found = new HashSet<Vector2i>();
        if (!Sensitive(grid, from))
            return found;

        var next = new Queue<Vector2i>();
        found.Add(from);
        next.Enqueue(from);
        while (next.TryDequeue(out var at) && found.Count < Largest)
        {
            foreach (var step in Steps)
            {
                if (!found.Contains(at + step) && Sensitive(grid, at + step))
                {
                    found.Add(at + step);
                    next.Enqueue(at + step);
                }
            }
        }

        return found;
    }

    /// <summary>The nearest cell of any sensor floor within this many tiles, if there is one.</summary>
    public (Entity<MapGridComponent> Grid, Vector2i At)? Nearest(EntityUid uid, int range)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return null;

        var here = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        Vector2i? best = null;
        for (var x = -range; x <= range; x++)
        for (var y = -range; y <= range; y++)
        {
            var off = new Vector2i(x, y);
            if ((best is not { } b || off.LengthSquared < (b - here).LengthSquared) && Sensitive((gridUid, grid), here + off))
                best = here + off;
        }

        return best is { } at ? ((gridUid, grid), at) : null;
    }

    #region Cells that burn out

    private void OnBlackout(ref WGPsionicBlackoutEvent args)
    {
        Burn(args.Psion);
    }

    /// <summary>Burns out the sensor cell under somebody. Gold mends it, and a mended cell can burn again.</summary>
    public EntityUid? Burn(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return null;

        var at = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        if (!Sensitive((gridUid, grid), at))
            return null;

        if (CellAt((gridUid, grid), at) is { } cell)
        {
            if (!cell.Comp.Mended)
                return null;
            QueueDel(cell);
        }

        return SpawnAttachedTo("WGEsperLabCellBurnt", _map.GridTileToLocal(gridUid, grid, at));
    }

    /// <summary>The burnt or mended cell on a tile, if its floor was ever burnt there.</summary>
    public Entity<WGFloorCellComponent>? CellAt(Entity<MapGridComponent> grid, Vector2i at)
    {
        foreach (var uid in _map.GetAnchoredEntities(grid, grid, at))
        {
            if (TryComp<WGFloorCellComponent>(uid, out var cell) && !TerminatingOrDeleted(uid))
                return (uid, cell);
        }

        return null;
    }

    #endregion

    #region Writing

    /// <summary>
    /// Writes words into the floor in Silence code, one letter to a cell, in the row nearest the middle that has room.
    /// </summary>
    public bool Write(Entity<MapGridComponent> grid, Vector2i near, string text, Color colour, float seconds = 6f)
    {
        var letters = new string(text.Where(c => char.IsAsciiLetter(c) || c == ' ').ToArray()).Trim().ToLowerInvariant();
        if (letters.Length == 0 || Row(grid, near, letters.Length) is not { } start)
            return false;

        var cells = new List<WGFloorLetter>();
        for (var i = 0; i < letters.Length; i++)
        {
            if (letters[i] != ' ')
                cells.Add(new WGFloorLetter(start + new Vector2i(i, 0), letters[i]));
        }

        var ev = new WGFloorWritingEvent(GetNetEntity(grid), cells, colour, seconds);
        RaiseNetworkEvent(ev, Robust.Shared.Player.Filter.Pvs(_map.GridTileToLocal(grid, grid, start), entityMan: EntityManager));
        return true;
    }

    /// <summary>The first cell of the unbroken row this long that lies nearest the middle of the floor.</summary>
    private Vector2i? Row(Entity<MapGridComponent> grid, Vector2i near, int length)
    {
        var cells = Cells(grid, near);
        cells.RemoveWhere(c => CellAt(grid, c) is { Comp.Mended: false });
        var middle = Middle(cells);
        Vector2i? best = null;
        var nearest = float.MaxValue;
        foreach (var cell in cells)
        {
            var fits = true;
            for (var i = 1; i < length && fits; i++)
                fits = cells.Contains(cell + new Vector2i(i, 0));

            var off = ((Vector2) cell + new Vector2((length - 1) / 2f, 0f) - middle).LengthSquared();
            if (!fits || off >= nearest)
                continue;

            nearest = off;
            best = cell;
        }

        return best;
    }

    private static Vector2 Middle(HashSet<Vector2i> cells)
    {
        var sum = Vector2.Zero;
        foreach (var cell in cells)
            sum += cell;
        return cells.Count == 0 ? sum : sum / cells.Count;
    }

    #endregion
}
