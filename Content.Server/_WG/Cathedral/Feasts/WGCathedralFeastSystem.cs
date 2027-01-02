using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Planets;
using Content.Server.Chat.Systems;
using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.Strange;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Clothing.Components;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Feasts;

/// <summary>Runs the feast from rising to sinking: tells each level, sets out its gifts and checks what visitors carry. Others read <see cref="On"/>.</summary>
public sealed partial class WGCathedralFeastSystem : EntitySystem
{
    /// <summary>How things that are said for a gift are numbered in <c>feasts.ftl</c>.</summary>
    private const int Thanks = 4;

    /// <summary>One lamp in this many has something by it.</summary>
    private const int GiftEvery = 3;

    /// <summary>Tiles from which somebody sees a thief.</summary>
    private const float SeesThief = 14f;

    /// <summary>How long whoever gave something is let be.</summary>
    private static readonly TimeSpan Vouched = TimeSpan.FromMinutes(3);

    private static readonly ProtoId<EmotePrototype> Hush = "WGHush";

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PointLightSystem _lights = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGCathedralNewsSystem _news = default!;
    [Dependency] private WGCathedralOrbitSystem _orbit = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGPlanetWeatherSystem _weather = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private readonly List<EntityUid> _gifts = new();

    /// <summary>The feast that is being kept now, or null on an ordinary evening.</summary>
    [ViewVariables]
    public WGCathedralFeastPrototype? On { get; private set; }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<WGCathedralArrivedEvent>(OnArrived);
        SubscribeLocalEvent<EntitySpokeEvent>(OnSpoke);
        SubscribeLocalEvent<HandsComponent, EmoteEvent>(OnEmote);
        SubscribeLocalEvent<WGPilgrimComponent, InteractUsingEvent>(OnGiven);
        SubscribeLocalEvent<WGPilgrimComponent, WGFeastLookEvent>(OnLook);
        SubscribeLocalEvent<WGFeastGiftComponent, GotEquippedHandEvent>(OnTaken);
        SubscribeLocalEvent<WGFeastGiftComponent, ExaminedEvent>((Entity<WGFeastGiftComponent> _, ref ExaminedEvent args) => args.PushMarkup(Loc.GetString("wg-cathedral-feast-gift")));
        // The hand is wanted for something else.
        SubscribeLocalEvent<WGHushedComponent, DidEquipHandEvent>((Entity<WGHushedComponent> ent, ref DidEquipHandEvent _) =>
        {
            if (CompOrNull<HandsComponent>(ent)?.CountFreeHands() is not > 0)
                RemCompDeferred<WGHushedComponent>(ent);
        });
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
    }

    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        On = null;
        _gifts.Clear();
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        var world = args.World.Comp;
        switch (world.Phase)
        {
            case WGCathedralPhase.Up:
                Keep(world.Feast);
                break;
            case WGCathedralPhase.Under:
                Keep(null);
                break;
        }
    }

    /// <summary>Begins a feast on every level of the Shard, or ends whichever is kept.</summary>
    public void Keep(ProtoId<WGCathedralFeastPrototype>? feast)
    {
        On = feast is { } id && _proto.TryIndex(id, out var found) ? found : null;
        _orbit.SetLampsOut(On?.Dark == true);
        var levels = EntityQueryEnumerator<WGCathedralLayerComponent>();
        while (levels.MoveNext(out var uid, out var layer))
        {
            layer.Feast = On?.ID;
            Dirty(uid, layer);
        }

        foreach (var gift in _gifts)
        {
            // What somebody has taken is theirs.
            if (!TerminatingOrDeleted(gift) && Transform(gift).ParentUid == Transform(gift).MapUid)
                QueueDel(gift);
        }

        _gifts.Clear();
        if (_world.TryGetGround(out var ground))
        {
            if (On?.Gifts.Count > 0)
                SetOut(ground.Value, On.Gifts, On.Table);

            if (TryComp<WGCathedralLayerComponent>(ground, out _) && _world.TryGetWorld(out var world) && world.Value.Comp.Network is { } network)
                _weather.SetWeather(network, On?.Weather, On?.Weather == null ? TimeSpan.Zero : TimeSpan.FromHours(4));
        }

        var changed = new WGCathedralFeastEvent(On);
        RaiseLocalEvent(ref changed);
    }

    private void OnArrived(ref WGCathedralArrivedEvent args)
    {
        if (On != null)
            _popup.PopupEntity(Loc.GetString(On.Arrive), args.Mob, args.Mob, PopupType.Medium);
    }

    /// <summary>Whether somebody has with them what everybody has tonight. Nobody needs anything on most evenings.</summary>
    public bool Wears(EntityUid mob)
    {
        return On?.Worn switch
        {
            WGFeastWorn.Hand => HasComp<WGHushedComponent>(mob),
            WGFeastWorn.Mask => Masked(mob),
            WGFeastWorn.Bowl => CarriesLight(mob),
            _ => true,
        };
    }

    /// <summary>Whether somebody has a mask on, and not pushed up.</summary>
    public bool Masked(EntityUid mob)
    {
        return _inventory.TryGetSlotEntity(mob, "mask", out var mask) && CompOrNull<MaskComponent>(mask)?.IsToggled != true;
    }

    /// <summary>Whether somebody has anything burning or shining in their hands.</summary>
    public bool CarriesLight(EntityUid mob)
    {
        foreach (var held in _hands.EnumerateHeld(mob))
        {
            if (_lights.TryGetLight(held, out var light) && light.Enabled)
                return true;
        }

        return false;
    }

    /// <summary>A hand to the mouth, and away again.</summary>
    private void OnEmote(Entity<HandsComponent> ent, ref EmoteEvent args)
    {
        if (args.Emote.ID != Hush)
            return;

        var hushed = HasComp<WGHushedComponent>(ent);
        if (!hushed && ent.Comp.CountFreeHands() > 0)
            AddComp<WGHushedComponent>(ent);
        else
            RemComp<WGHushedComponent>(ent);
    }

    private void OnSpoke(EntitySpokeEvent args)
    {
        if (!args.IsWhisper && args.IsVoiced() && HasComp<WGHushedComponent>(args.Source))
            RemCompDeferred<WGHushedComponent>(args.Source);
    }

    /// <summary>Puts something by one lamp in three along every road.</summary>
    private void SetOut(Entity<WGCathedralLandComponent> ground, List<EntProtoId> gifts, EntProtoId? table)
    {
        if (ground.Comp.Plan is not { } plan)
            return;

        foreach (var road in plan.Roads)
        {
            for (var i = road.Index % GiftEvery; i < road.Lamps.Length; i += GiftEvery)
            {
                // It would lie by one lamp of the road that repeats, and not by its copies.
                if (WGLongRoad.IsBy(road.Lamps[i], plan.LongRoad?.Third ?? Vector2i.Zero, WGLongRoad.Half))
                    continue;

                var at = ground.Comp.Origin + road.Lamps[i] + new Vector2(0.5f, 0.2f) + _random.NextVector2(0.2f);
                if (table != null)
                    _gifts.Add(SpawnAttachedTo(table, new EntityCoordinates(ground, ground.Comp.Origin + road.Lamps[i] + new Vector2(0.5f, 0.2f))));
                var gift = SpawnAttachedTo(_random.Pick(gifts), new EntityCoordinates(ground, at));
                AddComp<WGFeastGiftComponent>(gift);
                _gifts.Add(gift);
            }
        }
    }

    /// <summary>What was left by a lamp was left for somebody else.</summary>
    private void OnTaken(Entity<WGFeastGiftComponent> ent, ref GotEquippedHandEvent args)
    {
        RemCompDeferred<WGFeastGiftComponent>(ent);
        _gifts.Remove(ent);
        if (On?.Gifts.Count > 0 && HasComp<WGCathedralVisitorComponent>(args.User))
            _news.Heard(args.User, WGSuspicion.Most, SeesThief);
    }

    /// <summary>On the evening of alms they take whatever they are given, and speak for whoever gave it. On any other WGCathedralNewsSystem sees to it.</summary>
    private void OnGiven(Entity<WGPilgrimComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || On?.Gifts.Count is not > 0 || !HasComp<WGCathedralVisitorComponent>(args.User)
            || CompOrNull<WGWatcherComponent>(ent)?.Beadle == true || !_mobs.IsAlive(ent))
            return;

        args.Handled = true;
        if (!_hands.TryDrop(args.User, args.Used, checkActionBlocker: false))
            return;

        if (!_hands.TryPickupAnyHand(ent, args.Used, checkActionBlocker: false, animate: true))
        {
            // Theirs are full. It goes down beside them, and they have seen it.
            _popup.PopupEntity(Loc.GetString("wg-cathedral-feast-puts-down", ("item", args.Used)), ent, args.User);
        }

        RemComp<WGFeastGiftComponent>(args.Used);
        var said = Turn(ent, args.User) ?? Loc.GetString($"wg-cathedral-feast-thanks-{_random.Next(Thanks) + 1}");
        _news.Vouch(ent, args.User, _timing.CurTime + Vouched);
        if (On?.Mute != true)
            _table.Say(ent, said);
    }

    /// <summary>A paper face is always somebody's who is ashore tonight, and now and then whoever's looking at it.</summary>
    private void OnLook(Entity<WGPilgrimComponent> ent, ref WGFeastLookEvent args)
    {
        if (On?.Worn != WGFeastWorn.Mask)
            return;

        var ashore = _world.Visitors().Select(visitor => visitor.Mob).Where(HasComp<WGCathedralVisitorComponent>).OrderBy(mob => mob.Id).ToList();
        if (ashore.Count == 0)
        {
            args.Text = Loc.GetString("wg-cathedral-feast-mask-nobody");
            return;
        }

        var of = ashore[ent.Owner.Id % ashore.Count];
        args.Text = of == args.Looker ? Loc.GetString("wg-cathedral-feast-mask-you") : Loc.GetString("wg-cathedral-feast-mask", ("name", Name(of)));
    }
}

/// <summary>On something that was left by a lamp for somebody.</summary>
[RegisterComponent]
public sealed partial class WGFeastGiftComponent : Component;

/// <summary>Raised broadcast as the Shard begins to keep a feast, and with null as it ends.</summary>
[ByRefEvent]
public readonly record struct WGCathedralFeastEvent(WGCathedralFeastPrototype? Feast);
