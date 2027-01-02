using System.Linq;
using Content.Server._WG.Psionics.Hooks;
using Content.Server._WG.Wolfmed.Body;
using Content.Server._WG.Wolfmed.Medical;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._Onyx.Body.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.MeridianTraits.Hemophage;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Mend;

/// <summary>
/// Quicken: a body mends all over for a while, at a rate of its own, however slowly it would by itself or not at all. It
/// gets blood back, clears poison, mends its organs and closes its wounds a little, and it gets hungry and thirsty doing it.
/// </summary>
public sealed partial class WGPsionicQuickenSystem : EntitySystem
{
    [Dependency] private BloodstreamSystem _blood = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private OrganHealthSystem _organs = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private WGPsionicBodyHooks _bodies = default!;
    [Dependency] private WolfmedOrganRecoverySystem _recovery = default!;
    [Dependency] private WolfmedReagentWoundMendSystem _mend = default!;

    private const float StepSeconds = 2f;
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(StepSeconds);

    private static readonly ProtoId<DamageTypePrototype> Poison = "Poison";

    /// <summary>What it closes: cuts, bruises and burns.</summary>
    private static readonly string[] Small = { "Blunt", "Slash", "Piercing", "Heat", "Cold", "Shock", "Caustic" };

    private static readonly HashSet<TreatmentCapability> Flesh = new() { TreatmentCapability.Biological };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicQuickenedComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>Starts a living body mending, or starts its time again. False if it is dead.</summary>
    public bool Quicken(EntityUid target, TimeSpan time, WGPsionicQuickenRates rates)
    {
        if (_bodies.IsDead(target))
            return false;

        var quickened = EnsureComp<WGPsionicQuickenedComponent>(target);
        quickened.Until = _timing.CurTime + time;
        quickened.Next = _timing.CurTime + Step;
        quickened.Rates = rates;
        _popup.PopupEntity(Loc.GetString("wg-psionics-quicken-felt"), target, target, PopupType.Medium);
        return true;
    }

    private void OnExamined(Entity<WGPsionicQuickenedComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-psionics-quicken-examine", ("who", ent.Owner)));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGPsionicQuickenedComponent>();
        while (query.MoveNext(out var uid, out var quickened))
        {
            if (now < quickened.Next)
                continue;

            quickened.Next += Step;
            var dead = _bodies.IsDead(uid);
            if (now < quickened.Until && !dead && Pay(uid, quickened.Rates.Appetite * StepSeconds))
            {
                Hurry((uid, quickened));
                continue;
            }

            RemCompDeferred<WGPsionicQuickenedComponent>(uid);
            if (!dead)
                _popup.PopupEntity(Loc.GetString("wg-psionics-quicken-gone"), uid, uid);
        }
    }

    /// <summary>Takes a step's food and water. A starving or parched body has none to give, and that ends it.</summary>
    private bool Pay(EntityUid uid, float amount)
    {
        if (TryComp<HungerComponent>(uid, out var hunger))
        {
            if (_hunger.IsHungerBelowState(uid, HungerThreshold.Peckish, comp: hunger))
                return false;

            _hunger.ModifyHunger(uid, -amount, hunger);
        }

        if (!TryComp<ThirstComponent>(uid, out var thirst))
            return true;

        if (thirst.CurrentThirstThreshold <= ThirstThreshold.Parched)
            return false;

        _thirst.ModifyThirst(uid, thirst, -amount);
        return true;
    }

    /// <summary>One step of mending, the same for any body.</summary>
    private void Hurry(Entity<WGPsionicQuickenedComponent> ent)
    {
        var rates = ent.Comp.Rates;

        // A hemophage only ever has somebody else's blood.
        if (TryComp<BloodstreamComponent>(ent, out var blood) && !HasComp<WGHemophageComponent>(ent))
            _blood.TryModifyBloodLevel(ent, FixedPoint2.New(rates.Blood * StepSeconds), blood);

        var organs = FixedPoint2.New(rates.Organs * StepSeconds);
        foreach (var organ in _recovery.GetMendable(ent, Math.Clamp(_cfg.GetCVar(WolfmedCVars.OrganRecoveryAbove), 0f, 1f)))
        {
            _organs.ChangeHealth(organ, organs);
        }

        if (!TryComp<DamageableComponent>(ent, out var damageable))
            return;

        var heal = new DamageSpecifier();
        Take(heal, damageable, Poison, FixedPoint2.New(rates.Poison * StepSeconds));

        // Not everything alive has wounds to close. What it has instead comes off its hurts, the worst first.
        var closes = FixedPoint2.New(rates.Wounds * StepSeconds);
        if (HasComp<WoundHostComponent>(ent))
            _mend.Mend(ent, Small, closes, Flesh);
        else
        {
            foreach (var type in Small.OrderByDescending(type => damageable.Damage.DamageDict.GetValueOrDefault(type)))
            {
                closes -= Take(heal, damageable, type, closes);
            }
        }

        if (!heal.Empty)
            _damage.TryChangeDamage(ent, heal, ignoreResistances: true, interruptsDoAfters: false);
    }

    /// <summary>Puts up to this much healing of one type into a specifier, and says how much there was to heal.</summary>
    private static FixedPoint2 Take(DamageSpecifier heal, DamageableComponent damageable, string type, FixedPoint2 most)
    {
        var amount = FixedPoint2.Min(most, damageable.Damage.DamageDict.GetValueOrDefault(type));
        if (amount <= FixedPoint2.Zero)
            return FixedPoint2.Zero;

        heal.DamageDict[type] = -amount;
        return amount;
    }
}
