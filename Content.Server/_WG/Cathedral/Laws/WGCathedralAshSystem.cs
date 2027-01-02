using System.Numerics;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Numob;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Laws;

/// <summary>What is heard on the Shard shakes the ash that lies on it, so that whoever hears something also sees from where. Each client draws it.</summary>
public sealed partial class WGCathedralAshSystem : EntitySystem
{
    /// <summary>Tiles from which a shot shakes it, and one with a silencer.</summary>
    private const float Shot = 60f, QuietShot = 15f;

    /// <summary>Tiles to a side of the squares in which only one shot is heard at a time, and how many of them are kept.</summary>
    private const float Square = 8f;
    private const int Remembered = 128;

    /// <summary>As long as the ash is up after a knock.</summary>
    private static readonly TimeSpan Between = TimeSpan.FromSeconds(1);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    private readonly Dictionary<Vector2i, TimeSpan> _shots = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobGunHeardEvent>(OnShot);
    }

    private void OnShot(ref MobGunHeardEvent args)
    {
        var user = _world.Outside(args.User);
        if (TerminatingOrDeleted(user) || !HasComp<WGCathedralLayerComponent>(Transform(user).MapUid))
            return;

        // A whole squad that fires at once is one noise.
        var now = _timing.CurTime;
        var square = (_transform.GetWorldPosition(user) / Square).Floored();
        if (_shots.TryGetValue(square, out var last) && now < last + Between)
            return;

        if (_shots.Count >= Remembered)
            _shots.Clear();
        _shots[square] = now;
        Jump(Transform(user).Coordinates, WGAshJump.Knock, args.Quiet ? QuietShot : Shot);
    }

    /// <summary>Has the ash jump where something is heard, for everyone within so many tiles of it.</summary>
    public void Jump(EntityCoordinates at, WGAshJump how, float reach)
    {
        var hears = Within(_transform.ToMapCoordinates(at), how == WGAshJump.Falls ? null : reach);
        if (hears.Count > 0)
            RaiseNetworkEvent(new WGAshJumpEvent(GetNetCoordinates(at), how), hears);
    }

    /// <summary>Everyone on the Shard within so many tiles of a place, or everyone there is.</summary>
    public Filter Within(MapCoordinates from, float? reach)
    {
        var within = Filter.Empty();
        foreach (var (session, _, outside) in _world.Present())
        {
            var here = _transform.GetMapCoordinates(outside);
            if (reach == null || here.MapId == from.MapId && (here.Position - from.Position).Length() <= reach)
                within.AddPlayer(session);
        }

        return within;
    }
}
