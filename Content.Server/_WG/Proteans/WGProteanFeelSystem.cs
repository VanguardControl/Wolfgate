using System.Linq;
using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Proteans;
using Content.Shared.Atmos;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Proteans;

/// <summary>
/// Feeling something out: a hand laid on a door tells a Protean whether there is air past it and roughly how many are
/// moving there, and on an item what it is made of and what that is worth to it. Somebody standing still isn't felt.
/// </summary>
public sealed partial class WGProteanFeelSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGNanomassSystem _nanomass = default!;
    [Dependency] private WGProteanChewSystem _chew = default!;
    [Dependency] private WGProteanSeatSystem _seats = default!;
    [Dependency] private WGProteanWorkSystem _work = default!;

    /// <summary>Whoever got this far while the hand was on the door, in tiles, was walking.</summary>
    private const float Stepped = 0.3f;

    /// <summary>Slower than this, in tiles a second, is standing still.</summary>
    private const float Walking = 0.25f;

    /// <summary>More than this many can't be told apart.</summary>
    private const int Few = 3;

    /// <summary>Air hotter than this burns, in kelvin.</summary>
    private const float Burning = 373.15f;

    private readonly HashSet<Entity<MobStateComponent>> _near = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGProteanWorkComponent, WGProteanFeelActionEvent>(OnFeel);
        SubscribeLocalEvent<WGProteanControlledComponent, WGProteanFeelActionEvent>(OnDriverFeel);
        SubscribeLocalEvent<WGProteanWorkComponent, WGProteanFeelDoAfterEvent>(OnFelt);
    }

    private void OnDriverFeel(Entity<WGProteanControlledComponent> ent, ref WGProteanFeelActionEvent args)
    {
        if (_work.Driver(ent) is { } protean)
            OnFeel(protean, ref args);
    }

    private void OnFeel(Entity<WGProteanWorkComponent> ent, ref WGProteanFeelActionEvent args)
    {
        if (args.Handled || !_work.TryBody(ent, out var body))
            return;

        args.Handled = StartFeel(ent, body, args.Target);
    }

    /// <summary>Lays a hand on something within reach of the body.</summary>
    public bool StartFeel(Entity<WGProteanWorkComponent> ent, EntityUid body, EntityUid target)
    {
        if (target == body || target == ent.Owner || HasComp<MobStateComponent>(target))
        {
            _seats.Tell(ent, Loc.GetString("wg-protean-feel-someone"));
            return false;
        }

        if (!_interaction.InRangeAndAccessible(body, target, ent.Comp.Reach))
        {
            _seats.Tell(ent, Loc.GetString("wg-protean-work-far"));
            return false;
        }

        var started = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, body, ent.Comp.FeelTime,
            new WGProteanFeelDoAfterEvent(), ent, target: target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            RequireCanInteract = body == ent.Owner,
            DistanceThreshold = ent.Comp.Reach,
            DuplicateCondition = DuplicateConditions.SameEvent,
        });
        if (!started)
            return false;

        ent.Comp.Felt.Clear();
        if (HasComp<DoorComponent>(target) && FarSide(body, target) is { } far)
        {
            foreach (var mob in Beyond(ent, body, target, far))
            {
                ent.Comp.Felt[mob] = Transform(mob).Coordinates;
            }
        }

        _popup.PopupEntity(Loc.GetString("wg-protean-feel-others",
                ("name", Identity.Entity(body, EntityManager)), ("thing", Identity.Entity(target, EntityManager))),
            body, Filter.PvsExcept(ent), true);
        return true;
    }

    private void OnFelt(Entity<WGProteanWorkComponent> ent, ref WGProteanFeelDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target || _work.Body(ent) != args.User)
            return;

        args.Handled = true;
        var line = HasComp<DoorComponent>(target) ? DoorLine(ent, args.User, target) : ItemLine(ent, target);
        ent.Comp.Felt.Clear();
        _seats.Tell(ent, line, PopupType.Medium);
    }

    /// <summary>What is past a door: its air, and who is walking about.</summary>
    public string DoorLine(Entity<WGProteanWorkComponent> ent, EntityUid body, EntityUid door)
    {
        if (FarSide(body, door) is not { } far)
            return Loc.GetString("wg-protean-feel-air-none");

        var moving = Beyond(ent, body, door, far).Count(mob => Moved(ent, mob));
        LocId steps = moving switch
        {
            0 => "wg-protean-feel-steps-none",
            1 => "wg-protean-feel-steps-one",
            <= Few => "wg-protean-feel-steps-few",
            _ => "wg-protean-feel-steps-many",
        };
        return Loc.GetString(AirAt(far)) + "\n" + Loc.GetString(steps);
    }

    private LocId AirAt(MapCoordinates spot)
    {
        var mapUid = _map.GetMapOrInvalid(spot.MapId);
        GasMixture? air;
        if (_map.TryFindGridAt(spot, out var gridUid, out var grid))
            air = _atmos.GetTileMixture(gridUid, mapUid, _map.TileIndicesFor((gridUid, grid), spot));
        else
            air = _atmos.GetTileMixture(null, mapUid, Vector2i.Zero);

        if (air is not { } mixture || mixture.Pressure <= Atmospherics.HazardLowPressure)
            return "wg-protean-feel-air-none";

        if (mixture.Temperature >= Burning)
            return "wg-protean-feel-air-hot";

        return mixture.Pressure < Atmospherics.WarningLowPressure ? "wg-protean-feel-air-thin" : "wg-protean-feel-air-good";
    }

    /// <summary>
    /// The middle of the tile past a door from the body, square to the grid the door is on. A docked airlock's far side is
    /// the other ship. Null if the door is on no grid.
    /// </summary>
    private MapCoordinates? FarSide(EntityUid body, EntityUid door)
    {
        var xform = Transform(door);
        if (xform.GridUid is not { } grid || !HasComp<MapGridComponent>(grid))
            return null;

        var at = _transform.GetMapCoordinates(door, xform);
        var rotation = _transform.GetWorldRotation(grid);
        var toward = (-rotation).RotateVec(at.Position - _transform.GetMapCoordinates(body).Position);
        var step = MathF.Abs(toward.X) >= MathF.Abs(toward.Y)
            ? new Vector2(toward.X < 0f ? -1f : 1f, 0f)
            : new Vector2(0f, toward.Y < 0f ? -1f : 1f);
        return new MapCoordinates(at.Position + rotation.RotateVec(step), at.MapId);
    }

    /// <summary>The living on the far side of the door that nothing solid stands before.</summary>
    private List<EntityUid> Beyond(Entity<WGProteanWorkComponent> ent, EntityUid body, EntityUid door, MapCoordinates far)
    {
        var beyond = new List<EntityUid>();
        var middle = _transform.GetMapCoordinates(door).Position;
        _near.Clear();
        _lookup.GetEntitiesInRange(far, ent.Comp.FeelRange, _near, LookupFlags.Uncontained);
        foreach (var mob in _near)
        {
            if (mob.Owner == body || mob.Owner == ent.Owner || _mobState.IsDead(mob)
                || Vector2.Dot(_transform.GetMapCoordinates(mob).Position - middle, far.Position - middle) <= 0f
                || !_interaction.InRangeUnobstructed(far, mob.Owner, ent.Comp.FeelRange))
                continue;

            beyond.Add(mob);
        }

        return beyond;
    }

    /// <summary>Whether someone has moved since the hand was laid on the door, or came in after.</summary>
    private bool Moved(Entity<WGProteanWorkComponent> ent, EntityUid mob)
    {
        if (TryComp(mob, out PhysicsComponent? physics) && physics.LinearVelocity.Length() > Walking)
            return true;

        if (!ent.Comp.Felt.TryGetValue(mob, out var before))
            return true;

        var now = Transform(mob).Coordinates;
        return now.EntityId != before.EntityId || (now.Position - before.Position).Length() > Stepped;
    }

    /// <summary>What a thing is made of, and how much of the Protean it would make.</summary>
    public string ItemLine(Entity<WGProteanWorkComponent> ent, EntityUid item)
    {
        if (!TryComp(ent, out WGNanomassComponent? nanomass))
            return Loc.GetString("wg-protean-feel-nothing");

        var made = _chew.DishOf(ent, item)?.Materials.Keys.Select(material => material.Id)
                   ?? CompOrNull<PhysicalCompositionComponent>(item)?.MaterialComposition.Keys.AsEnumerable()
                   ?? Enumerable.Empty<string>();
        var names = made.Select(id => _proto.TryIndex<MaterialPrototype>(id, out var material) ? Loc.GetString(material.Name) : id).ToList();
        var mass = _chew.MassLeft(ent, item) ?? _nanomass.MassOf((ent, nanomass), item);
        if (names.Count == 0)
            return Loc.GetString(mass > 0f ? "wg-protean-feel-food" : "wg-protean-feel-nothing");

        var materials = string.Join(", ", names);
        return mass < 1f
            ? Loc.GetString("wg-protean-feel-item-poor", ("materials", materials))
            : Loc.GetString("wg-protean-feel-item", ("materials", materials), ("mass", (int) MathF.Round(mass)));
    }
}
