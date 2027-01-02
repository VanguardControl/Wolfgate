using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Sight;
using Content.Server._WG.Cathedral.World;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Laws;

/// <summary>What a visitor is told, each under its own name in <c>laws.ftl</c>.</summary>
public enum WGCathedralHint : byte
{
    Stroke,
    Moved,
    Light,
    Heard,
    Eyes,
    Shut,
    Close,
    Line,
    Word,
    Tune,
    Part,
    Again,
    Ran,
    Armed,
    Stopped,
    Quiet,
    Spoke,
}

/// <summary>Small text over a visitor's own head the first time something matters. Each player gets each line once a round.</summary>
public sealed partial class WGCathedralHintSystem : EntitySystem
{
    /// <summary>Tiles from which somebody who stands still is noticed, and seconds into the stroke.</summary>
    private const float InSight = 9f, Into = 0.8f;

    /// <summary>How long a line is left to be read before there is another.</summary>
    private static readonly TimeSpan Reads = TimeSpan.FromSeconds(4);

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    /// <summary>What those who stand in the close stand on.</summary>
    private static readonly ProtoId<ContentTileDefinition> Plate = "WGFloorCathedralClose";

    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private readonly HashSet<(NetUserId User, WGCathedralHint Hint)> _told = new();
    private readonly Dictionary<NetUserId, TimeSpan> _last = new();
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralStillEvent>(OnStill);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Forget());
    }

    /// <summary>Has everybody be told everything again.</summary>
    public void Forget()
    {
        _told.Clear();
        _last.Clear();
    }

    /// <summary>Whether somebody has been told something, or has found it out by themselves.</summary>
    public bool Knows(EntityUid mob, WGCathedralHint hint)
    {
        return TryComp<ActorComponent>(mob, out var actor) && _told.Contains((actor.PlayerSession.UserId, hint));
    }

    /// <summary>Notes that somebody needn't be told something any more.</summary>
    public void Learn(EntityUid mob, WGCathedralHint hint)
    {
        if (TryComp<ActorComponent>(mob, out var actor))
            _told.Add((actor.PlayerSession.UserId, hint));
    }

    /// <summary>Tells a visitor something once. Not while they still read the last line: then it waits for the next time it matters.</summary>
    public bool Tell(EntityUid mob, WGCathedralHint hint)
    {
        if (!TryComp<ActorComponent>(mob, out var actor) || _told.Contains((actor.PlayerSession.UserId, hint)))
            return false;

        // Whoever has just shut their eyes has read the line that told them to.
        var (user, now) = (actor.PlayerSession.UserId, _timing.CurTime);
        var reading = hint != WGCathedralHint.Shut && _last.TryGetValue(user, out var last) && now < last + Reads;
        if (reading || _world.Belongs(mob) || HasComp<GhostComponent>(mob))
            return false;

        _told.Add((user, hint));
        _last[user] = now;
        _popup.PopupEntity(Loc.GetString($"wg-cathedral-hint-{hint.ToString().ToLowerInvariant()}"), mob, mob, PopupType.Medium);
        return true;
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        if (!_world.TryGetGround(out var ground) || !TryComp<WGCathedralLayerComponent>(ground, out var layer) || !TryComp<MapGridComponent>(ground, out var grid))
            return;

        var stands = _stroke.Into >= Into;
        foreach (var (_, mob) in _world.Visitors())
        {
            if (Transform(mob).MapUid != ground.Value.Owner || !_mobs.IsAlive(mob))
                continue;

            // Once they are off their ship. The button for it glows until they have used it.
            if (Transform(mob).GridUid == ground.Value.Owner && CompOrNull<WGShutEyesComponent>(mob) is { Known: false, Quiet: false })
                Tell(mob, WGCathedralHint.Eyes);

            if (stands && !Knows(mob, WGCathedralHint.Stroke) && !_sight.IsShut(mob) && SeesOneStand(mob, ground.Value))
                Tell(mob, WGCathedralHint.Stroke);

            if (!layer.Still && Transform(mob).GridUid == ground.Value.Owner && !Knows(mob, WGCathedralHint.Quiet) && _quiet.IsPlain(mob))
                Tell(mob, WGCathedralHint.Quiet);

            if (_sight.IsShut(mob) && !Knows(mob, WGCathedralHint.Close) && IsAmongThem(mob, (ground.Value, grid), layer))
                Tell(mob, WGCathedralHint.Close);
        }
    }

    /// <summary>Whether somebody has one in sight who was on their way, and has stopped with the bell.</summary>
    private bool SeesOneStand(EntityUid mob, EntityUid ground)
    {
        var at = _transform.GetWorldPosition(mob);
        var walkers = EntityQueryEnumerator<WGTimetableWalkerComponent, TransformComponent>();
        while (walkers.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == ground && (_transform.GetWorldPosition(xform) - at).Length() <= InSight && _table.IsOnTheWay(uid)
                && _examine.InRangeUnOccluded(mob, uid, InSight))
                return true;
        }

        return false;
    }

    /// <summary>Whether one of those who wait round the church stands where somebody is.</summary>
    private bool IsAmongThem(EntityUid mob, Entity<MapGridComponent> ground, WGCathedralLayerComponent layer)
    {
        var tile = _maps.LocalToTile(ground, ground, Transform(mob).Coordinates);
        return WGStanding.Taken(tile - layer.Centre.Floored(), layer.Standing)
               && _maps.TryGetTileRef(ground, ground, tile, out var there) && there.Tile.TypeId == _tiles[Plate].TileId;
    }

    /// <summary>The last of the six chapels is lost to the Choir, or one of them is theirs again.</summary>
    private void OnStill(ref WGCathedralStillEvent args)
    {
        if (!args.Still)
            return;

        foreach (var (_, mob) in _world.Visitors())
        {
            Tell(mob, WGCathedralHint.Stopped);
        }
    }
}
