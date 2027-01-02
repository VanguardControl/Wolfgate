using System.Linq;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.Relics;
using Content.Server._WG.Cathedral.World;
using Content.Shared._WG.Cathedral.Rooms;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Placeable;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Rooms;

/// <summary>A key that opens any of the Reliquary's cases.</summary>
[RegisterComponent]
public sealed partial class WGReliquaryKeyComponent : Component;

/// <summary>The Reliquary's cases: each opens to the Precentor's key, or to whoever breaks its glass with everybody near hearing it.</summary>
public sealed partial class WGReliquarySystem : EntitySystem
{
    /// <summary>Tiles within which the glass is heard, and what it counts for with the garrison.</summary>
    private const float Heard = 24f, Loud = 15f;

    private static readonly EntProtoId Glass = "WGCathedralCaseGlass", Shard = "ShardGlass";
    private static readonly TimeSpan Unlocks = TimeSpan.FromSeconds(2);
    private static readonly SoundSpecifier Breaks = new SoundCollectionSpecifier("GlassBreak"), Turns = new SoundPathSpecifier("/Audio/Machines/door_lock_off.ogg");

    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private PlaceableSurfaceSystem _surfaces = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralGarrisonSystem _garrison = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGLastBlowSystem _blows = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralReliquaryComponent, InteractHandEvent>(OnHand);
        SubscribeLocalEvent<WGCathedralReliquaryComponent, InteractUsingEvent>(OnUsing);
        SubscribeLocalEvent<WGCathedralReliquaryComponent, WGCaseUnlockDoAfterEvent>(OnUnlocked);
        SubscribeLocalEvent<WGCathedralReliquaryComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGCathedralReliquaryComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase, after: new[] { typeof(WGRelicSystem), typeof(WGLostPropertySystem) });
    }

    /// <summary>Lays something in a case, or on it while that stands open.</summary>
    public void Put(Entity<WGCathedralReliquaryComponent> stand, EntityUid item)
    {
        if (stand.Comp.Open || !_containers.Insert(item, Box(stand)))
            _transform.SetCoordinates(item, Transform(stand).Coordinates);
    }

    /// <summary>The same with whatever case stands at a place. False if none does.</summary>
    public bool PutAt(EntityCoordinates at, EntityUid item)
    {
        if (_transform.GetGrid(at) is not { } grid || !TryComp<MapGridComponent>(grid, out var tiles))
            return false;

        foreach (var stands in _maps.GetAnchoredEntities((grid, tiles), at))
        {
            if (!TryComp<WGCathedralReliquaryComponent>(stands, out var stand))
                continue;

            Put((stands, stand), item);
            return true;
        }

        return false;
    }

    /// <summary>What lies in a case, to be looked at.</summary>
    private Container Box(EntityUid stand)
    {
        var box = _containers.EnsureContainer<Container>(stand, WGReliquary.Inside);
        (box.ShowContents, box.OccludesLight) = (true, false);
        return box;
    }

    private void OnHand(Entity<WGCathedralReliquaryComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || ent.Comp.Open)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-cathedral-case-locked"), ent, args.User);
    }

    private void OnUsing(Entity<WGCathedralReliquaryComponent> ent, ref InteractUsingEvent args)
    {
        // The Gaoler's Ring opens every lock there is on the Shard.
        if (args.Handled || ent.Comp.Open || !HasComp<WGReliquaryKeyComponent>(args.Used) && CompOrNull<WGRelicComponent>(args.Used)?.Kind != WGRelicKind.Ring)
            return;

        args.Handled = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, Unlocks, new WGCaseUnlockDoAfterEvent(), ent, ent, args.Used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnUnlocked(Entity<WGCathedralReliquaryComponent> ent, ref WGCaseUnlockDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.Open)
            return;

        args.Handled = true;
        Open(ent);
        _audio.PlayPvs(Turns, ent);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-case-unlocked"), ent, args.User);
    }

    private void OnDamaged(Entity<WGCathedralReliquaryComponent> ent, ref DamageChangedEvent args)
    {
        if (ent.Comp.Open || !args.DamageIncreased || args.DamageDelta is not { } delta)
            return;

        ent.Comp.Damage += delta.GetTotal().Float();
        if (ent.Comp.Damage < ent.Comp.Glass)
            return;

        ent.Comp.Broken = true;
        Open(ent);
        ent.Comp.Shard = SpawnAtPosition(Shard, Transform(ent).Coordinates);
        _audio.PlayPvs(Breaks, ent);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-case-broken"), ent, PopupType.MediumCaution);
        _garrison.Noise(_transform.GetWorldPosition(ent), Loud);
        if (_blows.TryWho(ent, args.Origin, out var by))
            _news.Heard(by, WGSuspicion.Most, Heard);
    }

    private void OnExamined(Entity<WGCathedralReliquaryComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.Broken ? "wg-cathedral-case-examine-broken" : ent.Comp.Open ? "wg-cathedral-case-examine-open" : "wg-cathedral-case-examine-locked"));
        foreach (var item in Box(ent).ContainedEntities)
        {
            args.PushText(Loc.GetString("wg-cathedral-case-examine-holds", ("item", item), ("looks", MetaData(item).EntityDescription)));
        }
    }

    /// <summary>Takes the glass off a case, and leaves what was in it lying there.</summary>
    private void Open(Entity<WGCathedralReliquaryComponent> ent)
    {
        ent.Comp.Open = true;
        _surfaces.SetPlaceable(ent, true);
        foreach (var glass in Beside(ent).Where(uid => Prototype(uid) is { } what && what.ID == Glass))
        {
            QueueDel(glass);
        }

        _containers.EmptyContainer(Box(ent), true, Transform(ent).Coordinates);
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase == WGCathedralPhase.Under && args.From != WGCathedralPhase.Tolling)
            Shut();
    }

    /// <summary>Gives every open case its glass again, with whatever was left on it inside.</summary>
    public void Shut()
    {
        var stands = EntityQueryEnumerator<WGCathedralReliquaryComponent, TransformComponent>();
        while (stands.MoveNext(out var uid, out var stand, out var xform))
        {
            stand.Damage = 0f;
            if (!stand.Open)
                continue;

            (stand.Open, stand.Broken) = (false, false);
            _surfaces.SetPlaceable(uid, false);
            QueueDel(stand.Shard);
            foreach (var item in _lookup.GetEntitiesInRange<ItemComponent>(xform.Coordinates, 0.5f, LookupFlags.Uncontained))
            {
                if (item.Owner != stand.Shard)
                    _containers.Insert(item.Owner, Box(uid));
            }

            stand.Shard = null;
            SpawnAttachedTo(Glass, xform.Coordinates);
        }
    }

    /// <summary>What is fixed to the tile a case stands on.</summary>
    private List<EntityUid> Beside(EntityUid stand)
    {
        var xform = Transform(stand);
        return xform.GridUid is { } grid && TryComp<MapGridComponent>(grid, out var tiles) ? _maps.GetAnchoredEntities((grid, tiles), xform.Coordinates).ToList() : new List<EntityUid>();
    }
}
