using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Feasts;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Relics;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Strangers;
using Content.Server.Chat.Systems;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._WG.Cathedral.People;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>Whom somebody at the Wrong Station plays.</summary>
public enum WGStationRole : byte
{
    /// <summary>One of those who wait to be called.</summary>
    Waiting,

    /// <summary>Salutes, and never says a word.</summary>
    Captain,

    /// <summary>Sells nothing, and stamps it.</summary>
    Clerk,

    /// <summary>Sells one relic, for a name.</summary>
    Shopkeeper,

    /// <summary>Hands out empty cups.</summary>
    Barkeeper,

    /// <summary>Has everybody take a seat.</summary>
    Reception,
}

/// <summary>On one of the pilgrims who play the crew of a station.</summary>
[RegisterComponent, Access(typeof(WGWrongStationSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGStationHandComponent : Component
{
    [DataField]
    public WGStationRole Role;

    /// <summary>What they have on their head for it.</summary>
    [DataField]
    public EntProtoId? Hat;

    /// <summary>The mark they stand at.</summary>
    [ViewVariables]
    public int Number;

    /// <summary>Whom they have given what they give, which is once.</summary>
    [ViewVariables]
    public readonly HashSet<EntityUid> Served = new();

    /// <summary>When they last saluted somebody.</summary>
    [ViewVariables]
    public readonly Dictionary<EntityUid, TimeSpan> Saluted = new();

    /// <summary>The name they have bought, which they go by from then on.</summary>
    [ViewVariables]
    public string? Bought;
}

/// <summary>On somebody who has sold their name: as long as they are without the card, nobody on the Shard can say who they are.</summary>
[RegisterComponent, Access(typeof(WGWrongStationSystem))]
public sealed partial class WGSoldNameComponent : Component
{
    [ViewVariables]
    public EntityUid Card;
}

/// <summary>The Wrong Station: a village built like Central, where seven people repeat words from this round. Its shop trades a relic for an ID card.</summary>
public sealed partial class WGWrongStationSystem : EntitySystem
{
    /// <summary>Tiles from which the captain salutes, and from which any of them is heard.</summary>
    private const float Salutes = 5f, Heard = 9f;

    /// <summary>Lines of their own, for as long as nobody has said anything aboard a station.</summary>
    private const int Lines = 8;

    /// <summary>What each is played by, from the first mark on, and which way they face as the map is drawn. All others wait.</summary>
    private static readonly (EntProtoId Body, Vector2i Facing)[] Crew =
    {
        ("WGMobStationCaptain", new Vector2i(0, 1)),
        ("WGMobStationClerk", new Vector2i(-1, 0)),
        ("WGMobStationShopkeeper", new Vector2i(0, -1)),
        ("WGMobStationBarkeeper", new Vector2i(0, -1)),
        ("WGMobStationReception", new Vector2i(1, 0)),
    };

    private static readonly EntProtoId Waits = "WGMobStationWaiting", Cup = "WGCathedralCup", Receipt = "WGCathedralPaperNothing";
    private static readonly ProtoId<EmotePrototype> Salute = "Salute";
    private static readonly SoundSpecifier StampSound = new SoundPathSpecifier("/Audio/Items/Stamp/thick_stamp_sub.ogg", AudioParams.Default.WithVolume(-2f).WithMaxDistance(5f));
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1), Again = TimeSpan.FromSeconds(60);

    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedIdCardSystem _cards = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralChoreSystem _chores = default!;
    [Dependency] private WGCathedralFeastSystem _feasts = default!;
    [Dependency] private WGCathedralSystem _rites = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGRelicSystem _relics = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private TimeSpan _next, _nextLine;

    /// <summary>What the shop has for sale.</summary>
    private EntityUid? _goods;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralBuiltEvent>(OnBuilt, after: new[] { typeof(WGRelicSystem) });
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<WGStationHandComponent, WGStrangerNodeEvent>(OnTold);
        SubscribeLocalEvent<WGStationHandComponent, InteractUsingEvent>(OnGiven);
    }

    private void OnBuilt(ref WGCathedralBuiltEvent args)
    {
        _goods = null;
        Man(args.Ground);
        var counter = args.Ground.Comp.Posts.Where(post => post.Kind == WGCathedralPostKind.Goods).ToList();
        if (counter.Count > 0 && _relics.Spare() is { Count: > 0 } spare)
            _goods = _relics.Lay(_random.Pick(spare), new EntityCoordinates(counter[0].Grid, counter[0].Tile + new Vector2(0.5f, 0.6f)));
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase == WGCathedralPhase.Under && _world.TryGetGround(out var ground))
            Man(ground.Value);
    }

    /// <summary>Whether somebody has sold their name and not got it back.</summary>
    public bool IsNameless(EntityUid mob)
    {
        if (!TryComp<WGSoldNameComponent>(mob, out var sold))
            return false;

        for (var up = sold.Card; Exists(up); up = Transform(up).ParentUid)
        {
            if (up == mob)
                return false;
        }

        return true;
    }

    /// <summary>Puts somebody at every mark that has nobody alive at it.</summary>
    private void Man(Entity<WGCathedralLandComponent> ground)
    {
        foreach (var post in ground.Comp.Posts)
        {
            if (post.Kind == WGCathedralPostKind.Player)
                _chores.Add(ground, land => Man(land, post));
        }
    }

    private void Man(Entity<WGCathedralLandComponent> ground, WGCathedralPost post)
    {
        if (ground.Comp.Plan is not { } plan || !TryComp<WGTimetableComponent>(ground, out var table))
            return;

        var all = EntityQueryEnumerator<WGStationHandComponent>();
        while (all.MoveNext(out var uid, out var other))
        {
            if (other.Number == post.Number && Transform(uid).MapUid == ground.Owner && _mobs.IsAlive(uid))
                return;
        }

        var (body, facing) = post.Number <= Crew.Length ? Crew[post.Number - 1] : (Waits, Vector2i.Zero);
        var at = new EntityCoordinates(post.Grid, post.Tile + new Vector2(0.5f, 0.5f));
        var one = _table.MakePilgrim((ground, table), _random.Next(100000), at, body);
        var hand = Comp<WGStationHandComponent>(one);
        hand.Number = post.Number;

        // They mind nobody, and stay where they belong.
        RemComp<WGWatcherComponent>(one);
        if (TryComp<HTNComponent>(one, out var htn))
        {
            htn.SleepPlayerCheckRangeOverride = NPCSystem.ManualSleepRange;
            _npc.SleepNPC(one, htn);
        }

        // They wear what they have on, and are the same with your eyes shut.
        RemComp<WGFolkComponent>(one);
        if (hand.Hat is { } hat)
        {
            if (_inventory.TryUnequip(one, "head", out var hood, silent: true, force: true))
                QueueDel(hood);
            _inventory.SpawnItemInSlot(one, "head", hat, silent: true, force: true);
        }

        if (facing != Vector2i.Zero)
        {
            var quarter = plan.Sites.FirstOrDefault(site => site.Bounds.Contains(post.Tile - ground.Comp.Origin)).Quarter;
            _transform.SetLocalRotation(one, new Vector2(WGCathedralPlanner.Turn(facing, quarter).X, WGCathedralPlanner.Turn(facing, quarter).Y).ToWorldAngle());
            return;
        }

        foreach (var seat in _lookup.GetEntitiesInRange<StrapComponent>(at, 0.3f))
        {
            if (_buckle.TryBuckle(one, one, seat, popup: false))
                break;
        }
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        var near = new List<EntityUid>();
        var all = EntityQueryEnumerator<WGStationHandComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var hand, out var xform))
        {
            if (!_mobs.IsAlive(uid) || !_table.IsNear(uid, Heard))
                continue;

            if (hand.Role == WGStationRole.Captain)
                Greet((uid, hand), xform, now);
            else if (CompOrNull<WGStrangerComponent>(uid)?.Target == null)
                near.Add(uid);
        }

        if (near.Count == 0 || now < _nextLine || _feasts.On?.Mute == true)
            return;

        _nextLine = now + TimeSpan.FromSeconds(_random.NextFloat(12f, 30f));
        _table.Say(_random.Pick(near), _rites.SaidAboard() ?? Loc.GetString($"wg-cathedral-station-line-{_random.Next(Lines) + 1}"));
    }

    /// <summary>The captain turns to whoever comes near and salutes, once a minute to each.</summary>
    private void Greet(Entity<WGStationHandComponent> ent, TransformComponent xform, TimeSpan now)
    {
        var at = _transform.GetWorldPosition(xform);
        foreach (var (_, mob) in _world.Visitors())
        {
            var way = _transform.GetWorldPosition(mob) - at;
            if (Transform(mob).MapUid != xform.MapUid || way.Length() > Salutes || !_mobs.IsAlive(mob)
                || ent.Comp.Saluted.TryGetValue(mob, out var last) && now < last + Again || !_examine.InRangeUnOccluded(ent, mob, Salutes))
                continue;

            ent.Comp.Saluted[mob] = now;
            _transform.SetWorldRotation(ent, way.ToWorldAngle());
            _chat.TryEmoteWithChat(ent, Salute, ignoreActionBlocker: true, forceEmote: true);
            return;
        }
    }

    private void OnTold(Entity<WGStationHandComponent> ent, ref WGStrangerNodeEvent args)
    {
        switch (ent.Comp.Role, args.Node)
        {
            case (WGStationRole.Barkeeper, "serves"):
                if (!ent.Comp.Served.Add(args.User))
                    args.Line = Loc.GetString("wg-cathedral-station-bar-again");
                else
                    _hands.PickupOrDrop(args.User, SpawnAtPosition(Cup, Transform(args.User).Coordinates));
                break;
            case (WGStationRole.Clerk, "sells"):
                if (!ent.Comp.Served.Add(args.User))
                {
                    args.Line = Loc.GetString("wg-cathedral-station-clerk-again");
                    break;
                }

                var receipt = SpawnAtPosition(Receipt, Transform(args.User).Coordinates);
                Stamp(ent, receipt);
                _hands.PickupOrDrop(args.User, receipt);
                break;
            case (WGStationRole.Shopkeeper, "open") when ent.Comp.Bought is { } name:
                args.Line = Loc.GetString("wg-cathedral-station-shop-bought", ("name", name));
                break;
            case (WGStationRole.Shopkeeper, "sold"):
                args.Line = Sell(ent, args.User);
                break;
        }
    }

    /// <summary>Takes somebody's name for what lies on the counter. Whatever comes of it, this is what the shopkeeper says.</summary>
    private string Sell(Entity<WGStationHandComponent> ent, EntityUid user)
    {
        if (_goods is not { } goods || TerminatingOrDeleted(goods) || !TryComp<WGRelicComponent>(goods, out var relic) || relic.Taken)
            return Loc.GetString("wg-cathedral-station-shop-none");

        if (!_cards.TryFindIdCard(user, out var card) || string.IsNullOrWhiteSpace(card.Comp.FullName))
            return Loc.GetString("wg-cathedral-station-shop-nameless");

        var name = Name(user);
        if (!string.Equals(card.Comp.FullName, name, StringComparison.OrdinalIgnoreCase))
            return Loc.GetString("wg-cathedral-station-shop-other", ("name", card.Comp.FullName));

        // Out of whatever it is kept in, and on to the one who goes by it now.
        if (!_containers.TryRemoveFromContainer(card.Owner, true))
            return Loc.GetString("wg-cathedral-station-shop-nameless");

        if (!_inventory.TryEquip(ent, card, "id", silent: true, force: true))
            _hands.PickupOrDrop(ent, card);
        EnsureComp<WGSoldNameComponent>(user).Card = card;
        ent.Comp.Bought = name;
        _meta.SetEntityName(ent, name);
        _relics.Give((goods, relic), user);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-station-shop-sold"), user, user, PopupType.Medium);
        Log.Info($"{ToPrettyString(user)} has sold their name for {ToPrettyString(goods)}.");
        return Loc.GetString("wg-cathedral-station-shop-thanks", ("name", name));
    }

    /// <summary>The clerk stamps whatever paper is put before them.</summary>
    private void OnGiven(Entity<WGStationHandComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Role != WGStationRole.Clerk || !_mobs.IsAlive(ent) || !HasComp<PaperComponent>(args.Used))
            return;

        args.Handled = true;
        _table.Say(ent, Loc.GetString(Stamp(ent, args.Used) ? "wg-cathedral-station-clerk-stamps" : "wg-cathedral-station-clerk-stamped"));
    }

    private bool Stamp(EntityUid clerk, EntityUid paper)
    {
        var stamp = new StampDisplayInfo { StampedName = "wg-cathedral-station-stamp", StampedColor = Color.FromHex("#a23e3e") };
        if (!_paper.TryStamp((paper, Comp<PaperComponent>(paper)), stamp, "paper_stamp-generic"))
            return false;

        _audio.PlayPvs(StampSound, clerk);
        return true;
    }
}
