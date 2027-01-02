using System.Numerics;
using Content.Server._WG.Noise;
using Content.Server._WG.Lattice;
using Content.Server._WG.Psionics.Counters;
using Content.Server._WG.Psionics.Lab;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Destructible;
using Content.Server.Power.Components;
using Content.Server.Radiation.Components;
using Content.Server.Radiation.Systems;
using Content.Server.Shuttles.Components;
using Content.Server.Temperature.Components;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared._WG.Psionics.Perception;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.Atmos;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Perception;

/// <summary>Passive, local magnetic signature. No update loop or map-wide emitter list.</summary>
[RegisterComponent]
public sealed partial class WGMagneticSignatureComponent : Component
{
    [DataField]
    public float Radius = 4f;

    [DataField]
    public bool RequiresPower = true;
}

/// <summary>A public transmission, with no speaker, message or frequency.</summary>
[ByRefEvent]
public readonly record struct WGPublicRadioPulse(EntityUid Source);

/// <summary>Reads the room on the existing Look cadence. This system never produces audible noise.</summary>
public sealed partial class WGFieldPerceptionSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _air = default!;
    [Dependency] private DestructibleSystem _destruction = default!;
    [Dependency] private PainSystem _pain = default!;
    [Dependency] private WGEsperInterferenceSystem _interference = default!;
    [Dependency] private WGFieldSignatureSystem _signature = default!;
    [Dependency] private WGMeditationChamberSystem _chambers = default!;
    [Dependency] private WGNoiseSystem _noise = default!;
    [Dependency] private WGPsionicCountersSystem _counters = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const LookupFlags Fixtures = LookupFlags.Static | LookupFlags.Sundries;
    private readonly HashSet<EntityUid> _near = new();
    private readonly List<(EntityUid Target, WGFieldBand Bands, byte Strength, float Distance)> _candidates = new();
    private readonly List<WGFieldContact> _contacts = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPublicRadioPulse>(OnRadio);
        SubscribeLocalEvent<WGPsionComponent, WGFeltDriftEvent>(OnDrift);
    }

    private void OnDrift(Entity<WGPsionComponent> ent, ref WGFeltDriftEvent ev)
    {
        ev.Felt *= 1f - Shelter(ent.Owner);
    }

    private void OnRadio(ref WGPublicRadioPulse ev)
    {
        if (!_cfg.GetCVar(WGPsionicsCVars.Enabled))
            return;

        var query = EntityQueryEnumerator<WGPsionicLookingComponent, ActorComponent>();
        MapCoordinates? origin = null;
        while (query.MoveNext(out var uid, out var look, out _))
        {
            origin ??= _transform.GetMapCoordinates(ev.Source);
            var at = _transform.GetMapCoordinates(uid);
            if (origin.Value.MapId == at.MapId && Vector2.DistanceSquared(origin.Value.Position, at.Position) <= 36f)
            {
                look.RadioUntil = _timing.CurTime + TimeSpan.FromSeconds(1.5);
                look.RadioMap = Transform(uid).MapUid;
            }
        }
    }

    /// <summary>Only somebody strapped in under a closed, intact canopy can benefit.</summary>
    public float Shelter(EntityUid uid)
    {
        if (!_cfg.GetCVar(WGPsionicsCVars.Enabled) || !HasComp<WGPsionComponent>(uid))
            return 0f;

        return _chambers.SealedIn(uid) is { } chamber && Whole(chamber)
            ? Math.Clamp(chamber.Comp.DriftReduction, 0f, 1f)
            : 0f;
    }

    /// <summary>Whether a chamber's shell can shut out noise right now: powered, or built not to need it.</summary>
    public bool Silencing(Entity<WGMeditationChamberComponent> chamber)
    {
        return !chamber.Comp.SilenceNeedsPower
            || TryComp<ApcPowerReceiverComponent>(chamber, out var receiver) && receiver.Powered;
    }

    /// <summary>A sheltered occupant whose chamber is also silencing: ambient noise doesn't reach them.</summary>
    public bool Isolated(EntityUid uid)
    {
        return Shelter(uid) > 0 && _chambers.SealedIn(uid) is { } chamber && Silencing(chamber);
    }

    /// <summary>Whether a chamber's shell is sound enough to keep anything out.</summary>
    public bool Whole(EntityUid chamber)
    {
        return Condition(chamber) != WGFieldBand.Critical;
    }

    private WGFieldBand Condition(EntityUid uid)
    {
        if (!TryComp<DamageableComponent>(uid, out var damage) || damage.TotalDamage <= 0
            || !TryComp<DestructibleComponent>(uid, out var destructible))
            return WGFieldBand.None;

        var limit = _destruction.DestroyedAt(uid, destructible);
        return limit == FixedPoint2.MaxValue ? WGFieldBand.None :
            WGPerception.Condition(damage.TotalDamage.Float(), limit.Float());
    }

    /// <summary>A diagnostic cast reads a visible fixture that can break, or that has power to speak of.</summary>
    public bool Diagnose(EntityUid user, EntityUid target)
    {
        if (!Transform(target).Anchored || HasComp<MobStateComponent>(target)
            || !_examine.InRangeUnOccluded(user, target, WGPerception.Radius))
            return false;

        var supply = _signature.Supply(target, out var watts);
        var state = Loc.GetString(supply switch
        {
            WGFieldSupply.Live when watts > 0f => "wg-field-supply-on",
            WGFieldSupply.Live => "wg-field-supply-idle",
            WGFieldSupply.Dead => "wg-field-supply-off",
            _ => "wg-field-supply-unknown",
        }, ("strength", WGFieldSignature.Words(WGFieldSignature.Step(watts))), ("watts", Rough(watts)));

        if (Remaining(target) is { } remaining)
        {
            state = Loc.GetString("wg-field-diagnosis", ("remaining", MathF.Round(100 * remaining)), ("supply", state));
        }
        else if (supply == WGFieldSupply.None)
        {
            return false;
        }

        _popup.PopupEntity(state, target, user);
        return true;
    }

    /// <summary>How much of something is left before it breaks, or null if nothing says when it would.</summary>
    private float? Remaining(EntityUid uid)
    {
        if (!TryComp<DamageableComponent>(uid, out var damage) || !TryComp<DestructibleComponent>(uid, out var destructible))
            return null;

        var limit = _destruction.DestroyedAt(uid, destructible);
        if (limit <= 0 || limit == FixedPoint2.MaxValue)
            return null;

        return Math.Clamp(1f - damage.TotalDamage.Float() / limit.Float(), 0f, 1f);
    }

    /// <summary>Two figures are as close as a hand on the casing gets.</summary>
    private static float Rough(float watts)
    {
        if (watts <= 0f)
            return 0f;

        var unit = MathF.Pow(10f, MathF.Floor(MathF.Log10(watts)) - 1f);
        return MathF.Round(watts / unit) * unit;
    }

    /// <summary>One private sample per active Look pulse, independent of whether the panel is open.</summary>
    public WGFieldSample? Read(EntityUid uid, EntityUid map, MapCoordinates at, WGPsionicLookingComponent look)
    {
        if (!_cfg.GetCVar(WGPsionicsCVars.Enabled) || !HasComp<WGPsionComponent>(uid))
            return null;

        var sample = new WGFieldSample
        {
            Owner = GetNetEntity(uid),
            Map = GetNetEntity(map),
            Sheltered = Shelter(uid) > 0,
        };

        if (TryComp<RadiationReceiverComponent>(uid, out var rads))
            sample.Radiation = (int) GeigerSystem.RadsToLevel(rads.CurrentRadiation);
        if (TryComp<PainComponent>(uid, out var pain) && pain.SoftPainCap > 0)
            sample.Pain = Percent(_pain.GetPain((uid, pain)).Float() / pain.SoftPainCap.Float());

        if (_air.GetContainingMixture(uid) is { } gas)
        {
            sample.Pressure = (int) MathF.Round(gas.Pressure);
            if (gas.Pressure > 0f)
                sample.AirCelsius = (int) MathF.Round(gas.Temperature - Atmospherics.T0C);
        }

        if (sample.Sheltered)
            return Finish(uid, sample, look, map);

        sample.Airborne = Percent(_noise.LoudnessFor(uid));
        sample.Radio = look.RadioMap == map && look.RadioUntil > _timing.CurTime;
        Survey(uid, at, sample.Contacts);
        return Finish(uid, sample, look, map);
    }

    /// <summary>
    /// The interference where somebody or something is, 0 to 100, as the meter of an Esper looking from there would show it,
    /// without what their own pain adds.
    /// </summary>
    public int Interference(EntityUid uid)
    {
        if (Shelter(uid) > 0)
            return Floor(uid);

        int? radiation = TryComp<RadiationReceiverComponent>(uid, out var rads)
            ? (int) GeigerSystem.RadsToLevel(rads.CurrentRadiation)
            : null;
        var radio = TryComp<WGPsionicLookingComponent>(uid, out var look) && look.RadioMap == Transform(uid).MapUid
            && look.RadioUntil > _timing.CurTime;
        _contacts.Clear();
        Survey(uid, _transform.GetMapCoordinates(uid), _contacts);
        return Rating(uid, Percent(_noise.LoudnessFor(uid)), radiation, radio, _contacts);
    }

    /// <summary>The least the meter can show there: what a generator makes, or white noise anywhere on the hull.</summary>
    private int Floor(EntityUid uid)
    {
        var jammed = WGEsperInterference.Floor(_interference.At(uid, out _));
        return Transform(uid).GridUid is { } grid && _counters.WhiteNoiseOn(grid)
            ? Math.Max(jammed, WGPsionicCountersSystem.WhiteNoiseRating)
            : jammed;
    }

    private int Rating(EntityUid uid, int airborne, int? radiation, bool radio, List<WGFieldContact> contacts)
    {
        var bands = WGFieldBand.None;
        byte strength = 0;
        foreach (var contact in contacts)
        {
            bands |= contact.Bands;
            strength = Math.Max(strength, contact.Strength);
        }

        return Math.Max(Floor(uid), WGPerception.Background(airborne, radiation, radio, bands, strength));
    }

    /// <summary>The fixtures in sight of a place that show in the field, the ones that matter most first.</summary>
    private void Survey(EntityUid uid, MapCoordinates at, List<WGFieldContact> contacts)
    {
        _near.Clear();
        _candidates.Clear();
        _lookup.GetEntitiesInRange(at.MapId, at.Position, WGPerception.Radius, _near, Fixtures);
        foreach (var other in _near)
        {
            if (other == uid || !Transform(other).Anchored || HasComp<MobStateComponent>(other))
                continue;
            var pos = _transform.GetMapCoordinates(other);
            var distance = Vector2.DistanceSquared(at.Position, pos.Position);
            if (pos.MapId != at.MapId || distance > WGPerception.Radius * WGPerception.Radius)
                continue;

            var bands = Condition(other);
            var strength = _signature.Strength(other);
            var live = strength > 0;
            if (live)
                bands |= WGFieldBand.Power;
            if (TryComp<TemperatureComponent>(other, out var temp) && temp.CurrentTemperature >= Atmospherics.T0C + 50f
                || TryComp<WGTestReservoirComponent>(other, out var cell) && cell.Joules >= 50_000)
                bands |= WGFieldBand.Heat;
            if (TryComp<WGMagneticSignatureComponent>(other, out var coil) && (live || !coil.RequiresPower)
                && coil.Radius > 0 && distance <= coil.Radius * coil.Radius)
                bands |= WGFieldBand.Magnetic;
            if (TryComp<ThrusterComponent>(other, out var thruster) && thruster.IsOn && thruster.Firing
                && Transform(other).GridUid is { } grid && grid == Transform(uid).GridUid)
                bands |= WGFieldBand.Vibration;

            if (bands != WGFieldBand.None)
                _candidates.Add((other, bands, strength, distance));
        }

        _candidates.Sort(static (a, b) =>
        {
            // In a crowded engine room the reactor has to come before the sixteen nearest lamps.
            var order = (b.Bands & WGFieldBand.Critical).CompareTo(a.Bands & WGFieldBand.Critical);
            if (order == 0)
                order = (b.Bands & WGFieldBand.Magnetic).CompareTo(a.Bands & WGFieldBand.Magnetic);
            if (order == 0)
                order = b.Strength.CompareTo(a.Strength);
            return order != 0 ? order : a.Distance.CompareTo(b.Distance);
        });
        foreach (var (target, bands, strength, _) in _candidates)
        {
            if (!_examine.InRangeUnOccluded(uid, target, WGPerception.Radius))
                continue;

            contacts.Add(new WGFieldContact(GetNetEntity(target), bands, strength));
            if (contacts.Count >= WGPerception.ContactLimit)
                break;
        }
    }

    private WGFieldSample Finish(EntityUid uid, WGFieldSample sample, WGPsionicLookingComponent look, EntityUid map)
    {
        sample.Background = Rating(uid, sample.Airborne, sample.Radiation, sample.Radio, sample.Contacts);
        sample.Interference = WGPerception.Personal(sample.Background, sample.Pain);
        look.Background = sample.Background;
        look.SampleMap = map;
        look.SampleUntil = _timing.CurTime + TimeSpan.FromSeconds(1.25);
        return sample;
    }

    private static int Percent(float value) => (int) MathF.Round(Math.Clamp(value, 0f, 1f) * 100);
}

/// <summary>Uses the same gate, cost and validation as every other power.</summary>
public sealed partial class WGPsionicResonance : WGPsionicEffect
{
    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is { } target
            && (args.EntMan.System<WGSuperpositionCradleSystem>().Observe(args.User, target)
                || args.EntMan.System<WGEsperLabCatSystem>().Observe(args.User, target)
                || args.EntMan.System<WGFieldPerceptionSystem>().Diagnose(args.User, target)))
            return true;

        args.Refusal = Loc.GetString("wg-field-no-reading");
        return false;
    }
}
