using System.Numerics;
using Content.Client._WG.VerbMenu;
using Content.Shared._WG.WithinReach;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Placeable;
using Content.Shared.Storage;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.WithinReach;

/// <summary>
/// Lists what the player can reach, from what this client already knows. Works only when asked, and keeps the answers of
/// the last time, so a still pile costs a lookup and little else.
/// </summary>
public sealed partial class WGWithinReachSystem : SharedWGWithinReachSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private WGItemKindSystem _kinds = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>How far a thing's middle can be from the player's and the thing still in reach.</summary>
    private const float LookupRange = 2.6f;

    /// <summary>
    /// How far from a right-click a thing still belongs to its spot. More than the click would hit, so that a click at the
    /// edge of a pile is one on the pile.
    /// </summary>
    public const float SpotSize = 0.75f;

    /// <summary>How long an answer about reach holds while nothing moves.</summary>
    private static readonly TimeSpan CheckAgain = TimeSpan.FromSeconds(1.5);

    /// <summary>How often a thing's name and looks are looked at.</summary>
    private static readonly TimeSpan LookAgain = TimeSpan.FromSeconds(1);

    /// <summary>The most answers about reach that are renewed in one go. The others keep the old answer until their turn.</summary>
    public const int MaxRechecks = 120;

    private readonly HashSet<EntityUid> _found = new();
    private readonly Dictionary<EntityUid, WGReachThing> _things = new();
    private readonly Dictionary<EntityUid, WGReachCheck> _checks = new();
    private readonly Dictionary<(EntityUid Parent, Vector2i Tile), EntityUid> _surfaces = new();
    private readonly List<(EntityUid Crate, EntityUid Parent, Vector2 Middle, float Range)> _crates = new();
    private readonly List<WGReachCheck> _stale = new();
    private readonly List<EntityUid> _gone = new();
    private readonly List<(EntityUid Uid, float Distance)> _furniture = new();

    /// <summary>The numbers of places with the same name. Kept when the window shuts, until they are out of reach.</summary>
    private readonly Dictionary<EntityUid, (string Name, int Number)> _numbers = new();

    private int _pass;
    private int _kindsVersion;

    /// <summary>The items in reach, in no order.</summary>
    public readonly List<WGReachThing> Things = new();

    /// <summary>The racks, crates and bags in reach, in the order they came into it, the player's own last.</summary>
    public readonly List<WGReachPlace> Places = new();

    public int FloorCount { get; private set; }
    public int SpotCount { get; private set; }

    /// <summary>The number of items in reach, without those in the player's bags.</summary>
    public int Total { get; private set; }

    /// <summary>The player's body was left or changed.</summary>
    public event Action? PlayerChanged;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => PlayerChanged?.Invoke());
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(_ =>
        {
            // Asked for early, so the kinds are there by the time the window is.
            _kinds.Ask();
            PlayerChanged?.Invoke();
        });
    }

    /// <summary>Forgets everything, for when nobody looks any more.</summary>
    public void Forget()
    {
        _things.Clear();
        _checks.Clear();
        Things.Clear();
        Places.Clear();
        FloorCount = SpotCount = Total = 0;
    }

    /// <summary>
    /// A point of the world as a point of the grid under it, or else of the player's grid, so that it goes along with a
    /// flying ship. Only away from both is it a point of the map.
    /// </summary>
    public EntityCoordinates Anchor(EntityUid user, MapCoordinates at)
    {
        if (_maps.TryFindGridAt(at, out var under, out _))
            return Xforms.ToCoordinates(under, at);

        var xform = Transform(user);
        return xform.GridUid is { } own && xform.MapID == at.MapId
            ? Xforms.ToCoordinates(own, at)
            : Xforms.ToCoordinates(at);
    }

    /// <summary>Whether a spot is still about in reach.</summary>
    public bool IsSpotNear(EntityUid user, EntityCoordinates spot)
    {
        if (!spot.IsValid(EntityManager))
            return false;

        var at = Xforms.ToMapCoordinates(spot);
        var player = Xforms.GetMapCoordinates(user);
        return at.MapId == player.MapId && Vector2.Distance(at.Position, player.Position) <= Content.Shared.Interaction.SharedInteractionSystem.InteractionRange + SpotSize;
    }

    /// <summary>Works out what is in reach of a player now.</summary>
    public void Refresh(EntityUid user, EntityCoordinates? spot)
    {
        _pass++;
        FloorCount = SpotCount = Total = 0;
        Things.Clear();
        _surfaces.Clear();
        _crates.Clear();
        _found.Clear();
        _kinds.Ask();

        foreach (var place in Places)
        {
            place.Count = 0;
        }

        var kindsChanged = _kindsVersion != _kinds.Version;
        _kindsVersion = _kinds.Version;

        // From inside a locker or a mech, only the own bags are at hand.
        var userXform = Transform(user);
        if (!Containers.IsEntityInContainer(user))
        {
            _lookup.GetEntitiesInRange(userXform.Coordinates, LookupRange, _found,
                LookupFlags.Uncontained | LookupFlags.Approximate);
            FreeNumbers();
            PickRechecks(userXform);
            FindPlaces(user, userXform);
            FindItems(user, userXform, spot, kindsChanged);
        }

        FindBags(user, kindsChanged);
        ForgetUnseen();
    }

    /// <summary>
    /// Racks, crates and other furniture that holds things, before the items that lie on them. The nearest comes first, as
    /// the lookup's own order changes from one time to the next.
    /// </summary>
    private void FindPlaces(EntityUid user, TransformComponent userXform)
    {
        _furniture.Clear();
        var at = Xforms.GetMapCoordinates(user).Position;
        foreach (var uid in _found)
        {
            if (uid != user && (IsSurface(uid) || IsClosed(user, uid)))
                _furniture.Add((uid, MathF.Round(Vector2.Distance(Xforms.GetWorldPosition(uid), at), 1)));
        }

        _furniture.Sort((a, b) => a.Distance == b.Distance ? a.Uid.CompareTo(b.Uid) : a.Distance.CompareTo(b.Distance));
        foreach (var (uid, _) in _furniture)
        {

            if (IsSurface(uid))
            {
                var xform = Transform(uid);
                if (!InReach(user, userXform, uid, xform))
                    continue;

                if (IsOpenCrate(uid, out var crate))
                {
                    // A little more than what shutting it would take in, as things scatter when it opens.
                    var middle = xform.LocalPosition + xform.LocalRotation.RotateVec(crate.EnteringOffset);
                    _crates.Add((uid, xform.ParentUid, middle, crate.EnteringRange + 0.1f));
                    SeePlace(WGReachPlaceKind.Crate, uid);
                }
                else
                {
                    _surfaces[(xform.ParentUid, xform.LocalPosition.Floored())] = uid;
                    SeePlace(WGReachPlaceKind.Surface, uid);
                }
            }
            else if (IsClosed(user, uid))
            {
                if (InReach(user, userXform, uid, Transform(uid)))
                    SeePlace(WGReachPlaceKind.Closed, uid);
            }
        }
    }

    private void FindItems(EntityUid user, TransformComponent userXform, EntityCoordinates? spot, bool kindsChanged)
    {
        var spotParent = EntityUid.Invalid;
        var spotPosition = Vector2.Zero;
        var spotMap = spot is { } at && at.IsValid(EntityManager) ? Xforms.ToMapCoordinates(at) : MapCoordinates.Nullspace;

        foreach (var uid in _found)
        {
            if (uid == user || !HasComp<ItemComponent>(uid) || HasComp<MobStateComponent>(uid))
                continue;

            var xform = Transform(uid);
            if (!IsLoose(xform) || !IsDrawn(uid) || !InReach(user, userXform, uid, xform))
                continue;

            var thing = See(uid, PlaceOf(xform), kindsChanged);
            thing.AtSpot = false;
            if (spotMap.MapId != MapId.Nullspace && spotMap.MapId == xform.MapID)
            {
                if (spotParent != xform.ParentUid)
                {
                    spotParent = xform.ParentUid;
                    spotPosition = Vector2.Transform(spotMap.Position, Xforms.GetInvWorldMatrix(spotParent));
                }

                var offset = xform.LocalPosition - spotPosition;
                thing.AtSpot = offset.LengthSquared() <= SpotSize * SpotSize;
                if (thing.AtSpot)
                    SpotCount++;
            }

            Total++;
            if (thing.Place.Kind == WGReachPlaceKind.Floor)
                FloorCount++;

            // Something with a storage of its own, whose window the player has open.
            if (HasComp<StorageComponent>(uid) && CanUseStorage(user, uid))
                SeeStorage(WGReachPlaceKind.Storage, uid, kindsChanged);
        }

        foreach (var uid in _found)
        {
            if (uid != user && !HasComp<ItemComponent>(uid) && !HasComp<MobStateComponent>(uid) && HasComp<StorageComponent>(uid) &&
                CanUseStorage(user, uid))
                SeeStorage(WGReachPlaceKind.Storage, uid, kindsChanged);
        }
    }

    private void FindBags(EntityUid user, bool kindsChanged)
    {
        foreach (var uid in Inventory.GetHandOrInventoryEntities(user))
        {
            if (HasComp<StorageComponent>(uid) && CanUseStorage(user, uid))
                SeeStorage(WGReachPlaceKind.Bag, uid, kindsChanged);
        }
    }

    private void SeeStorage(WGReachPlaceKind kind, EntityUid storage, bool kindsChanged)
    {
        SeePlace(kind, storage);
        foreach (var item in Comp<StorageComponent>(storage).Container.ContainedEntities)
        {
            if (!HasComp<ItemComponent>(item))
                continue;

            See(item, new WGReachPlaceId(kind, storage), kindsChanged).AtSpot = false;
            if (kind != WGReachPlaceKind.Bag)
                Total++;
        }
    }

    /// <summary>The crate or rack that something lies in or on, or else the floor.</summary>
    private WGReachPlaceId PlaceOf(TransformComponent xform)
    {
        foreach (var (crate, parent, middle, range) in _crates)
        {
            if (parent == xform.ParentUid && Vector2.DistanceSquared(middle, xform.LocalPosition) <= range * range)
                return new WGReachPlaceId(WGReachPlaceKind.Crate, crate);
        }

        return _surfaces.TryGetValue((xform.ParentUid, xform.LocalPosition.Floored()), out var surface)
            ? new WGReachPlaceId(WGReachPlaceKind.Surface, surface)
            : WGReachPlaceId.Floor;
    }

    /// <summary>Whether something has a sprite that is drawn.</summary>
    private bool IsDrawn(EntityUid uid)
    {
        return TryComp<SpriteComponent>(uid, out var sprite) && sprite.Visible;
    }

    private WGReachThing See(EntityUid uid, WGReachPlaceId place, bool kindsChanged)
    {
        var now = _timing.RealTime;
        if (!_things.TryGetValue(uid, out var thing))
            _things[uid] = thing = new WGReachThing(uid);

        if (thing.LookAgainAt <= now || kindsChanged)
        {
            // Spread out, so that a pile isn't looked at all at once each second.
            thing.LookAgainAt = now + LookAgain * (0.75 + uid.Id % 8 / 16.0);
            thing.Key = KeyOf(uid);
            thing.Kinds = _kinds.KindsOf(uid);
        }

        thing.Seen = _pass;
        thing.Place = place;
        Things.Add(thing);

        foreach (var known in Places)
        {
            if (known.Id != place)
                continue;

            known.Count++;
            break;
        }

        return thing;
    }

    private void SeePlace(WGReachPlaceKind kind, EntityUid uid)
    {
        var id = new WGReachPlaceId(kind, uid);
        var name = WGVerbMenuSystem.Title(Name(uid));
        foreach (var known in Places)
        {
            if (known.Id != id || known.Name != name)
                continue;

            known.Seen = _pass;
            return;
        }

        // A crate that opens or shuts keeps its number and its row.
        var old = Places.FindIndex(place => place.Id.Owner == uid && place.Name == name);
        var added = new WGReachPlace(id, name, NumberOf(uid, name)) { Seen = _pass };
        if (old >= 0)
        {
            Places[old] = added;
            return;
        }

        var end = kind == WGReachPlaceKind.Bag ? -1 : Places.FindIndex(place => place.Id.Kind == WGReachPlaceKind.Bag);
        Places.Insert(end < 0 ? Places.Count : end, added);
    }

    /// <summary>The number a place had, or the first that no other place of its name has.</summary>
    private int NumberOf(EntityUid uid, string name)
    {
        if (_numbers.TryGetValue(uid, out var had) && had.Name == name)
            return had.Number;

        var number = 1;
        while (IsTaken(number))
        {
            number++;
        }

        _numbers[uid] = (name, number);
        return number;

        bool IsTaken(int wanted)
        {
            foreach (var (other, known) in _numbers)
            {
                if (other != uid && known.Number == wanted && known.Name == name)
                    return true;
            }

            return false;
        }
    }

    /// <summary>Frees the numbers of what isn't about any more, before others are given.</summary>
    private void FreeNumbers()
    {
        _gone.Clear();
        foreach (var uid in _numbers.Keys)
        {
            if (Deleted(uid) || IsPlaced(uid) && !_found.Contains(uid))
                _gone.Add(uid);
        }

        foreach (var uid in _gone)
        {
            _numbers.Remove(uid);
        }
    }

    /// <summary>
    /// Picks the answers about reach that are renewed this time. The oldest come first, so that each has its turn however
    /// large the pile is and however fast the others run out.
    /// </summary>
    private void PickRechecks(TransformComponent userXform)
    {
        _stale.Clear();
        foreach (var uid in _found)
        {
            if (_checks.TryGetValue(uid, out var check) && !Holds(check, userXform, Transform(uid)))
                _stale.Add(check);
        }

        if (_stale.Count > MaxRechecks)
            _stale.Sort((a, b) => a.CheckedIn.CompareTo(b.CheckedIn));

        for (var i = 0; i < _stale.Count && i < MaxRechecks; i++)
        {
            _stale[i].Turn = _pass;
        }
    }

    /// <summary>Whether an answer is still new, and neither the thing nor the player moved since.</summary>
    private bool Holds(WGReachCheck check, TransformComponent userXform, TransformComponent xform)
    {
        const float moved = 0.05f * 0.05f;
        return check.Until > _timing.RealTime && check.Parent == xform.ParentUid && check.UserParent == userXform.ParentUid &&
               Vector2.DistanceSquared(check.Position, xform.LocalPosition) < moved &&
               Vector2.DistanceSquared(check.UserPosition, userXform.LocalPosition) < moved;
    }

    /// <summary>
    /// Whether something is in sight and reach. The last answer is kept until <see cref="PickRechecks"/> gives it a turn, but
    /// what is hidden by now is gone at once.
    /// </summary>
    private bool InReach(EntityUid user, TransformComponent userXform, EntityUid uid, TransformComponent xform)
    {
        if (IsHidden(user, uid))
            return false;

        if (_checks.TryGetValue(uid, out var check))
        {
            check.Seen = _pass;
            if (check.Turn != _pass)
                return check.Reachable;
        }
        else
        {
            _checks[uid] = check = new WGReachCheck { Seen = _pass };
        }

        check.Reachable = InSightAndReach(user, uid);
        check.Parent = xform.ParentUid;
        check.UserParent = userXform.ParentUid;
        check.Position = xform.LocalPosition;
        check.UserPosition = userXform.LocalPosition;
        check.CheckedIn = _pass;
        check.Until = _timing.RealTime + CheckAgain * (0.75 + uid.Id % 8 / 16.0);
        return check.Reachable;
    }

    private void ForgetUnseen()
    {
        _gone.Clear();
        foreach (var (uid, thing) in _things)
        {
            if (thing.Seen != _pass)
                _gone.Add(uid);
        }

        foreach (var uid in _gone)
        {
            _things.Remove(uid);
        }

        _gone.Clear();
        foreach (var (uid, check) in _checks)
        {
            if (check.Seen != _pass)
                _gone.Add(uid);
        }

        foreach (var uid in _gone)
        {
            _checks.Remove(uid);
        }

        Places.RemoveAll(place => place.Seen != _pass);
    }
}
