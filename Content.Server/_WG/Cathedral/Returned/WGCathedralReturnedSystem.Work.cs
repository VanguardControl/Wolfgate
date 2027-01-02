using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Steeple;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Returned;
using Content.Shared.Interaction;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Returned;

/// <summary>What there is to do for somebody who came back: give their legs to whoever walks by, and keep a post that nobody keeps.</summary>
public sealed partial class WGCathedralReturnedSystem
{
    /// <summary>Tiles to somebody to fall in behind, from their place at which they are lost, and seconds between two in a file.</summary>
    private const float Joins = 8f, Loses = 6f, Gap = 0.9f;

    /// <summary>Seconds ahead of their place that they are walked toward, as the others are.</summary>
    private const float Lead = 0.3f;

    /// <summary>The most of their own walking pace that they are walked at, to make up what something in the way cost them.</summary>
    private const float Hurries = 1.4f;

    private static readonly EntProtoId FallIn = "WGActionFallIn", TakePost = "WGActionTakePost";

    [Dependency] private RotateToFaceSystem _face = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGCathedralKeeperSystem _keepers = default!;
    [Dependency] private WGChandlerSystem _chandler = default!;

    private void InitializeWork()
    {
        SubscribeLocalEvent<WGCathedralReturnedComponent, WGFallInActionEvent>(OnFallIn);
        SubscribeLocalEvent<WGCathedralReturnedComponent, WGTakePostActionEvent>(OnTakePost);
    }

    private void OnFallIn(Entity<WGCathedralReturnedComponent> ent, ref WGFallInActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (HasComp<WGFallenInComponent>(ent))
        {
            StepOut(ent);
            return;
        }

        if (!_table.TryGetTable(out var ground) || Transform(ent).MapUid != ground.Value.Owner || Behind(ent, ground.Value) is not { } line)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-fall-in-nobody"), ent, ent);
            return;
        }

        // One behind the other, however many there are: the first place that nobody walks in.
        var taken = EntityQuery<WGFallenInComponent>().Where(other => other.Line == line).Select(other => (int) MathF.Round(other.Behind / Gap)).ToHashSet();
        var place = 1;
        while (taken.Contains(place))
        {
            place++;
        }

        var fallen = AddComp<WGFallenInComponent>(ent);
        (fallen.Line, fallen.Behind) = (line, Gap * place);
        _actions.SetToggled(ent.Comp.FallIn, true);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-fall-in"), ent, ent);
    }

    /// <summary>The line of whoever walks by nearest, or, with nobody there, of one that has nobody in it any more.</summary>
    private int? Behind(EntityUid mob, Entity<WGTimetableComponent> ground)
    {
        if (!TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return null;

        var now = _timing.CurTime;
        var at = _transform.GetWorldPosition(mob) - layer.Centre;
        (int? Line, float Off) best = (null, Joins * Joins);
        for (var line = 0; line < ground.Comp.Table!.Beadles; line++)
        {
            var place = _table.Where(ground, line, now);
            if (place.Doing == WGDoing.Home)
                continue;

            // An empty place is no worse than a full one, but what is seen to walk comes first.
            var walks = ground.Comp.Bodies[line] is { } body && TryComp<WGTimetableWalkerComponent>(body, out var walker) && !walker.Lost;
            var off = (place.At - at).LengthSquared() + (walks ? 0f : 9f);
            if (off < best.Off && (walks || ground.Comp.Gone[line]))
                best = (line, off);
        }

        return best.Line;
    }

    /// <summary>Gives somebody their legs back.</summary>
    private void StepOut(Entity<WGCathedralReturnedComponent> ent)
    {
        if (!RemComp<WGFallenInComponent>(ent))
            return;

        _table.Pose(ent, false);
        _actions.SetToggled(ent.Comp.FallIn, false);
    }

    /// <summary>Walks those who have fallen in after their line, a step behind it.</summary>
    private void WalkBehind(TimeSpan now)
    {
        var all = EntityQueryEnumerator<WGFallenInComponent, WGCathedralReturnedComponent, InputMoverComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var fallen, out var returned, out var mover, out var xform))
        {
            if ((mover.HeldMoveButtons & MoveButtons.AnyDirection) != MoveButtons.None || !_mobs.IsAlive(uid) || !_table.TryGetTable(out var ground)
                || xform.ParentUid != ground.Value.Owner || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            {
                StepOut((uid, returned));
                continue;
            }

            var at = _transform.GetWorldPosition(xform) - layer.Centre;
            var place = _table.Where(ground.Value, fallen.Line, now, fallen.Behind);
            var off = (place.At - at).Length();
            if (off > Loses + Gap * fallen.Behind && off <= layer.Radius)
            {
                _popup.PopupEntity(Loc.GetString("wg-cathedral-fall-in-lost"), uid, uid);
                StepOut((uid, returned));
                continue;
            }

            // Over the edge of the world with the rest of them.
            if (off > layer.Radius)
                _transform.SetWorldPosition(uid, layer.Centre + place.At);

            _table.Pose(uid, place.Doing == WGDoing.Kneel && off < 0.8f);
            var way = _table.Where(ground.Value, fallen.Line, now + TimeSpan.FromSeconds(Lead), fallen.Behind).At - at;
            if (place.Doing != WGDoing.Walk && way.Length() < 0.15f)
            {
                _face.TryFaceAngle(uid, place.Facing.ToWorldAngle(), xform);
                way = Vector2.Zero;
            }

            var pace = CompOrNull<MovementSpeedModifierComponent>(uid)?.CurrentWalkSpeed ?? WGTimetableLine.Pace;
            var share = pace > 0f ? Math.Min(Hurries, way.Length() / Lead / pace) : 0f;
            // In tenths, so that it is only sent when it changes.
            way = share < 0.05f ? Vector2.Zero : Vector2.Normalize(way) * MathF.Ceiling(share * 10f) / 10f;
            if ((way - fallen.Way).LengthSquared() < 0.0025f)
                continue;

            fallen.Way = way;
            Dirty(uid, fallen);
        }
    }

    private void OnTakePost(Entity<WGCathedralReturnedComponent> ent, ref WGTakePostActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (HasComp<WGTookPostComponent>(ent) || _chandler.Has(ent))
        {
            _keepers.Leave(ent);
            _chandler.Leave(ent);
            _popup.PopupEntity(Loc.GetString("wg-cathedral-post-left"), ent, ent);
        }
        else if (_keepers.Take(ent) is { } kind)
        {
            StepOut(ent);
            _popup.PopupEntity(Loc.GetString($"wg-cathedral-post-{kind.ToString().ToLowerInvariant()}"), ent, ent, PopupType.Medium);
        }
        else if (_chandler.Take(ent))
        {
            StepOut(ent);
        }

        Offer(ent);
    }

    /// <summary>Whoever stands beside a post that nobody keeps, or the Chandler's idle pole, can take it, and whoever has one can leave it.</summary>
    private void Offer(Entity<WGCathedralReturnedComponent> ent)
    {
        var has = HasComp<WGTookPostComponent>(ent) || _chandler.Has(ent);
        if (!has && (!_mobs.IsAlive(ent) || !HasComp<ActorComponent>(ent) || _keepers.EmptyPost(ent) == null && _chandler.IdlePole(ent) == null))
        {
            if (ent.Comp.TakePost is { } old)
                _actions.RemoveAction(ent.Owner, old);
            ent.Comp.TakePost = null;
            return;
        }

        if (ent.Comp.TakePost == null)
        {
            _actions.AddAction(ent, ref ent.Comp.TakePost, TakePost);
            if (!has)
                _popup.PopupEntity(Loc.GetString("wg-cathedral-post-empty"), ent, ent);
        }

        _actions.SetToggled(ent.Comp.TakePost, has);
    }

    private void Offers()
    {
        var all = EntityQueryEnumerator<WGCathedralReturnedComponent>();
        while (all.MoveNext(out var uid, out var returned))
        {
            Offer((uid, returned));
        }
    }
}
