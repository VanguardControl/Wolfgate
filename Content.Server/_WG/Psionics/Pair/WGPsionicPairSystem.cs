using System.Linq;
using Content.Server._WG.Psionics.Perception;
using Content.Server._WG.Psionics.Travel;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Pair;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Maps;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Pair;

/// <summary>
/// Pair: something anybody could carry is in two places at once, until somebody takes it from either. There is only ever one
/// of it. The second place holds a look and nothing else, and taking that brings the thing itself over.
/// </summary>
public sealed partial class WGPsionicPairSystem : EntitySystem
{
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;

    private static readonly EntProtoId EchoProto = "WGPsionicPairEcho";
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(0.5);

    /// <summary>How far away the second place can be put.</summary>
    private const float Reach = 6.5f;

    /// <summary>Further apart than this it is only in one.</summary>
    private const float Apart = 12f;

    /// <summary>The places beside something it could be as well, the nearest to the eye first.</summary>
    private static readonly Vector2i[] Beside =
        { new(1, 0), new(-1, 0), new(0, -1), new(0, 1), new(1, -1), new(-1, -1), new(1, 1), new(-1, 1) };

    private readonly List<Entity<WGPsionicPairedComponent>> _over = new();
    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicPairedComponent, InteractHandEvent>(OnTaken, before: new[] { typeof(SharedItemSystem) });
        SubscribeLocalEvent<WGPsionicPairedComponent, InteractUsingEvent>(OnTouched);
        SubscribeLocalEvent<WGPsionicPairedComponent, EntGotInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<WGPsionicPairedComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGPsionicPairedComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGPsionicLetGoEvent>(OnLetGo);
    }

    /// <summary>
    /// Puts something in two places: whatever lies where the psion points, beside itself, or else what they hold, over there.
    /// False, with why, if it can't be.
    /// </summary>
    public bool Pair(EntityUid psion, EntityUid? target, EntityCoordinates? spot, TimeSpan time, out string? refusal)
    {
        refusal = null;
        EntityUid item;
        EntityCoordinates at;
        if (target is { } lying && HasComp<ItemComponent>(lying) && IsLoose(lying))
        {
            item = lying;
            at = NextTo(lying);
        }
        else if (_hands.GetActiveItem(psion) is { } held && (spot ?? (target is { } there ? Transform(there).Coordinates : null)) is { } over)
        {
            item = held;
            at = over;
            if (!_examine.InRangeUnOccluded(psion, _transform.ToMapCoordinates(at), Reach) || IsWall(at))
            {
                refusal = Loc.GetString("wg-psionics-pair-no-room");
                return false;
            }
        }
        else
        {
            refusal = Loc.GetString("wg-psionics-pair-nothing");
            return false;
        }

        if (IsAlive(item))
        {
            refusal = Loc.GetString("wg-psionics-pair-living");
            return false;
        }

        if (HasComp<VirtualItemComponent>(item) || HasComp<UnremoveableComponent>(item))
        {
            refusal = Loc.GetString("wg-psionics-pair-nothing");
            return false;
        }

        // One thing at a time, and only ever in two places.
        LetGo(psion);
        RemComp<WGPsionicPairedComponent>(item);

        var until = _timing.CurTime + time;
        var echo = SpawnAtPosition(EchoProto, at);
        _transform.SetWorldRotation(echo, _transform.GetWorldRotation(IsLoose(item) ? item : psion));
        var meta = MetaData(item);
        _meta.SetEntityName(echo, meta.EntityName);
        _meta.SetEntityDescription(echo, meta.EntityDescription);
        Mark(echo, item, psion, until, true);
        Mark(item, echo, psion, until, false);

        var colour = CompOrNull<WGPsionComponent>(psion)?.Colour ?? WGPsionics.FieldBlue;
        _psionics.Shimmer(at, colour, 0.5f, 0.5f);
        _popup.PopupEntity(Loc.GetString("wg-psionics-pair-made"), echo, psion);
        return true;
    }

    private void Mark(EntityUid uid, EntityUid other, EntityUid psion, TimeSpan until, bool echo)
    {
        var pair = AddComp<WGPsionicPairedComponent>(uid);
        pair.Other = other;
        pair.Echo = echo;
        pair.Psion = psion;
        pair.Until = until;
        Dirty(uid, pair);
    }

    /// <summary>Lying about, in no container and on nobody.</summary>
    private bool IsLoose(EntityUid uid)
    {
        var xform = Transform(uid);
        return !xform.Anchored && (HasComp<MapGridComponent>(xform.ParentUid) || HasComp<MapComponent>(xform.ParentUid));
    }

    /// <summary>A mouse, or anything with somebody in it.</summary>
    private bool IsAlive(EntityUid uid)
    {
        return HasComp<MobStateComponent>(uid) || TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind;
    }

    private bool IsWall(EntityCoordinates at)
    {
        return _turf.TryGetTileRef(at, out var tile) && _turf.IsTileBlocked(tile.Value, CollisionGroup.Impassable);
    }

    /// <summary>A free place beside something, or just next to it where there is none.</summary>
    private EntityCoordinates NextTo(EntityUid uid)
    {
        var here = Transform(uid).Coordinates;
        foreach (var side in Beside)
        {
            var at = here.Offset(side);
            if (!IsWall(at) && _examine.InRangeUnOccluded(uid, _transform.ToMapCoordinates(at), 2f))
                return at;
        }

        return here.Offset(new System.Numerics.Vector2(0.3f, 0f));
    }

    /// <summary>Somebody takes it where it only might be: it was there all along, and nowhere else.</summary>
    private void OnTaken(Entity<WGPsionicPairedComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !ent.Comp.Echo)
            return;

        args.Handled = true;
        if (ent.Comp.Other is not { } item || TerminatingOrDeleted(item) || !HasComp<HandsComponent>(args.User))
            return;

        // Out of play, it is being written down with whatever it lies in, and would be in two places for good.
        if (Paused(item))
            return;

        var at = Transform(ent).Coordinates;
        var rotation = _transform.GetWorldRotation(ent);
        var holder = _container.TryGetContainingContainer((item, null, null), out var container) ? container.Owner : (EntityUid?) null;
        if (container != null && !_container.Remove(item, container, force: true))
            return;

        // Nothing is left to say it was ever in two before it moves.
        RemComp<WGPsionicPairedComponent>(item);
        _transform.SetCoordinates(item, at);
        _transform.SetWorldRotation(item, rotation);
        _hands.TryPickupAnyHand(args.User, item);
        _popup.PopupEntity(Loc.GetString("wg-psionics-pair-taken"), args.User, args.User);
        if (holder is { } lost && lost != args.User)
            _popup.PopupEntity(Loc.GetString("wg-psionics-pair-gone"), lost, lost, PopupType.MediumCaution);
    }

    private void OnTouched(Entity<WGPsionicPairedComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !ent.Comp.Echo)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-psionics-pair-hands"), ent, args.User);
    }

    /// <summary>Picked up, put on or put away, it is here.</summary>
    private void OnInserted(Entity<WGPsionicPairedComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        if (!ent.Comp.Echo)
            RemCompDeferred<WGPsionicPairedComponent>(ent);
    }

    private void OnExamined(Entity<WGPsionicPairedComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-psionics-pair-examine"));
    }

    /// <summary>Whichever place loses it, the look of it goes.</summary>
    private void OnShutdown(Entity<WGPsionicPairedComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Other is not { } other || !TryComp<WGPsionicPairedComponent>(other, out var pair))
            return;

        pair.Other = null;
        if (pair.Echo)
        {
            if (!TerminatingOrDeleted(other))
                _psionics.Shimmer(Transform(other).Coordinates, WGPsionics.FieldBlue, 0.5f, 0.4f);
            QueueDel(other);
        }
        else
            RemCompDeferred<WGPsionicPairedComponent>(other);
    }

    private void OnLetGo(ref WGPsionicLetGoEvent args)
    {
        LetGo(args.Psion);
    }

    /// <summary>Lets whatever a psion holds in two be in one again.</summary>
    private void LetGo(EntityUid psion)
    {
        _over.Clear();
        var query = EntityQueryEnumerator<WGPsionicPairedComponent>();
        while (query.MoveNext(out var uid, out var pair))
        {
            if (!pair.Echo && pair.Psion == psion)
                _over.Add((uid, pair));
        }

        End();
    }

    private void End()
    {
        foreach (var pair in _over)
        {
            RemComp<WGPsionicPairedComponent>(pair);
        }

        _over.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + CheckEvery;
        _over.Clear();
        var query = EntityQueryEnumerator<WGPsionicPairedComponent>();
        while (query.MoveNext(out var uid, out var pair))
        {
            if (!pair.Echo && (_timing.CurTime >= pair.Until || pair.Other is not { } other
                    || !_transform.GetMapCoordinates(uid).InRange(_transform.GetMapCoordinates(other), Apart)))
                _over.Add((uid, pair));
        }

        End();
    }
}
