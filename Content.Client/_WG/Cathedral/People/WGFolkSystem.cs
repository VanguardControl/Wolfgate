using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Client._WG.Cathedral.Sight;
using Content.Client.Station;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.Cathedral.People;

/// <summary>What somebody of the folk has on.</summary>
public enum WGFolkDress : byte
{
    /// <summary>The robe, as it is.</summary>
    Robe,

    /// <summary>Their best, as it is sung.</summary>
    Best,

    /// <summary>What they worked in, as they stand in the close.</summary>
    Work,
}

/// <summary>Draws the folk of the Shard as clothed bodies. Each is made once per number and copied, with a second set of clothes for the sung look.</summary>
public sealed partial class WGFolkSystem : EntitySystem
{
    /// <summary>Seconds somebody takes to turn into what they are in the song, and by shutting your eyes.</summary>
    private const float Turns = 0.6f, Quick = 0.15f;

    /// <summary>Tiles from something that is minded to whoever minds it.</summary>
    private static readonly Vector2 Minds = new(0.62f, 0.3f);

    /// <summary>How many are put into the song in one frame at most.</summary>
    private const int AtOnce = 12;

    private static readonly EntProtoId Clone = "clientsideclone";

    /// <summary>Whose best is worn by those who have stayed.</summary>
    private static readonly ProtoId<WGFolkSetPrototype> Shard = "WGFolkShard";

    /// <summary>What those are called who are only there as it is sung, in a pew and elsewhere.</summary>
    private static readonly EntProtoId InAPew = "WGCathedralCongregant", Elsewhere = "WGMobPilgrim";

    [Dependency] private BodyRigSystem _rigs = default!;
    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private StationSpawningSystem _spawning = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;
    [Dependency] private WGPilgrimVisualsSystem _pilgrims = default!;
    [Dependency] private WGStandInSystem _pictures = default!;

    private readonly Dictionary<EntityUid, Worn> _worn = new();
    private readonly Dictionary<(EntityUid Grid, Vector2i Tile), (Worn Worn, int Depth)> _seats = new();
    private readonly List<Entity<WGFolkComponent, SpriteComponent, TransformComponent>> _bodies = new();
    private readonly List<(EntityUid Uid, int Number, Vector2 At)> _sitting = new();
    private readonly List<EntityUid> _gone = new();
    private bool _here;
    private int _left;

    /// <summary>One of them, or a seat of one of them, as this client draws it.</summary>
    private sealed class Worn
    {
        public ProtoId<WGFolkSetPrototype> Set;
        public int Number;

        /// <summary>Whose copy it wears, once it does.</summary>
        public Made? Robe;

        public Direction Faces = Direction.Invalid;
        public Vector2 Moved;
        public WGLook Look;

        /// <summary>They have heard something, and their eyes are open.</summary>
        public bool Woken;

        /// <summary>How far they have turned, and who they are in the song.</summary>
        public float At;
        public EntityUid? Figure;
        public WGStandInComponent? Stand;
        public Made? Best;

        /// <summary>The side of them that is drawn, for one with a body of their own making.</summary>
        public int Side = -1;

        /// <summary>They are to be seen only as they are sung.</summary>
        public bool Hidden;

        public bool Seen;
    }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => Leave());
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        Leave();
    }

    /// <summary>Everybody who sits in the nave, and everybody who does as it is sung, by their number.</summary>
    public IReadOnlyList<(EntityUid Uid, int Number, Vector2 At)> Sitting => _sitting;

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (!_maps.TryGetMap(_eyes.CurrentEye.Position.MapId, out var map) || !TryComp<WGCathedralLayerComponent>(map, out var layer))
        {
            if (_here || _made.Count > 0)
                Leave();
            return;
        }

        if (!_here)
            Arrive();

        _spent = false;
        _left = AtOnce;
        _seats.Clear();
        _bodies.Clear();
        _sitting.Clear();
        foreach (var worn in _worn.Values)
        {
            worn.Seen = false;
        }

        MoveRows(map.Value, layer, frameTime);
        var step = frameTime / (_sight.Shut is > 0f and < 1f ? Quick : Turns);
        var all = EntityQueryEnumerator<WGFolkComponent, SpriteComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var folk, out var sprite, out var xform))
        {
            if (xform.MapUid != map)
                continue;

            if (folk.As == WGFolkAs.Minds)
            {
                var minds = Wears((uid, folk), xform);
                Sing(uid, minds, Sees(uid), false, (int) DrawDepth.Mobs, xform, step, minds.Number % 2 == 0 ? Direction.East : Direction.West);
                continue;
            }

            if (folk.As != WGFolkAs.Seat)
            {
                _bodies.Add((uid, folk, sprite, xform));
                continue;
            }

            var worn = Wears((uid, folk), xform);
            Sing(uid, worn, !folk.Away && Sees(uid), true, sprite.DrawDepth, xform, step);
            // Until it turns out that somebody sits there.
            if (worn.Figure != null && worn.Stand is { } stand)
                stand.Of = null;
            _seats[(xform.ParentUid, Tile(xform))] = (worn, sprite.DrawDepth);
            if (worn.Figure != null)
                _sitting.Add((uid, worn.Number, _transform.GetWorldPosition(xform)));
        }

        foreach (var (uid, folk, sprite, xform) in _bodies)
        {
            Show((uid, folk, sprite, xform), step);
        }

        foreach (var (uid, worn) in _worn)
        {
            if (!worn.Seen)
                _gone.Add(uid);
        }

        foreach (var uid in _gone)
        {
            Forget(uid);
        }

        _gone.Clear();
        Ahead();
    }

    /// <summary>Whoever stands on a tile, in what they worked in, to be drawn there. Nobody until they have been made.</summary>
    public Entity<SpriteComponent>? Standing(ProtoId<WGFolkSetPrototype> set, Vector2i tile)
    {
        return _proto.TryIndex(set, out var all) ? Dressed(set, WGFolk.At(tile, all.Folk.Count), WGFolkDress.Work) : null;
    }

    /// <summary>One of them, to be drawn wherever they are wanted. Nobody until they have been made.</summary>
    public Entity<SpriteComponent>? Dressed(ProtoId<WGFolkSetPrototype> set, int number, WGFolkDress dress)
    {
        if (!_made.TryGetValue(new Who(set, number, dress), out var made) || made == null || !TryComp<SpriteComponent>(made.Uid, out var sprite))
            return null;

        return (made.Uid, sprite);
    }

    /// <summary>Turns somebody in the nave to look at whoever is next, or with open eyes at whoever they heard. As they are, it is only their head; as they are sung, all of them.</summary>
    public void Look(EntityUid uid, WGLook look, bool woken = false)
    {
        if (!_worn.TryGetValue(uid, out var worn) || worn.Look == look && worn.Woken == woken)
            return;

        (worn.Look, worn.Woken) = (look, woken);
        if (worn.Robe is { } robe && TryComp<SpriteComponent>(uid, out var sprite))
            Heads((uid, sprite), robe, look, woken);
        if (worn.Figure is { } figure && TryComp<SpriteComponent>(figure, out var sung))
            Round(sung, worn);
    }

    /// <summary>Draws somebody with a body, or without one but who is there.</summary>
    private void Show(Entity<WGFolkComponent, SpriteComponent, TransformComponent> ent, float step)
    {
        var (uid, folk, sprite, xform) = ent;
        var worn = Wears((uid, folk), xform);
        var sits = HasComp<WGCathedralCongregantComponent>(uid);
        var depth = (int) DrawDepth.Objects;
        if (sits && _seats.TryGetValue((xform.ParentUid, Tile(xform)), out var seat))
        {
            // The seat has them in the song already.
            depth = seat.Depth;
            worn.At = seat.Worn.At;
            if (seat.Worn.Figure != null && seat.Worn.Stand is { } stand)
                stand.Of = uid;
        }
        else
        {
            // The dead aren't in it, whoever they were.
            var lives = CompOrNull<MobStateComponent>(uid)?.CurrentState != MobState.Dead;
            Sing(uid, worn, lives && Sees(uid), sits, depth, xform, step);
        }

        if (folk.As == WGFolkAs.Drawn)
        {
            if (worn.Robe == null && Get(new Who(worn.Set, worn.Number, WGFolkDress.Robe)) is { } robe)
            {
                worn.Robe = robe;
                Dress((uid, sprite), robe);
                _sprites.SetVisible((uid, sprite), !worn.Hidden);
                Heads((uid, sprite), robe, worn.Look, worn.Woken);
                _pilgrims.Show(uid);
                worn.Faces = Direction.Invalid;
            }

            if (sits && worn.Robe is { } made && (Faces(xform), Moved(xform)) is var (faces, moved) && (faces != worn.Faces || moved != worn.Moved))
            {
                (worn.Faces, worn.Moved) = (faces, moved);
                Place((uid, sprite), made, WGFolk.Seated(faces, made.Folk.Lift), depth, moved);
            }
        }

        if (sits)
            _sitting.Add((uid, worn.Number, _transform.GetWorldPosition(xform)));

        if (worn.Hidden == worn.At >= 1f)
            return;

        worn.Hidden = !worn.Hidden;
        _sprites.SetVisible((uid, sprite), !worn.Hidden);
    }

    /// <summary>Fades somebody between their plain and best clothes. The robed copy goes last, since a half-transparent body shows through its clothes.</summary>
    private void Sing(EntityUid owner, Worn worn, bool sung, bool sits, int depth, TransformComponent xform, float step, Direction? minds = null)
    {
        if (worn.Figure is { } last && TerminatingOrDeleted(last))
            (worn.Figure, worn.At) = (null, 0f);

        if (worn.Figure == null)
        {
            // Whoever has stayed is still who they were.
            if (!sung || _left == 0 || (CompOrNull<WGStayedComponent>(owner)?.Look is { } look ? Get(owner, look) : Get(new Who(worn.Set, worn.Number, WGFolkDress.Best))) is not { } made)
                return;

            _left--;
            var up = SpawnAttachedTo(Clone, new EntityCoordinates(owner, Vector2.Zero));
            var drawn = Comp<SpriteComponent>(up);
            Dress((up, drawn), made);
            Round(drawn, worn);
            (worn.Figure, worn.Best, worn.At, worn.Side) = (up, made, 0f, -1);
            worn.Stand = Call(up, owner);
        }

        var figure = worn.Figure.Value;
        if (!TryComp<SpriteComponent>(figure, out var sprite) || worn.Best is not { } best)
            return;

        if (best.Still is { } still)
            _rigs.ShowStill((figure, sprite), still, ref worn.Side);

        var goal = sung ? 1f : 0f;
        if (worn.At != goal || goal == 0f)
        {
            worn.At += Math.Clamp(goal - worn.At, -step, step);
            _sprites.SetColor((figure, sprite), Color.White.WithAlpha(worn.At));
            if (worn.At <= 0f)
            {
                Del(figure);
                worn.Figure = null;
                return;
            }
        }

        if (minds is { } way)
        {
            sprite.EnableDirectionOverride = true;
            sprite.DirectionOverride = way;
            Place((figure, sprite), best, new WGSeatedLook(false, new Vector2(way == Direction.East ? -Minds.X : Minds.X, Minds.Y), true), depth);
            return;
        }

        // Nobody sleeps in the song, and nobody hangs their head.
        var faces = Faces(xform);
        var seated = sits ? WGFolk.Seated(faces, best.Folk.Lift) : new WGSeatedLook(false, Vector2.Zero, true);
        if (worn.Look != WGLook.Ahead)
            sprite.DirectionOverride = faces.GetOpposite();
        Place((figure, sprite), best, seated, depth, sits ? Moved(xform) : Vector2.Zero);
    }

    /// <summary>Gives a figure the name of whoever it is, and has it stand in for them if they are there.</summary>
    private WGStandInComponent Call(EntityUid figure, EntityUid owner)
    {
        var who = CompOrNull<WGFolkComponent>(owner)?.As switch
        {
            WGFolkAs.Seat => InAPew,
            WGFolkAs.Minds => Elsewhere,
            _ => (EntProtoId?) null,
        };
        if (who is not { } nobody)
            return _pictures.Stand(figure, owner, Identity.Name(owner, EntityManager), MetaData(owner).EntityDescription);

        var proto = _proto.Index(nobody);
        return _pictures.Stand(figure, null, proto.Name, proto.Description);
    }

    /// <summary>In the song they turn round as they are, to look over the backs of the pews.</summary>
    private static void Round(SpriteComponent sprite, Worn worn)
    {
        sprite.EnableDirectionOverride = worn.Look != WGLook.Ahead;
    }

    private Worn Wears(Entity<WGFolkComponent> ent, TransformComponent xform)
    {
        var number = ent.Comp.Number;
        if (number < 0 && _proto.TryIndex(ent.Comp.Set, out var set))
            number = WGFolk.At(Tile(xform), set.Folk.Count);

        if (_worn.TryGetValue(ent, out var worn) && worn.Number == number && worn.Set == ent.Comp.Set)
        {
            worn.Seen = true;
            return worn;
        }

        Forget(ent);
        return _worn[ent] = new Worn { Set = ent.Comp.Set, Number = number, Seen = true };
    }

    private void Forget(EntityUid uid)
    {
        if (!_worn.Remove(uid, out var worn))
            return;

        if (worn.Figure is { } figure && !TerminatingOrDeleted(figure))
            Del(figure);
        if (worn.Hidden && TryComp<SpriteComponent>(uid, out var sprite))
            _sprites.SetVisible((uid, sprite), true);
    }

    private bool Sees(EntityUid uid)
    {
        return _sight.Amount > 0f && _sight.Amount >= WGCathedralSight.Point(GetNetEntity(uid).Id);
    }

    private Direction Faces(TransformComponent xform)
    {
        return (_transform.GetWorldRotation(xform) + _eyes.CurrentEye.Rotation).GetCardinalDir();
    }

    private static Vector2i Tile(TransformComponent xform) => xform.LocalPosition.Floored();

    private void Leave()
    {
        _here = false;
        _gone.AddRange(_worn.Keys);
        foreach (var uid in _gone)
        {
            Forget(uid);
        }

        _gone.Clear();
        _rows.Clear();
        _sitting.Clear();
        Unmake();
    }
}
