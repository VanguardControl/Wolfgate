using System.Linq;
using Content.Server._WG.Cathedral.News;
using Content.Server._WG.Cathedral.World;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.Procession;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Examine;
using Content.Shared.Ghost;
using Content.Shared.Inventory;
using Content.Shared.Light.Components;
using Content.Shared.Mech.Components;
using Content.Shared.Storage;
using Content.Shared.Toggleable;
using Content.Shared.Vehicle.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Laws;

/// <summary>A visitor's light takes the lamps' colour at their third bell, and goes back to its own while anybody suspects them.</summary>
public sealed partial class WGCathedralLightSystem : EntitySystem
{
    /// <summary>Bells after somebody has landed until their light goes over.</summary>
    private const int Bells = 3;

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(0.5);
    private static readonly EntProtoId Glow = "WGCathedralHandLight";

    [Dependency] private AppearanceSystem _looks = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private PointLightSystem _lights = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralHintSystem _hints = default!;
    [Dependency] private WGCathedralQuietSystem _quiet = default!;
    [Dependency] private WGCathedralStrokeSystem _stroke = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    /// <summary>What is known of the lights of one visitor, or of the vehicle they are in: whether they agree, whether one is lit, and the small light at the hand.</summary>
    private sealed class Carrier
    {
        public bool Agrees, Lit;
        public EntityUid? Glow;
    }

    private readonly Dictionary<EntityUid, Carrier> _carriers = new();
    private readonly HashSet<EntityUid> _here = new(), _seen = new();
    private readonly List<EntityUid> _drop = new();
    private TimeSpan _next;
    private bool _held, _struck;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(WGCathedralNewsSystem));
        SubscribeLocalEvent<WGAgreedLightComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>Whether somebody carries a light that is lit and isn't the colour of the lamps.</summary>
    public bool ShowsOwn(EntityUid mob) => _carriers.TryGetValue(mob, out var carrier) && carrier is { Lit: true, Agrees: false };

    /// <summary>Whether what somebody carries is the colour of the lamps.</summary>
    public bool Agrees(EntityUid mob) => _carriers.TryGetValue(mob, out var carrier) && carrier.Agrees;

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var held = _stroke.Held;
        _struck |= held && !_held;
        _held = held;
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        _here.Clear();
        _seen.Clear();
        EntityUid? ground = _world.TryGetGround(out var land) ? land.Value.Owner : null;
        foreach (var (_, mob, outside) in _world.Present())
        {
            if (ground != null && Transform(outside).MapUid == ground && !HasComp<GhostComponent>(mob))
                Carry(outside, now);
        }

        foreach (var (mob, carrier) in _carriers)
        {
            if (!_here.Contains(mob))
                _drop.Add(mob);
            if (!_here.Contains(mob) && carrier.Glow is { } glow)
                QueueDel(glow);
        }

        foreach (var mob in _drop)
        {
            _carriers.Remove(mob);
        }

        _drop.Clear();

        // What was left lying there goes over at the next bell. Anywhere else it is only itself.
        var lamps = EntityQueryEnumerator<WGAgreedLightComponent, TransformComponent>();
        while (lamps.MoveNext(out var uid, out var lamp, out var xform))
        {
            if (_seen.Contains(uid))
                continue;

            if (ground != null && xform.ParentUid == ground)
            {
                var quiet = _quiet.IsQuiet(uid);
                if (quiet || _struck)
                    Turn(uid, lamp, !quiet);
                continue;
            }

            Paint(uid, lamp, lamp.Own);
            RemCompDeferred<WGAgreedLightComponent>(uid);
        }

        _struck = false;
    }

    /// <summary>Works out what colour somebody's lights are, or those of a vehicle with people in it, and gives it to all they hold, wear and ride.</summary>
    private void Carry(EntityUid mob, TimeSpan now)
    {
        // There may be several of them in one vehicle.
        if (!_here.Add(mob))
            return;

        if (!_carriers.TryGetValue(mob, out var carrier))
            _carriers[mob] = carrier = new Carrier();

        var inside = CompOrNull<VehicleInteriorComponent>(mob);
        if (_world.Belongs(mob) || inside?.Passengers.Any(_world.Belongs) == true)
            carrier.Agrees = true;
        else if (!TryComp<WGCathedralVisitorComponent>(mob, out var visitor) || visitor.Worst >= WGSuspicion.Stranger || visitor.Quiet)
            carrier.Agrees = false;
        else if (_struck && Rang(now) - Rang(visitor.Came) >= Bells)
            carrier.Agrees = true;

        carrier.Lit = false;
        if (inside != null)
            Give(mob, carrier);
        else if ((CompOrNull<MechPilotComponent>(mob)?.Mech ?? CompOrNull<RiderComponent>(mob)?.Vehicle) is { } ridden)
            Give(ridden, carrier);

        foreach (var item in _inventory.GetHandOrInventoryEntities(mob))
        {
            Give(item, carrier);
            // What is fixed to a gun or a helmet, but not what lies in a bag.
            if (HasComp<StorageComponent>(item) || !TryComp<ContainerManagerComponent>(item, out var held))
                continue;

            foreach (var container in _containers.GetAllContainers(item, held))
            {
                foreach (var part in container.ContainedEntities)
                {
                    Give(part, carrier);
                }
            }
        }

        // A beam is only its far end: the others are told by a small light on whoever holds it.
        if (!carrier.Lit || inside != null)
        {
            if (carrier.Glow is { } old)
                QueueDel(old);
            carrier.Glow = null;
            return;
        }

        if (carrier.Agrees)
            _hints.Tell(mob, WGCathedralHint.Light);
        if (carrier.Glow is not { } glow || TerminatingOrDeleted(glow))
        {
            carrier.Glow = glow = SpawnAttachedTo(Glow, Transform(mob).Coordinates);
            _transform.SetParent(glow, mob);
        }

        _lights.SetColor(glow, carrier.Agrees ? WGAgreedLightComponent.Amber : Color.White);
        _lights.SetEnergy(glow, carrier.Agrees ? 0.7f : 1.3f);
    }

    /// <summary>How many bells have been struck by a time.</summary>
    private static long Rang(TimeSpan at) => WGCathedralBreath.Count(at - TimeSpan.FromSeconds(WGCathedralBreath.Stroke));

    private void Give(EntityUid item, Carrier carrier)
    {
        if (!_lights.TryGetLight(item, out var light) || HasComp<RgbLightControllerComponent>(item) || HasComp<WGSultanIconComponent>(item)
            // Of a blade that is the blade's own colour.
            || TryComp<ItemTogglePointLightComponent>(item, out var toggle) && toggle.ToggleableVisualsColorModulatesLights)
            return;

        _seen.Add(item);
        carrier.Lit |= light.Enabled;
        if (!TryComp<WGAgreedLightComponent>(item, out var lamp))
        {
            lamp = AddComp<WGAgreedLightComponent>(item);
            lamp.Own = light.Color;
            Dirty(item, lamp);
        }

        Turn(item, lamp, carrier.Agrees);
    }

    /// <summary>Has a light be the colour of the lamps, or its own.</summary>
    private void Turn(EntityUid item, WGAgreedLightComponent lamp, bool agrees)
    {
        if (lamp.Agrees == agrees)
            return;

        lamp.Agrees = agrees;
        Dirty(item, lamp);
        Paint(item, lamp, lamp.Shown);
    }

    /// <summary>Colours a light and what of it is lit in the hand or on the head.</summary>
    private void Paint(EntityUid item, WGAgreedLightComponent lamp, Color color)
    {
        if (TerminatingOrDeleted(item))
            return;

        if (_lights.TryGetLight(item, out var light))
            _lights.SetColor(item, color, light);

        // White leaves the picture as it was drawn. The value stays, or the layer would keep its last colour.
        if (HasComp<AppearanceComponent>(item))
            _looks.SetData(item, ToggleableVisuals.Color, color == lamp.Own ? Color.White : color);
    }

    private void OnExamined(Entity<WGAgreedLightComponent> ent, ref ExaminedEvent args)
    {
        if (_lights.TryGetLight(ent, out var light) && light.Enabled)
            args.PushMarkup(Loc.GetString(ent.Comp.Agrees ? "wg-cathedral-light-agrees" : "wg-cathedral-light-own"));
    }
}
