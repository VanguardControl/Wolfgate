using Content.Client._WG.BodyRig;
using Content.Shared._WG.Cathedral.Sight;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Cathedral.Sight;

/// <summary>Draws those who are somewhere only as it is sung, in what the visitor they are has on as they come up.</summary>
public sealed partial class WGSungDoubleSystem : EntitySystem
{
    /// <summary>Seconds they take to come and to go.</summary>
    private const float Turns = 0.6f;

    [Dependency] private BodyRigSystem _bodies = default!;
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;

    /// <summary>Those who can be seen: how far they have come up, and how somebody with a body of their own making was drawn.</summary>
    private readonly Dictionary<EntityUid, (float At, BodyRigStill? Still, int Facing)> _up = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSungDoubleComponent, ComponentStartup>((uid, _, _) => _sprites.SetVisible(uid, false));
        SubscribeLocalEvent<WGSungDoubleComponent, ComponentShutdown>((uid, _, _) => _up.Remove(uid));
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var all = EntityQueryEnumerator<WGSungDoubleComponent, SpriteComponent>();
        while (all.MoveNext(out var uid, out var twin, out var sprite))
        {
            var sung = _sight.Amount > 0f && _sight.Amount >= WGCathedralSight.Point(GetNetEntity(uid).Id);
            if (!_up.TryGetValue(uid, out var up))
            {
                if (!sung || twin.Of is not { } of || !TryComp<SpriteComponent>(of, out var theirs))
                    continue;

                _sprites.CopySprite((of, theirs), (uid, sprite));
                // An outline that they had for a moment comes along otherwise, and so does lying down.
                _sprites.ClearPostShaders(sprite);
                _sprites.SetRotation((uid, sprite), Angle.Zero);
                _sprites.SetVisible((uid, sprite), true);
                up = (0f, _bodies.StillOf((of, theirs)), -1);
            }

            up.At += Math.Clamp((sung ? 1f : 0f) - up.At, -frameTime / Turns, frameTime / Turns);
            if (up.At <= 0f && !sung)
            {
                _sprites.SetVisible((uid, sprite), false);
                _up.Remove(uid);
                continue;
            }

            if (up.Still is { } still)
                _bodies.ShowStill((uid, sprite), still, ref up.Facing);
            _sprites.SetColor((uid, sprite), Color.White.WithAlpha(up.At));
            _up[uid] = up;
        }
    }
}
