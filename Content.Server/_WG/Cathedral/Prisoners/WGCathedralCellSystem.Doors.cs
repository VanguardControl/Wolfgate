using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Sight;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Storage.EntitySystems;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Prisoners;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared.Body.Components;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Doors;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Prying.Components;
using Content.Shared.Rejuvenate;
using Content.Shared.Verbs;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.Prisoners;

/// <summary>The doors of the cells, what somebody inside can do about them, and what is done to whoever is brought in.</summary>
public sealed partial class WGCathedralCellSystem
{
    /// <summary>The Drift from which somebody with their eyes shut walks out by the door that is open as it is sung.</summary>
    private const float SungOut = 60f;

    /// <summary>How hurt somebody is left once they have been seen to, as a share of what would put them down again.</summary>
    private const float LeftHurt = 0.4f;

    /// <summary>Tiles from under a drain to the passage it comes out in, at most.</summary>
    private const float DrainReach = 40f;

    /// <summary>What is taken from somebody who is brought in, besides what is in their hands.</summary>
    private static readonly string[] Taken = { "back", "belt", "suitstorage" };

    private static readonly EntProtoId RobeId = "WGCathedralRobe";
    private static readonly TimeSpan BarTakes = TimeSpan.FromSeconds(60), PopupEvery = TimeSpan.FromSeconds(1);

    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private EntityStorageSystem _storage = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;
    [Dependency] private WolfmedSpawnInjurySystem _injuries = default!;

    private readonly Dictionary<EntityUid, TimeSpan> _told = new();

    private void InitializeDoors()
    {
        SubscribeLocalEvent<WGCellDoorComponent, BeforeDoorOpenedEvent>(OnOpen);
        SubscribeLocalEvent<WGCellDoorComponent, BeforePryEvent>(OnPry);
        SubscribeLocalEvent<WGCellDoorComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGCellDoorComponent, GetVerbsEvent<InteractionVerb>>(OnDoorVerbs);
        SubscribeLocalEvent<WGCellDoorComponent, WGCellBarDoAfterEvent>(OnBar);
        SubscribeLocalEvent<WGCellDrainComponent, GetVerbsEvent<InteractionVerb>>(OnDrainVerbs);
        SubscribeLocalEvent<WGCellDrainComponent, WGCellDrainDoAfterEvent>(OnDrain);
    }

    private WGCell? CellOf(Entity<WGCellDoorComponent> door)
    {
        return TryGet(out _, out var cells) && door.Comp.Cell >= 0 && door.Comp.Cell < cells.Cells.Count ? cells.Cells[door.Comp.Cell] : null;
    }

    /// <summary>Whether somebody has the say over who is locked in: the Choir, or their visitors once the chapel is turned.</summary>
    private bool Minds(EntityUid user)
    {
        return _chapels.Turned(Kind) ? !_world.Belongs(user) : _world.IsChoir(user);
    }

    private void OnOpen(Entity<WGCellDoorComponent> ent, ref BeforeDoorOpenedEvent args)
    {
        if (args.Cancelled || CellOf(ent) is not { } cell)
            return;

        // The beadles open every door on the ground as their own, and name nobody. This one isn't for them.
        if (args.User is not { } user || !HasComp<ActorComponent>(user))
        {
            if (cell.Bolted || IsLocked(cell))
                args.Cancel();
            return;
        }

        var inside = Of(user) == cell;
        if (IsLocked(cell) && !(inside ? WalksOut(user) : Minds(user)))
        {
            args.Cancel();
            Refuse(ent, user, inside ? cell.Loosened ? "wg-cathedral-cell-shut-fast" : "wg-cathedral-cell-shut" : "wg-cathedral-cell-shut-street");
            return;
        }

        if (cell.Bolted && !inside)
        {
            args.Cancel();
            Refuse(ent, user, "wg-cathedral-cell-shut-inside");
            return;
        }

        // Whoever opens it from inside draws their own bolt; whoever has the say leaves it unlocked.
        cell.Bolted = false;
        if (!inside)
            cell.Locked = false;
        Show(cell);
    }

    /// <summary>As it is sung the door is open. Somebody far enough gone walks through it.</summary>
    private bool WalksOut(EntityUid mob)
    {
        return _sight.IsShut(mob) && CompOrNull<WGDriftComponent>(mob)?.Mind >= SungOut;
    }

    private void Refuse(EntityUid door, EntityUid user, string line)
    {
        // A door is asked more than once for each try.
        if (!HasComp<ActorComponent>(user) || _told.TryGetValue(user, out var until) && _timing.CurTime < until)
            return;

        _told[user] = _timing.CurTime + PopupEvery;
        _popup.PopupEntity(Loc.GetString(line), door, user);
    }

    private void OnPry(Entity<WGCellDoorComponent> ent, ref BeforePryEvent args)
    {
        if (args.Cancelled || CellOf(ent) is not { } cell || !cell.Bolted && !IsLocked(cell))
            return;

        args.Cancelled = true;
        args.Message = "wg-cathedral-cell-pry";
    }

    private void OnExamined(Entity<WGCellDoorComponent> ent, ref ExaminedEvent args)
    {
        if (CellOf(ent) is not { } cell)
            return;

        // As it is sung the door stands open, whether or not they are far enough gone to walk through it.
        if (IsLocked(cell))
            args.PushMarkup(Loc.GetString(Of(args.Examiner) == cell && _sight.IsShut(args.Examiner) ? "wg-cathedral-cell-examine-sung" : "wg-cathedral-cell-examine-locked"));
        if (Of(args.Examiner) == cell)
            args.PushMarkup(Loc.GetString(cell.Bolted ? "wg-cathedral-cell-examine-bolted" : "wg-cathedral-cell-examine-bolt"));
        if (cell.Loosened)
            args.PushMarkup(Loc.GetString("wg-cathedral-cell-examine-bar"));
    }

    private void OnDoorVerbs(Entity<WGCellDoorComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Hands == null || CellOf(ent) is not { } cell || !IsShut(cell))
            return;

        var user = args.User;
        if (Of(user) == cell)
        {
            args.Verbs.Add(new InteractionVerb
            {
                Text = Loc.GetString(cell.Bolted ? "wg-cathedral-cell-verb-draw" : "wg-cathedral-cell-verb-bolt"),
                Act = () => Bolt(cell, user, !cell.Bolted),
            });
            if (IsLocked(cell))
            {
                args.Verbs.Add(new InteractionVerb
                {
                    Text = Loc.GetString("wg-cathedral-cell-verb-bar"),
                    Message = Loc.GetString(cell.Loosened ? "wg-cathedral-cell-verb-bar-tip-fast" : "wg-cathedral-cell-verb-bar-tip"),
                    Act = () => _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, cell.Loosened ? BarTakes * 2 : BarTakes, new WGCellBarDoAfterEvent(), ent, ent)
                    {
                        BreakOnMove = true,
                        BreakOnDamage = true,
                        NeedHand = true,
                    }),
                });
            }

            return;
        }

        if (!Minds(user) || !_chapels.TryGet(Kind, out _, out var chapel) || !Holds(chapel, cell))
            return;

        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString(cell.Locked ? "wg-cathedral-cell-verb-unlock" : "wg-cathedral-cell-verb-lock"),
            Act = () => Turn(cell, user),
        });
    }

    /// <summary>Shoots or draws the bolt that is on the inside.</summary>
    public void Bolt(WGCell cell, EntityUid user, bool shut)
    {
        if (Of(user) != cell || !IsShut(cell))
            return;

        cell.Bolted = shut;
        Show(cell);
        _popup.PopupEntity(Loc.GetString(shut ? "wg-cathedral-cell-bolted" : "wg-cathedral-cell-drawn"), user, user);
    }

    /// <summary>Somebody who has the say locks a cell on whoever is in it, or unlocks it.</summary>
    public void Turn(WGCell cell, EntityUid user)
    {
        if (!Minds(user) || !IsShut(cell))
            return;

        if (cell.Locked)
        {
            Free(cell);
            cell.Locked = false;
            Show(cell);
            return;
        }

        // The Cells keep the Choir now. They are no place to shut up somebody who came along.
        var turned = _chapels.Turned(Kind);
        if (turned && Within(cell).Any(mob => HasComp<ActorComponent>(mob) && !_world.IsChoir(mob) && !_mobs.IsDead(mob)))
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-cell-somebody"), user, user);
            return;
        }

        cell.Locked = true;
        cell.Bolted = false;
        Show(cell);
        foreach (var mob in Within(cell))
        {
            if (turned ? _world.IsChoir(mob) : !_world.Belongs(mob) && !_mobs.IsDead(mob))
                Imprison(mob, cell, false);
        }
    }

    private void OnBar(Entity<WGCellDoorComponent> ent, ref WGCellBarDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || CellOf(ent) is not { } cell || Of(args.User) != cell || !IsLocked(cell))
            return;

        args.Handled = true;
        cell.Loosened = true;
        cell.Locked = false;
        Show(cell);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-cell-bar-out"), args.User, args.User, PopupType.Medium);
    }

    private void OnDrainVerbs(Entity<WGCellDrainComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Hands == null || Of(ent) is not { } cell || Of(args.User) != cell || Under(ent) == null)
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-cathedral-cell-verb-drain"),
            Act = () => _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.Takes, new WGCellDrainDoAfterEvent(), ent, ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            }),
        });
    }

    private void OnDrain(Entity<WGCellDrainComponent> ent, ref WGCellDrainDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || Under(ent) is not { } under)
            return;

        args.Handled = true;
        _chairs.Put(args.User, under);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-cell-drain-out"), args.User, args.User, PopupType.Medium);
    }

    /// <summary>The passage of the crypts nearest to under a drain.</summary>
    private EntityCoordinates? Under(EntityUid drain)
    {
        if (!_chapels.TryGet(out var ground, out _) || ground.Comp is not { Plan: { } plan, Below: { } below } || !TryComp<MapGridComponent>(below, out var grid)
            || !TryComp<MapGridComponent>(ground, out var above))
            return null;

        var from = _maps.TileIndicesFor(ground, above, Transform(drain).Coordinates) - ground.Comp.Origin;
        Vector2i? best = null;
        var least = DrainReach;
        foreach (var (tile, cell) in plan.Crypts)
        {
            var distance = (tile - from).Length;
            if (cell != WGCathedralCell.Passage || distance >= least || _turf.IsTileBlocked(below, ground.Comp.Origin + tile, Content.Shared.Physics.CollisionGroup.MobMask, grid))
                continue;

            (best, least) = (tile, distance);
        }

        return best is { } found ? _maps.GridTileToLocal(below, grid, ground.Comp.Origin + found) : null;
    }

    /// <summary>Moves what somebody holds, and their back and belt, to a chest between the gates. Their breathing gear stays.</summary>
    private void Strip(EntityUid mob)
    {
        if (!TryGet(out _, out var cells))
            return;

        var tank = CompOrNull<InternalsComponent>(mob)?.GasTankEntity;

        var chests = cells.Chests.Where(chest => !TerminatingOrDeleted(chest)).ToList();
        var chest = chests.Count == 0 ? (EntityUid?) null : _random.Pick(chests);
        foreach (var held in _hands.EnumerateHeld(mob).ToArray())
        {
            if (held != tank && _hands.TryDrop(mob, held, checkActionBlocker: false))
                Keep(held);
        }

        foreach (var slot in Taken)
        {
            if (_inventory.TryGetSlotEntity(mob, slot, out var on) && on != tank && _inventory.TryUnequip(mob, slot, out var item, silent: true, force: true) && item is { } worn)
                Keep(worn);
        }

        void Keep(EntityUid item)
        {
            if (chest is not { } into || TerminatingOrDeleted(item) || HasComp<VirtualItemComponent>(item))
                return;

            _transform.SetCoordinates(item, Transform(into).Coordinates);
            _storage.Insert(item, into);
        }
    }

    /// <summary>Sees to somebody's wounds: they are to hear what they are asked.</summary>
    private void Tend(EntityUid mob)
    {
        _choir.MakeWhole(mob);
        if (!_thresholds.TryGetIncapThreshold(mob, out var limit))
            return;

        var damage = new DamageSpecifier { DamageDict = { ["Blunt"] = FixedPoint2.New(limit.Value.Float() * LeftHurt) } };
        if (!_injuries.Defer(mob, damage))
            _damage.TryChangeDamage(mob, damage, ignoreResistances: true, interruptsDoAfters: false);
    }

    /// <summary>Puts a pilgrim's robe on somebody, or into their hands if they have something on over their clothes.</summary>
    private void Robe(EntityUid mob)
    {
        var robe = SpawnAtPosition(RobeId, Transform(mob).Coordinates);
        if (!_inventory.TryEquip(mob, robe, "outerClothing", silent: true, force: true))
            _hands.TryPickupAnyHand(mob, robe);
    }
}
