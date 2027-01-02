using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Nave;
using Content.Shared._WG.Cathedral.Relics;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cathedral.Relics;

/// <summary>Opens the Precentor's Hand to whoever is nearest while the tune is theirs. Each client works it out from the clock.</summary>
public sealed partial class WGConductingSystem : EntitySystem
{
    /// <summary>Tiles within which it minds who is there.</summary>
    private const float Minds = 7f;

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.25);

    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprites = default!;

    private readonly HashSet<Entity<HumanoidAppearanceComponent>> _near = new();
    private TimeSpan _next;

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_timing.RealTime < _next)
            return;

        _next = _timing.RealTime + LookEvery;
        var hands = EntityQueryEnumerator<WGConductingComponent, SpriteComponent>();
        while (hands.MoveNext(out var uid, out var hand, out var sprite))
        {
            var offered = WGCathedralBreath.Turn(_timing.CurTime) is { } turn && Nearest(uid) is { } nearest && Part(nearest) == turn;
            _sprites.LayerSetRsiState((uid, sprite), WGRelicLayer.Base, offered ? hand.Out : hand.Beat);
        }
    }

    /// <summary>The living person nearest to it, whoever has it before all others.</summary>
    private EntityUid? Nearest(EntityUid hand)
    {
        var at = _transform.GetMapCoordinates(hand);
        _near.Clear();
        _lookup.GetEntitiesInRange(at, Minds, _near);
        EntityUid? nearest = null;
        var best = float.MaxValue;
        foreach (var (uid, _) in _near)
        {
            var far = (_transform.GetWorldPosition(uid) - at.Position).LengthSquared();
            if (far >= best || !_mobs.IsAlive(uid))
                continue;

            (nearest, best) = (uid, far);
        }

        return nearest;
    }

    /// <summary>The part of the song that is somebody's: the one they have on the Shard, or one of the four that stays theirs.</summary>
    private WGSongPart Part(EntityUid uid)
    {
        if (TryComp<WGCathedralPlaceComponent>(uid, out var place) && place.Part is { } part)
            return part;

        return TryComp<WGNaveVisitorComponent>(uid, out var visitor) ? visitor.Part : (WGSongPart) (GetNetEntity(uid).Id & 3);
    }
}
