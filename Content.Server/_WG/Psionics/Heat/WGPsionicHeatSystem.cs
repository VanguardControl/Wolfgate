using System.Linq;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Psionics.Perception;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Administration.Logs;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Heat;
using Content.Shared._WG.Psionics.Undertow;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Database;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Power.Generator;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Heat;

/// <summary>
/// Thermal Exchange past the bench: takes heat out of one thing, keeps it in the air for a few seconds and puts it into
/// another. Bodies, gas and chemicals have heat of their own in the game. A running machine gives off what passes through
/// it, and anything else shares the heat of the air around it.
/// </summary>
public sealed partial class WGPsionicHeatSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _air = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private WGFieldSignatureSystem _signature = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;

    public static readonly ProtoId<WGPsionicPowerPrototype> Power = WGPsionics.Exchange;

    /// <summary>Less than this isn't worth a Hold.</summary>
    private const float Least = 500f;

    /// <summary>How many seconds of what passes through a machine it holds as heat.</summary>
    private const float MachineSeconds = 5f;

    // Nothing is drawn colder or pushed hotter than this, in kelvin.
    private const float ColdestBody = 240f;
    private const float HottestBody = 420f;
    private const float ColdestMatter = 200f;
    private const float HottestLiquid = 1000f;
    private const float HottestAir = 1500f;
    private const float HottestTank = 5000f;

    private enum Store : byte
    {
        None,
        Cell,
        Tank,
        Body,
        Liquid,
        Machine,
        Air,
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicCastAttemptEvent>(OnCastAttempt);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<WGPsionicCarriedHeatComponent>();
        while (query.MoveNext(out var uid, out var carried))
        {
            if (_timing.CurTime >= carried.Until || _bodies.CannotAct(uid) || HasComp<WGPsionicSunkComponent>(uid))
                Keep((uid, carried));
        }
    }

    /// <summary>The Hold was spent on taking it. Putting it somewhere is free.</summary>
    private void OnCastAttempt(ref WGPsionicCastAttemptEvent args)
    {
        if (args.Power.ID == Power && HasComp<WGPsionicCarriedHeatComponent>(args.Psion))
            args.Price = 0;
    }

    /// <summary>Takes up to this many joules out of something. False, with why, if there was nothing to take.</summary>
    public bool Take(EntityUid psion, EntityUid source, int most, float seconds, out string? refusal)
    {
        refusal = null;
        var kind = StoreOf(source, true);
        var taken = Move(source, kind, -most);
        if (taken > -Least)
        {
            refusal = Loc.GetString("wg-psionics-heat-none");
            return false;
        }

        var carried = EnsureComp<WGPsionicCarriedHeatComponent>(psion);
        carried.Joules = (int) -taken;
        carried.Until = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        Dirty(psion, carried);

        Flow(source, psion, carried.Joules);
        _popup.PopupEntity(Loc.GetString(kind == Store.Air ? "wg-psionics-heat-taken-air" : "wg-psionics-heat-taken",
            ("kj", Kilo(carried.Joules))), psion, psion);
        if (kind == Store.Body)
            _popup.PopupEntity(Loc.GetString("wg-psionics-heat-felt-cold"), source, source, PopupType.MediumCaution);

        Record(psion, source, kind, -carried.Joules);
        return true;
    }

    /// <summary>Puts what the psion carries into something. What it won't take stays with them.</summary>
    public bool Put(Entity<WGPsionicCarriedHeatComponent> psion, EntityUid target, out string? refusal)
    {
        refusal = null;
        var kind = StoreOf(target, false);
        var given = (int) Move(target, kind, psion.Comp.Joules);
        if (given <= 0)
        {
            refusal = Loc.GetString("wg-psionics-heat-full");
            return false;
        }

        var left = psion.Comp.Joules - given;
        Flow(psion, target, given);
        Record(psion, target, kind, given);
        if (left >= Least)
        {
            psion.Comp.Joules = left;
            Dirty(psion);
            _popup.PopupEntity(Loc.GetString("wg-psionics-heat-partly", ("kj", Kilo(given)), ("left", Kilo(left))), psion, psion);
        }
        else
        {
            RemComp<WGPsionicCarriedHeatComponent>(psion);
            _popup.PopupEntity(Loc.GetString(kind == Store.Air ? "wg-psionics-heat-air" : "wg-psionics-heat-put", ("kj", Kilo(given))),
                psion, psion);
        }

        if (kind == Store.Body)
            _popup.PopupEntity(Loc.GetString("wg-psionics-heat-felt-hot"), target, target, PopupType.MediumCaution);

        return true;
    }

    /// <summary>Whether something is alive, which takes a deeper Esper than a thing does.</summary>
    public bool Alive(EntityUid uid)
    {
        return HasComp<MobStateComponent>(uid) && !_mobs.IsDead(uid);
    }

    /// <summary>Kept too long, or let go of: it goes into whoever was carrying it.</summary>
    private void Keep(Entity<WGPsionicCarriedHeatComponent> ent)
    {
        var joules = ent.Comp.Joules;
        RemComp<WGPsionicCarriedHeatComponent>(ent);
        Move(ent, StoreOf(ent, false), joules);
        _popup.PopupEntity(Loc.GetString("wg-psionics-heat-kept"), ent, ent, PopupType.MediumCaution);
    }

    private Store StoreOf(EntityUid uid, bool taking)
    {
        if (HasComp<WGTestReservoirComponent>(uid))
            return Store.Cell;
        if (GasOf(uid) is { TotalMoles: > 0f })
            return Store.Tank;
        if (HasComp<TemperatureComponent>(uid))
            return Store.Body;
        // A running machine is hotter than the fuel in it. It has nowhere to put more, so that goes to the air.
        if (Watts(uid) * MachineSeconds >= Least)
            return taking ? Store.Machine : Store.Air;

        return LiquidOf(uid) != null ? Store.Liquid : Store.Air;
    }

    /// <summary>Moves heat into something, or out of it if negative, and says how much went.</summary>
    private float Move(EntityUid uid, Store kind, float joules)
    {
        switch (kind)
        {
            case Store.Cell:
                var cell = Comp<WGTestReservoirComponent>(uid);
                var stored = Math.Clamp(cell.Joules + (int) joules, 0, 100_000);
                var moved = stored - cell.Joules;
                cell.Joules = stored;
                return moved;

            case Store.Tank:
                return Move(GasOf(uid), joules, HottestTank);

            case Store.Air:
                return Move(_air.GetContainingMixture(uid, false, true), joules, HottestAir);

            case Store.Body:
                var body = Comp<TemperatureComponent>(uid);
                var capacity = _temperature.GetHeatCapacity(uid, body);
                var before = body.CurrentTemperature;
                // Insulation keeps some of it out, and that much isn't taken either.
                _temperature.ChangeHeat(uid, Limit(joules, capacity, before, ColdestBody, HottestBody), temperature: body);
                return joules > 0f
                    ? Limit(joules, capacity, before, ColdestBody, HottestBody)
                    : (body.CurrentTemperature - before) * capacity;

            case Store.Liquid:
                if (LiquidOf(uid) is not { } liquid)
                    return 0f;

                var solution = liquid.Comp.Solution;
                var warmth = Limit(joules, solution.GetHeatCapacity(_proto), solution.Temperature, ColdestMatter, HottestLiquid);
                _solutions.AddThermalEnergy(liquid, warmth);
                return warmth;

            case Store.Machine:
                return joules < 0f ? -Drain(uid, -joules) : 0f;

            default:
                return 0f;
        }
    }

    private float Move(GasMixture? gas, float joules, float hottest)
    {
        if (gas == null || gas.Immutable || gas.TotalMoles <= 0f)
            return 0f;

        var capacity = _air.GetHeatCapacity(gas, false);
        var moved = Limit(joules, capacity, gas.Temperature, ColdestMatter, hottest);
        gas.Temperature += moved / capacity;
        return moved;
    }

    /// <summary>What passes through a machine that is running. A generator burns its fuel whether anything draws on it or not.</summary>
    private float Watts(EntityUid uid)
    {
        if (TryComp<FuelGeneratorComponent>(uid, out var generator) && generator.On)
            return generator.TargetPower;

        return _signature.Supply(uid, out var watts) == WGFieldSupply.Live ? watts : 0f;
    }

    /// <summary>What a machine has given off in the last few seconds, less what an Esper already took.</summary>
    private float Drain(EntityUid uid, float joules)
    {
        var watts = Watts(uid);
        if (watts <= 0f)
            return 0f;

        var now = _timing.CurTime;
        var warm = MachineSeconds;
        if (TryComp<WGPsionicCooledComponent>(uid, out var cooled))
            warm = Math.Clamp((float) (now - cooled.Since).TotalSeconds, 0f, MachineSeconds);

        var moved = Math.Min(joules, watts * warm);
        if (moved < Least)
            return 0f;

        EnsureComp<WGPsionicCooledComponent>(uid).Since = now - TimeSpan.FromSeconds(warm - moved / watts);
        return moved;
    }

    /// <summary>As much of this heat as leaves something between two temperatures. Something already past one doesn't move back.</summary>
    public static float Limit(float joules, float capacity, float kelvin, float coldest, float hottest)
    {
        if (!(capacity > 0f) || !float.IsFinite(capacity))
            return 0f;

        return joules > 0f
            ? Math.Min(joules, Math.Max(0f, hottest - kelvin) * capacity)
            : Math.Max(joules, Math.Min(0f, coldest - kelvin) * capacity);
    }

    private GasMixture? GasOf(EntityUid uid)
    {
        return CompOrNull<GasTankComponent>(uid)?.Air ?? CompOrNull<GasCanisterComponent>(uid)?.Air;
    }

    /// <summary>The largest amount of anything in a container.</summary>
    private Entity<SolutionComponent>? LiquidOf(EntityUid uid)
    {
        if (!TryComp<SolutionContainerManagerComponent>(uid, out var manager))
            return null;

        var most = _solutions.EnumerateSolutions((uid, manager)).Select(s => s.Solution).MaxBy(s => s.Comp.Solution.Volume);
        return most.Comp?.Solution.Volume > 0 ? most : null;
    }

    private void Flow(EntityUid from, EntityUid to, int joules)
    {
        var at = Transform(from).Coordinates;
        RaiseNetworkEvent(new WGPsionicHeatFlowEvent(GetNetCoordinates(at), GetNetCoordinates(Transform(to).Coordinates), joules),
            Filter.Pvs(at, entityMan: EntityManager));
    }

    private void Record(EntityUid psion, EntityUid target, Store kind, int joules)
    {
        // Enough of it makes a tank burst.
        var impact = kind switch
        {
            Store.Tank when joules > 0 => LogImpact.High,
            Store.Body => LogImpact.Medium,
            _ => LogImpact.Low,
        };
        _adminLog.Add(LogType.WGPsionics, impact, $"{ToPrettyString(psion):player} moved {joules} J of heat into {ToPrettyString(target):target}");
    }

    private static string Kilo(int joules) => (joules / 1000f).ToString("0.#");
}

/// <summary>A running machine an Esper took the heat out of. It warms up again as it runs.</summary>
[RegisterComponent]
public sealed partial class WGPsionicCooledComponent : Component
{
    /// <summary>Since when its heat has been building up.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan Since;
}

/// <summary>
/// Thermal Exchange. With a heat cell in hand and a bench in front of them, any Esper moves heat from one to the other. A
/// deeper one takes heat from whatever they aim at, and puts it into the next thing they aim at.
/// </summary>
public sealed partial class WGPsionicExchange : WGPsionicEffect
{
    /// <summary>The most they can take at once, in joules, by power level from the first. Zero is the bench only.</summary>
    [DataField(required: true)]
    public List<int> Joules = new();

    /// <summary>The power level that can do it to somebody living.</summary>
    [DataField]
    public int LivingRank = 4;

    /// <summary>How long it can be kept before it goes into the Esper.</summary>
    [DataField]
    public float Seconds = 10f;

    public override bool Cast(WGPsionicCastArgs args)
    {
        if (args.Target is not { } target)
            return false;

        var bench = args.EntMan.System<WGEsperBenchSystem>();
        var heat = args.EntMan.System<WGPsionicHeatSystem>();
        var carrying = args.EntMan.TryGetComponent(args.User, out WGPsionicCarriedHeatComponent? carried);
        var rank = args.Psion.Rank;
        var most = rank > 0 && Joules.Count > 0 ? Joules[Math.Min(rank, Joules.Count) - 1] : 0;
        if (!carrying && (most <= 0 || bench.AtBench(args.User, target)))
        {
            if (bench.Exchange(args.User, target))
                return true;

            args.Refusal = Loc.GetString("wg-field-transfer-failed");
            return false;
        }

        if (!bench.Available(args.User, target))
            return false;

        if (rank < LivingRank && target != args.User && heat.Alive(target))
        {
            args.Refusal = Loc.GetString("wg-psionics-heat-living");
            return false;
        }

        var done = carrying
            ? heat.Put((args.User, carried!), target, out var refusal)
            : heat.Take(args.User, target, most, Seconds, out refusal);
        args.Refusal = refusal;
        return done;
    }
}
