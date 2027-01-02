using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Client._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Sight;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.Cathedral.People;

/// <summary>Draws who walks the line that is kept for the local player: themselves, in their best, for shut eyes only. They step out of the way when somebody takes their place.</summary>
public sealed partial class WGOwnFigureSystem : EntitySystem
{
    /// <summary>Seconds they take to come and to go.</summary>
    private const float Turns = 0.6f;

    /// <summary>Tiles from them at which they begin to go, and at which they are gone.</summary>
    private const float Begins = 1.6f, Gone = 0.6f;

    /// <summary>Tiles beyond the edge of the screen at which it doesn't matter where they are.</summary>
    private const float Beyond = 24f;

    private static readonly EntProtoId Clone = "clientsideclone";

    [Dependency] private BodyRigSystem _rigs = default!;
    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;
    [Dependency] private WGFolkSystem _folk = default!;
    [Dependency] private WGStandInSystem _pictures = default!;

    private WGTimetableLine? _line;
    private (EntityUid Whose, WGWayPoint[] Way)? _of;
    private EntityUid? _figure;
    private BodyRigStill? _still;
    private int _side = -1;
    private float _at;

    /// <summary>Where they are now and how far they have come up, 0 to 1. Null while nobody is to be seen.</summary>
    public (Vector2 At, float Amount)? Figure { get; private set; }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(WGFolkSystem));
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        Leave();
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_player.LocalEntity is not { } me || !TryComp<WGOwnLineComponent>(me, out var own) || own.Way.Length < 2 || Transform(me).MapUid is not { } map
            || !TryComp<WGCathedralLayerComponent>(map, out var layer) || !layer.Ground || _eyes.CurrentEye.Position.MapId != Transform(me).MapID)
        {
            Leave();
            return;
        }

        if (_line == null || _of != (me, own.Way))
        {
            Leave();
            _of = (me, own.Way);
            _line = new WGTimetableLine(0, own.Way, own.Stops, own.Offset, own.Side, kept: true, along: own.Along);
        }

        var place = _line.WhereWalked(own.Clock.Walked(_timing.CurTime));
        var away = (_transform.GetWorldPosition(me) - layer.Centre - place.At).Length();
        var sung = away < Beyond && place.Doing != WGDoing.Home && _sight.Amount > 0f && _sight.Amount >= WGCathedralSight.Point(own.Line);
        if (_figure == null && !sung)
            return;

        if (_figure is not { } figure || !TryComp<SpriteComponent>(figure, out var sprite))
        {
            _figure = figure = SpawnAttachedTo(Clone, new EntityCoordinates(map, layer.Centre + place.At));
            sprite = Comp<SpriteComponent>(figure);
            if (!Dress(me, own, (figure, sprite)))
            {
                Leave();
                return;
            }

            _sprites.SetDrawDepth((figure, sprite), (int) DrawDepth.Mobs);
            _pictures.Stand(figure, null, Name(me), MetaData(me).EntityDescription);
        }

        _at += Math.Clamp((sung ? 1f : 0f) - _at, -frameTime / Turns, frameTime / Turns);
        if (_at <= 0f && !sung)
        {
            Leave();
            return;
        }

        // Nobody is there any more once it is you.
        var amount = _at * Math.Clamp((away - Gone) / (Begins - Gone), 0f, 1f);
        Figure = (place.At, amount);
        _transform.SetLocalPositionNoLerp(figure, layer.Centre + place.At);
        _transform.SetLocalRotationNoLerp(figure, place.Facing.ToWorldAngle());
        if (_still is { } still)
            _rigs.ShowStill((figure, sprite), still, ref _side);
        _sprites.SetColor((figure, sprite), Color.White.WithAlpha(amount));
    }

    /// <summary>Makes them look as the player made themselves, or, without a character, as they look now.</summary>
    private bool Dress(EntityUid me, WGOwnLineComponent own, Entity<SpriteComponent> figure)
    {
        _side = -1;
        if (own.Look is { } look)
            return _folk.Draw(me, look, figure, out _still);

        if (!TryComp<SpriteComponent>(me, out var mine))
            return false;

        _sprites.CopySprite((me, mine), figure.AsNullable());
        _sprites.ClearPostShaders(figure.Comp);
        _sprites.SetRotation(figure.AsNullable(), Angle.Zero);
        _sprites.SetVisible(figure.AsNullable(), true);
        _still = _rigs.StillOf((me, mine));
        return true;
    }

    private void Leave()
    {
        if (_figure is { } figure && !TerminatingOrDeleted(figure))
            Del(figure);
        (_figure, _still, _at, Figure) = (null, null, 0f, null);
    }
}
