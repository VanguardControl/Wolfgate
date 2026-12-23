using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.GameTicking;
using Content.Server.Parallax;
using Content.Shared._WG.RaceVulpkanin;
using Content.Shared.Burial.Components;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceVulpkanin;

/// <summary>
/// A small bundle buried in soft planet ground: dug with paws, filled, covered, and found again by nose, by a close
/// look or with a shovel. It is only dug where the ground lasts the round, its tile is kept when the terrain round
/// it unloads, and whatever would take the ground away leaves the contents lying there.
/// </summary>
public sealed partial class WGBuriedCacheSystem : EntitySystem
{
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGNoseSystem _nose = default!;
    [Dependency] private WGSoftGroundSystem _ground = default!;

    private static readonly EntProtoId Hole = "WGPawHole";
    private static readonly EntProtoId Buried = "WGBuriedCache";

    /// <summary>Tiles from which a digger standing still smells its own cache.</summary>
    public const float OwnRange = 8f;

    /// <summary>Tiles from which sniffing the ground finds anyone's.</summary>
    public const float SniffRange = 5f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPawDiggerComponent, WGPawDigEvent>(OnDig);
        SubscribeLocalEvent<WGPawDiggerComponent, WGCacheDigDoAfterEvent>(OnDug);
        SubscribeLocalEvent<WGPawDiggerComponent, WGNoseSettledEvent>(OnSettled);
        SubscribeLocalEvent<WGPawDiggerComponent, WGGroundSniffedEvent>(OnGroundSniffed);
        SubscribeLocalEvent<WGPawHoleComponent, ContainerIsInsertingAttemptEvent>(OnInsertAttempt);
        SubscribeLocalEvent<WGPawHoleComponent, WGCacheCoverDoAfterEvent>(OnCovered);
        SubscribeLocalEvent<WGPawHoleComponent, AnchorStateChangedEvent>(OnHoleLoosened);
        SubscribeLocalEvent<WGBuriedCacheComponent, InteractUsingEvent>(OnShovel);
        SubscribeLocalEvent<WGBuriedCacheComponent, InteractHandEvent>(OnTouched);
        SubscribeLocalEvent<WGBuriedCacheComponent, WGCacheOpenDoAfterEvent>(OnOpened);
        SubscribeLocalEvent<WGBuriedCacheComponent, AnchorStateChangedEvent>(OnCacheLoosened);
        SubscribeLocalEvent<WGBuriedCacheComponent, EntityTerminatingEvent>(OnCacheTerminating);
    }

    #region Digging

    private void OnDig(Entity<WGPawDiggerComponent> ent, ref WGPawDigEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!_ground.TryGetGround(ent, out var ground, out var tile))
        {
            _popup.PopupEntity(Loc.GetString("wg-dig-no-ground"), ent, ent);
            return;
        }

        if (FindNear<WGPawHoleComponent>(ground, tile) is { } hole)
        {
            if (hole.Comp.Digger != ent.Owner)
            {
                _popup.PopupEntity(Loc.GetString("wg-cache-not-yours"), hole, ent);
                return;
            }

            if (Start(ent, ent.Comp.CacheCoverDelay, new WGCacheCoverDoAfterEvent(), hole))
                _popup.PopupEntity(Loc.GetString("wg-cache-cover-start"), ent, ent);
            return;
        }

        if (FindNear<WGBuriedCacheComponent>(ground, tile) is { } cache)
        {
            if (Start(ent, ent.Comp.CacheDigDelay, new WGCacheOpenDoAfterEvent(), cache))
                _popup.PopupEntity(Loc.GetString("wg-cache-open-start"), ent, ent);
            return;
        }

        if (Refusal(ent, ground, tile) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return;
        }

        if (Start(ent, ent.Comp.CacheDigDelay, new WGCacheDigDoAfterEvent(), ent))
            _popup.PopupEntity(Loc.GetString("wg-cache-dig-start"), ent, ent);
    }

    /// <summary>Why no hole can be dug on a tile, or null if one can.</summary>
    private string? Refusal(Entity<WGPawDiggerComponent> ent, Entity<BiomeComponent, MapGridComponent> ground, Vector2i tile)
    {
        if (!TerminatingOrDeleted(ent.Comp.Cache))
            return "wg-cache-already";

        if (!_ground.Lasts(ground))
            return "wg-cache-ground-passing";

        return _ground.CanDig(ground, tile) ? null : "wg-dig-too-hard";
    }

    private bool Start(Entity<WGPawDiggerComponent> ent, TimeSpan delay, DoAfterEvent done, EntityUid target)
    {
        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, delay, done, target, target)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            }))
            return false;

        _audio.PlayPvs(ent.Comp.DigSound, ent);
        return true;
    }

    private void OnDug(Entity<WGPawDiggerComponent> ent, ref WGCacheDigDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (!_ground.TryGetGround(ent, out var ground, out var tile))
            return;

        if (Refusal(ent, ground, tile) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return;
        }

        // Kept from here on: the terrain neither unloads this tile nor grows anything on it.
        _biome.WgPinTiles((ground.Owner, ground.Comp1), new[] { tile });
        var hole = SpawnAttachedTo(Hole, _map.GridTileToLocal(ground.Owner, ground.Comp2, tile));
        Comp<WGPawHoleComponent>(hole).Digger = ent;
        ent.Comp.Cache = hole;
        _popup.PopupEntity(Loc.GetString("wg-cache-dug"), ent, ent);
    }

    #endregion

    #region The open hole

    private void OnInsertAttempt(Entity<WGPawHoleComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID == StorageComponent.ContainerId
            && (args.Container.ContainedEntities.Count >= ent.Comp.MaxItems && !args.Container.Contains(args.EntityUid) || HoldsSomeone(args.EntityUid)))
            args.Cancel();
    }

    /// <summary>Whether an item is, or has in it, a creature or a mind. Nobody can be buried.</summary>
    private bool HoldsSomeone(EntityUid uid)
    {
        if (HasComp<MobStateComponent>(uid) || TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind)
            return true;

        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HoldsSomeone(child))
                return true;
        }

        return false;
    }

    private void OnCovered(Entity<WGPawHoleComponent> ent, ref WGCacheCoverDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !TryComp<StorageComponent>(ent, out var storage))
            return;

        args.Handled = true;
        var items = storage.Container.ContainedEntities.ToArray();
        QueueDel(ent);
        if (items.Length == 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-cache-filled-in"), args.User, args.User);
            return;
        }

        var where = Transform(ent).Coordinates;
        var buried = SpawnAttachedTo(Buried, where);
        Comp<WGBuriedCacheComponent>(buried).Digger = ent.Comp.Digger;
        var cache = _containers.EnsureContainer<Container>(buried, WGBuriedCacheComponent.ContainerId);
        foreach (var item in items)
        {
            _containers.Insert(item, cache, force: true);
        }

        // Anything the ground didn't take stays on top of it.
        _containers.EmptyContainer(storage.Container, true, where);
        if (TryComp<WGPawDiggerComponent>(ent.Comp.Digger, out var digger))
            digger.Cache = buried;

        _popup.PopupEntity(Loc.GetString("wg-cache-covered"), args.User, args.User, PopupType.Medium);
        _adminLog.Add(LogType.Storage, LogImpact.Low,
            $"{ToPrettyString(args.User):player} buried {string.Join(", ", items.Select(item => ToPrettyString(item).ToString()))} at {where}");
    }

    private void OnHoleLoosened(Entity<WGPawHoleComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (args.Anchored || args.Detaching || args.Reanchoring || TerminatingOrDeleted(ent) || !TryComp<StorageComponent>(ent, out var storage))
            return;

        _containers.EmptyContainer(storage.Container, true, Transform(ent).Coordinates);
        QueueDel(ent);
    }

    #endregion

    #region The buried cache

    private void OnShovel(Entity<WGBuriedCacheComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<ShovelComponent>(args.Used, out var shovel))
            return;

        args.Handled = true;
        var delay = ent.Comp.ShovelDelay / Math.Max(shovel.SpeedModifier, 0.1f);
        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, delay, new WGCacheOpenDoAfterEvent(), ent, ent, args.Used)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            }))
            return;

        _popup.PopupEntity(Loc.GetString("wg-cache-open-start"), args.User, args.User);
    }

    private void OnTouched(Entity<WGBuriedCacheComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString(HasComp<WGPawDiggerComponent>(args.User) ? "wg-cache-use-paws" : "wg-cache-use-shovel"), ent, args.User);
    }

    private void OnOpened(Entity<WGBuriedCacheComponent> ent, ref WGCacheOpenDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        var items = Unearth(ent);
        _popup.PopupEntity(Loc.GetString("wg-cache-opened"), args.User, args.User);
        _adminLog.Add(LogType.Storage, LogImpact.Low,
            $"{ToPrettyString(args.User):player} dug up {string.Join(", ", items.Select(item => ToPrettyString(item).ToString()))} buried by {ToPrettyString(ent.Comp.Digger)}");
    }

    private void OnCacheLoosened(Entity<WGBuriedCacheComponent> ent, ref AnchorStateChangedEvent args)
    {
        // The ground went out from under it: a shaft, a blast. What was in it is left there.
        if (!args.Anchored && !args.Detaching && !args.Reanchoring && !TerminatingOrDeleted(ent))
            Unearth(ent);
    }

    private void OnCacheTerminating(Entity<WGBuriedCacheComponent> ent, ref EntityTerminatingEvent args)
    {
        // Only an admin deletes a world mid-round, but the digger should hear of it.
        if (_ticker.RunLevel != GameRunLevel.InRound || TerminatingOrDeleted(ent.Comp.Digger)
            || !_containers.TryGetContainer(ent, WGBuriedCacheComponent.ContainerId, out var cache) || cache.ContainedEntities.Count == 0)
            return;

        _popup.PopupEntity(Loc.GetString("wg-cache-lost"), ent.Comp.Digger, ent.Comp.Digger, PopupType.LargeCaution);
    }

    /// <summary>Leaves the contents on the ground and removes the cache. Returns what was in it.</summary>
    private List<EntityUid> Unearth(Entity<WGBuriedCacheComponent> ent)
    {
        QueueDel(ent);
        return _containers.TryGetContainer(ent, WGBuriedCacheComponent.ContainerId, out var cache)
            ? _containers.EmptyContainer(cache, true, Transform(ent).Coordinates)
            : new List<EntityUid>();
    }

    #endregion

    #region Smelling it

    private void OnSettled(Entity<WGPawDiggerComponent> ent, ref WGNoseSettledEvent args)
    {
        if (ent.Comp.Cache is { } cache && HasComp<WGBuriedCacheComponent>(cache) && Distance(ent, cache) <= OwnRange)
            Show(ent, new List<EntityUid> { cache });
    }

    private void OnGroundSniffed(Entity<WGPawDiggerComponent> ent, ref WGGroundSniffedEvent args)
    {
        var found = new List<EntityUid>();
        var caches = AllEntityQuery<WGBuriedCacheComponent>();
        while (caches.MoveNext(out var uid, out _))
        {
            if (Distance(ent, uid) <= SniffRange)
                found.Add(uid);
        }

        if (found.Count == 0)
            return;

        args.Found = true;
        Show(ent, found);
        _popup.PopupEntity(Loc.GetString("wg-cache-smelled"), ent, ent);
    }

    private void Show(EntityUid nose, List<EntityUid> caches)
    {
        if (Transform(nose).MapUid is { } map)
            _nose.SendWisps(nose, WGWispKind.Cache, map, caches.Select(cache => new WGWisp(Transform(cache).LocalPosition, 1f)).ToList(), WGGroundNoseSystem.CueSeconds);
    }

    private float Distance(EntityUid from, EntityUid to)
    {
        return Transform(from).MapUid == Transform(to).MapUid
            ? (_transform.GetWorldPosition(from) - _transform.GetWorldPosition(to)).Length()
            : float.MaxValue;
    }

    /// <summary>The nearest hole or cache on a tile or the ones round it.</summary>
    private Entity<T>? FindNear<T>(Entity<BiomeComponent, MapGridComponent> ground, Vector2i tile) where T : IComponent
    {
        Entity<T>? near = null;
        for (var x = -1; x <= 1; x++)
        for (var y = -1; y <= 1; y++)
        {
            var anchored = _map.GetAnchoredEntities(ground.Owner, ground.Comp2, tile + new Vector2i(x, y));
            while (anchored.MoveNext(out var uid))
            {
                if (!TryComp<T>(uid.Value, out var comp) || TerminatingOrDeleted(uid.Value) || near != null && (x != 0 || y != 0))
                    continue;

                near = new Entity<T>(uid.Value, comp);
            }
        }

        return near;
    }

    #endregion
}
