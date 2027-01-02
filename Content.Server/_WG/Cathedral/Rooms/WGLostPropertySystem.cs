using System.Linq;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.World;
using Content.Server.Forensics;
using Content.Shared.Explosion.Components;
using Content.Shared.GameTicking;
using Content.Server.Popups;
using Content.Server._WG.Cathedral.Relics;
using Content.Shared._WG.Cathedral;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Procession;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.Hands;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Rooms;

/// <summary>The holes along the porch's wall. One has your name over it: the one you were given.</summary>
[RegisterComponent]
public sealed partial class WGPigeonholesComponent : Component;

/// <summary>Moves things visitors drop on the ground to the church porch two bells later, labelled with their kept name. What nobody has come back for as the world goes under is the Reliquary's.</summary>
public sealed partial class WGLostPropertySystem : EntitySystem
{
    private const string Holes = "wg-lost-property";

    /// <summary>Things a name can have in the porch, and breaths something lies until it is picked up.</summary>
    private const int Most = 30, Lies = 2;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralSystem _cathedral = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGTimetableSystem _table = default!;

    private readonly record struct Dropped(EntityUid Item, EntityUid By, string Name, long Breath);

    /// <summary>What lies about, and what has been brought in, by whom it was dropped and the name that was kept for them.</summary>
    private readonly List<Dropped> _dropped = new();
    private readonly Dictionary<EntityUid, (string Name, List<EntityUid> Things)> _kept = new();
    private long _breath;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCathedralVisitorComponent, DidUnequipHandEvent>(OnLetGo);
        SubscribeLocalEvent<WGPigeonholesComponent, InteractHandEvent>(OnHand);
        SubscribeLocalEvent<WGPigeonholesComponent, GetVerbsEvent<Verb>>(OnVerbs);
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _dropped.Clear();
            _kept.Clear();
        });
    }

    private void OnLetGo(Entity<WGCathedralVisitorComponent> ent, ref DidUnequipHandEvent args)
    {
        var item = args.Unequipped;
        if (!HasComp<ItemComponent>(item) || HasComp<WGKeystoneComponent>(item) || HasComp<WGSultanIconComponent>(item) || HasComp<WGRelicComponent>(item) || HasComp<ActiveTimerTriggerComponent>(item))
            return;

        _dropped.RemoveAll(one => one.Item == item);
        _dropped.Add(new Dropped(item, ent, ent.Comp.Kept, WGCathedralBreath.Count(_timing.CurTime)));
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var breath = WGCathedralBreath.Count(_timing.CurTime);
        if (breath == _breath)
            return;

        _breath = breath;
        Gather(breath);
    }

    /// <summary>Has whatever has lain through two breaths out of everybody's sight brought in. How much there was.</summary>
    public int Gather(long breath)
    {
        if (_dropped.Count == 0)
            return 0;

        var holes = EntityQueryEnumerator<WGPigeonholesComponent>();
        if (!holes.MoveNext(out var porch, out _))
            return 0;

        var box = _containers.EnsureContainer<Container>(porch, Holes);
        var brought = 0;
        for (var i = _dropped.Count - 1; i >= 0; i--)
        {
            var (item, by, of, since) = _dropped[i];
            // Whatever is in somebody's hands or pockets, in a crate or aboard a ship isn't lost.
            if (TerminatingOrDeleted(item) || !TryComp<WGCathedralLayerComponent>(Transform(item).ParentUid, out var layer) || !layer.Ground || Transform(item).Anchored)
            {
                _dropped.RemoveAt(i);
                continue;
            }

            // None of them goes where the song doesn't carry.
            if (breath - since < Lies || _quiet.IsQuiet(item) || !_table.IsUnseen(_transform.GetMapCoordinates(item)))
                continue;

            _dropped.RemoveAt(i);
            // They may be up a stair, dead or gone by now, but a name was kept for them.
            var name = CompOrNull<WGPlaceKeptComponent>(by)?.Name ?? CompOrNull<WGCathedralVisitorComponent>(by)?.Kept ?? of;
            if (!_kept.TryGetValue(by, out var hole))
                _kept[by] = hole = (string.IsNullOrEmpty(name) ? Loc.GetString("wg-cathedral-lost-nobody") : name, new List<EntityUid>());
            hole.Things.RemoveAll(thing => TerminatingOrDeleted(thing) || !box.Contains(thing));
            if (hole.Things.Count >= Most || !_containers.Insert(item, box))
                continue;

            // Whoever found it has wiped it.
            RemComp<ForensicsComponent>(item);
            hole.Things.Add(item);
            brought++;
        }

        return brought;
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase == WGCathedralPhase.Under && args.From is WGCathedralPhase.Up or WGCathedralPhase.Sinking)
            GiveUp();
    }

    /// <summary>Takes what lies there for those who aren't on the world to the Reliquary.</summary>
    public void GiveUp()
    {
        foreach (var (owner, hole) in _kept)
        {
            if (!TerminatingOrDeleted(owner) && _world.OnWorld(Transform(owner).MapUid))
                continue;

            _kept.Remove(owner);
            foreach (var thing in hole.Things)
            {
                if (!TerminatingOrDeleted(thing) && _containers.TryGetContainingContainer(thing, out var box) && box.ID == Holes && _containers.Remove(thing, box))
                    _cathedral.Shelve(thing);
            }
        }
    }

    private void OnHand(Entity<WGPigeonholesComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (Take(args.User, args.User) == 0)
            _popup.PopupEntity(Loc.GetString("wg-cathedral-lost-none", ("name", CompOrNull<WGCathedralVisitorComponent>(args.User)?.Kept is { Length: > 0 } kept ? kept : Loc.GetString("wg-cathedral-lost-nobody"))), ent, args.User);
        else
            _popup.PopupEntity(Loc.GetString("wg-cathedral-lost-yours"), ent, args.User);
    }

    /// <summary>Anyone can look into anybody's.</summary>
    private void OnVerbs(Entity<WGPigeonholesComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        foreach (var (owner, hole) in _kept)
        {
            var count = hole.Things.Count(thing => !TerminatingOrDeleted(thing) && _containers.TryGetContainingContainer(thing, out var box) && box.ID == Holes);
            if (count > 0)
                args.Verbs.Add(new Verb { Text = Loc.GetString("wg-cathedral-lost-take", ("name", hole.Name), ("count", count)), Act = () => Take(user, owner) });
        }
    }

    /// <summary>Takes everything that lies there for somebody out, to the feet of whoever took it. How much there was.</summary>
    public int Take(EntityUid user, EntityUid owner)
    {
        if (!_kept.Remove(owner, out var hole))
            return 0;

        var to = Transform(user).Coordinates;
        var taken = 0;
        foreach (var thing in hole.Things)
        {
            if (TerminatingOrDeleted(thing) || !_containers.TryGetContainingContainer(thing, out var box) || box.ID != Holes || !_containers.Remove(thing, box))
                continue;

            _transform.SetCoordinates(thing, to);
            taken++;
        }

        return taken;
    }
}
