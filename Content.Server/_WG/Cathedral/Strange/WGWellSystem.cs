using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Beds;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Cathedral.World;
using Content.Server._WG.Lattice;
using Content.Server.Popups;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Strange;
using Content.Shared._WG.Cathedral.World;
using Content.Shared._WG.Lattice;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cathedral.Strange;

/// <summary>A well of the Shard's. On the stroke whatever is down it is down the one straight across the world instead.</summary>
[RegisterComponent, Access(typeof(WGWellSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGWellComponent : Component
{
    [DataField]
    public TimeSpan Climb = TimeSpan.FromSeconds(3), LidTakes = TimeSpan.FromSeconds(3), Haul = TimeSpan.FromSeconds(2);

    /// <summary>What it is to be down there when the bell goes.</summary>
    [DataField]
    public float Drift = 20f;

    [DataField]
    public SoundSpecifier Drop = new SoundPathSpecifier("/Audio/Effects/Fluids/splash.ogg", AudioParams.Default.WithVolume(-8f).WithPitchScale(0.7f));

    /// <summary>What is heard as somebody goes down it, and as they come up.</summary>
    [DataField]
    public SoundSpecifier GoesDown = new SoundPathSpecifier("/Audio/_WG/Cathedral/Shard/well_down.ogg", AudioParams.Default.WithVolume(-5f)),
        ComesUp = new SoundPathSpecifier("/Audio/_WG/Cathedral/Shard/well_up.ogg", AudioParams.Default.WithVolume(-5f));

    /// <summary>What was dropped down one of them long ago. One of these comes up in each rising.</summary>
    [DataField]
    public List<EntProtoId> Lost = new();

    [ViewVariables]
    public Container Down = default!;

    /// <summary>The well across the world.</summary>
    [ViewVariables]
    public EntityUid? Other;

    /// <summary>Somebody has put the lid on. Nothing goes in or out, whichever way.</summary>
    [ViewVariables]
    public bool Lid;
}

/// <summary>The six wells: climbing down, hauling up, the lids, and what changes places on the bell.</summary>
public sealed partial class WGWellSystem : EntitySystem
{
    /// <summary>People and things that fit in one.</summary>
    private const int People = 2, Things = 30;

    /// <summary>Tiles by which two wells can be off being straight across from each other.</summary>
    private const float Across = 3f;

    /// <summary>How likely it is at each bell that something comes up, until it has.</summary>
    private const float Comes = 0.15f;

    [Dependency] private AppearanceSystem _looks = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralWheelchairSystem _chairs = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGDriftMindSystem _drift = default!;

    private double _t;

    /// <summary>The rising in which something was last brought up.</summary>
    private int _brought;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGWellComponent, ComponentInit>((uid, well, _) => well.Down = _containers.EnsureContainer<Container>(uid, WGWell.Shaft));
        SubscribeLocalEvent<WGCathedralBuiltEvent>(OnBuilt);
        SubscribeLocalEvent<WGWellComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGWellComponent, InteractUsingEvent>(OnUsing);
        SubscribeLocalEvent<WGWellComponent, InteractHandEvent>(OnHand);
        SubscribeLocalEvent<WGWellComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<WGWellComponent, WGWellClimbDoAfterEvent>(OnClimbed);
        SubscribeLocalEvent<WGWellComponent, WGWellHaulDoAfterEvent>(OnHauled);
        SubscribeLocalEvent<WGWellComponent, WGWellLidDoAfterEvent>(OnLid);
        SubscribeLocalEvent<WGWellComponent, ContainerRelayMovementEntityEvent>(OnInsideMoves);
    }

    private void OnBuilt(ref WGCathedralBuiltEvent args)
    {
        _brought = 0;
        Pair(args.Ground, Comp<WGCathedralLayerComponent>(args.Ground).Centre);
    }

    /// <summary>Finds the other end of each of a ground's wells.</summary>
    public void Pair(EntityUid ground, Vector2 centre)
    {
        var wells = new List<(Entity<WGWellComponent> Well, Vector2 At)>();
        var all = EntityQueryEnumerator<WGWellComponent, TransformComponent>();
        while (all.MoveNext(out var uid, out var well, out var xform))
        {
            if (xform.MapUid == ground)
                wells.Add(((uid, well), _transform.GetWorldPosition(xform) - centre));
        }

        foreach (var (well, at) in wells)
        {
            well.Comp.Other = null;
            foreach (var (other, there) in wells)
            {
                // A tile's own middle is half a tile off on both sides.
                if (other.Owner != well.Owner && (there + at - Vector2.One).Length() < Across)
                    well.Comp.Other = other;
            }
        }
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var t = WGCathedralBreath.At(_timing.CurTime);
        var rang = _t < WGCathedralBreath.Stroke && t >= WGCathedralBreath.Stroke;
        _t = t;
        if (!rang)
            return;

        if (_chapels.Kept(WGCathedralChapelKind.Belfry))
        {
            ChangeOver();
            BringUp();
        }

        LetOut();
    }

    /// <summary>The bell: what is down each well is down the other of its pair, if the song carries to both.</summary>
    public void ChangeOver()
    {
        var wells = EntityQueryEnumerator<WGWellComponent>();
        while (wells.MoveNext(out var uid, out var well))
        {
            // Each pair once.
            if (well.Other is not { } far || uid.Id > far.Id || !TryComp<WGWellComponent>(far, out var other) || well.Lid || other.Lid
                || _quiet.IsQuiet(uid) || _quiet.IsQuiet(far))
                continue;

            var (here, there) = (well.Down.ContainedEntities.ToArray(), other.Down.ContainedEntities.ToArray());
            foreach (var one in here.Concat(there))
            {
                _containers.TryRemoveFromContainer(one, true);
            }

            Fill((far, other), here);
            Fill((uid, well), there);
            if (here.Length + there.Length == 0)
                continue;

            _audio.PlayPvs(well.GoesDown, uid);
            _audio.PlayPvs(other.GoesDown, far);
        }
    }

    /// <summary>At one bell of each rising there is something down one of the wells that nobody has dropped there tonight.</summary>
    private void BringUp()
    {
        if (!_world.TryGetWorld(out var world) || world.Value.Comp.Phase != WGCathedralPhase.Up || world.Value.Comp.Rises == _brought || !_random.Prob(Comes))
            return;

        var open = new List<Entity<WGWellComponent>>();
        var wells = EntityQueryEnumerator<WGWellComponent>();
        while (wells.MoveNext(out var uid, out var well))
        {
            if (!well.Lid && well.Lost.Count > 0 && well.Down.ContainedEntities.Count < Things && !_quiet.IsQuiet(uid))
                open.Add((uid, well));
        }

        if (open.Count == 0)
            return;

        _brought = world.Value.Comp.Rises;
        var one = _random.Pick(open);
        _containers.Insert(SpawnAtPosition(_random.Pick(one.Comp.Lost), Transform(one).Coordinates), one.Comp.Down, force: true);
        _audio.PlayPvs(one.Comp.GoesDown, one);
    }

    /// <summary>Whoever has been shut in pushes the lid off once a breath is over, bell or no bell.</summary>
    public void LetOut()
    {
        var wells = EntityQueryEnumerator<WGWellComponent>();
        while (wells.MoveNext(out var uid, out var well))
        {
            if (well.Lid && PeopleIn(well) > 0)
                SetLid((uid, well), false);
        }
    }

    private void Fill(Entity<WGWellComponent> well, EntityUid[] with)
    {
        foreach (var one in with)
        {
            _containers.Insert(one, well.Comp.Down, force: true);
            if (!HasComp<MobStateComponent>(one))
                continue;

            _drift.Add(one, well.Comp.Drift, WGDriftFlavour.Unmooring);
            _popup.PopupEntity(Loc.GetString("wg-cathedral-well-turned"), one, one, PopupType.Medium);
        }
    }

    private int PeopleIn(WGWellComponent well)
    {
        return well.Down.ContainedEntities.Count(HasComp<MobStateComponent>);
    }

    private void OnExamined(Entity<WGWellComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Lid)
            args.PushMarkup(Loc.GetString(PeopleIn(ent.Comp) > 0 ? "wg-cathedral-well-knocks" : "wg-cathedral-well-shut"));
        else if (ent.Comp.Down.ContainedEntities.Count > 0)
            args.PushMarkup(Loc.GetString("wg-cathedral-well-holds"));
        else
            args.PushMarkup(Loc.GetString(WGCathedralBreath.Open(WGCathedralBreath.At(_timing.CurTime)) > 0.3f ? "wg-cathedral-well-light" : "wg-cathedral-well-dark"));
    }

    private void OnUsing(Entity<WGWellComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<ItemComponent>(args.Used))
            return;

        args.Handled = true;
        if (ent.Comp.Lid || ent.Comp.Down.ContainedEntities.Count >= Things)
        {
            _popup.PopupEntity(Loc.GetString(ent.Comp.Lid ? "wg-cathedral-well-shut" : "wg-cathedral-well-full"), ent, args.User);
            return;
        }

        if (!_hands.TryDropIntoContainer(args.User, args.Used, ent.Comp.Down))
            return;

        _audio.PlayPvs(ent.Comp.Drop, ent);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-well-dropped"), ent, args.User);
    }

    /// <summary>An empty hand goes down the rope, and brings up what is there.</summary>
    private void OnHand(Entity<WGWellComponent> ent, ref InteractHandEvent args)
    {
        // From down there it is all out of reach.
        if (args.Handled || ent.Comp.Lid || ent.Comp.Down.Contains(args.User))
            return;

        args.Handled = true;
        if (ent.Comp.Down.ContainedEntities.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-well-nothing"), ent, args.User);
            return;
        }

        Start(ent, args.User, ent.Comp.Haul, new WGWellHaulDoAfterEvent());
    }

    private void OnVerbs(Entity<WGWellComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Down.Contains(args.User))
            return;

        var user = args.User;
        if (!ent.Comp.Lid && HasComp<MobStateComponent>(user))
            args.Verbs.Add(new AlternativeVerb { Text = Loc.GetString("wg-cathedral-well-climb"), Priority = 2, Act = () => Start(ent, user, ent.Comp.Climb, new WGWellClimbDoAfterEvent()) });
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString(ent.Comp.Lid ? "wg-cathedral-well-lid-off" : "wg-cathedral-well-lid-on"),
            Priority = 1,
            Act = () => Start(ent, user, ent.Comp.LidTakes, new WGWellLidDoAfterEvent()),
        });
    }

    private void Start(EntityUid well, EntityUid user, TimeSpan takes, DoAfterEvent done)
    {
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, takes, done, well, well) { BreakOnMove = true, BreakOnDamage = true, NeedHand = true });
    }

    private void OnClimbed(Entity<WGWellComponent> ent, ref WGWellClimbDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        ClimbIn(ent, args.User);
    }

    /// <summary>Puts somebody down a well, if there is room and it has no lid on.</summary>
    public bool ClimbIn(Entity<WGWellComponent> well, EntityUid mob)
    {
        if (well.Comp.Lid || PeopleIn(well.Comp) >= People)
        {
            _popup.PopupEntity(Loc.GetString(well.Comp.Lid ? "wg-cathedral-well-shut" : "wg-cathedral-well-full"), well, mob);
            return false;
        }

        var chair = _chairs.Of(mob);
        if (!_containers.Insert(mob, well.Comp.Down))
            return false;

        // Their wheelchair goes down after them, and up again.
        if (chair is { } theirs)
            _containers.Insert(theirs, well.Comp.Down, force: true);
        _audio.PlayPvs(well.Comp.GoesDown, well);
        _popup.PopupEntity(Loc.GetString("wg-cathedral-well-in"), mob, mob, PopupType.Medium);
        return true;
    }

    /// <summary>Whoever is down there climbs out by walking.</summary>
    private void OnInsideMoves(Entity<WGWellComponent> ent, ref ContainerRelayMovementEntityEvent args)
    {
        if (ent.Comp.Lid)
        {
            _popup.PopupEntity(Loc.GetString("wg-cathedral-well-lidded"), ent, args.Entity);
            return;
        }

        if (BringUp(ent, args.Entity))
            _audio.PlayPvs(ent.Comp.ComesUp, ent);
    }

    /// <summary>Takes one thing out of a well. With somebody who can't walk comes the wheelchair that is down there.</summary>
    private bool BringUp(Entity<WGWellComponent> well, EntityUid one, EntityCoordinates? to = null)
    {
        if (!_containers.Remove(one, well.Comp.Down, destination: to))
            return false;

        if (_chairs.Needs(one) && well.Comp.Down.ContainedEntities.FirstOrNull(_chairs.IsWheelchair) is { } chair)
            _containers.Remove(chair, well.Comp.Down, destination: to);
        return true;
    }

    private void OnHauled(Entity<WGWellComponent> ent, ref WGWellHaulDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.Lid)
            return;

        args.Handled = true;
        Lift(ent, ent.Comp.Down.ContainedEntities.ToArray(), args.User);
    }

    /// <summary>Whoever is after somebody has them up out of a well, lid or no lid. False if they aren't down one.</summary>
    public bool Haul(EntityUid mob, EntityUid by)
    {
        if (!_containers.TryGetContainingContainer((mob, null, null), out var shaft) || !TryComp<WGWellComponent>(shaft.Owner, out var well))
            return false;

        SetLid((shaft.Owner, well), false);
        Lift((shaft.Owner, well), new[] { mob }, by);
        return true;
    }

    private void Lift(Entity<WGWellComponent> well, EntityUid[] what, EntityUid by)
    {
        var to = Transform(by).Coordinates;
        _audio.PlayPvs(well.Comp.ComesUp, well);
        foreach (var one in what)
            BringUp(well, one, to);
    }

    private void OnLid(Entity<WGWellComponent> ent, ref WGWellLidDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        SetLid(ent, !ent.Comp.Lid);
    }

    /// <summary>Puts the lid on a well, or takes it off.</summary>
    public void SetLid(Entity<WGWellComponent> well, bool on)
    {
        well.Comp.Lid = on;
        _looks.SetData(well, WGWellVisuals.Lid, on);
    }
}
