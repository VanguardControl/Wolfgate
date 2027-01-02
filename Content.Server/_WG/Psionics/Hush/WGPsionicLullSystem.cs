using Content.Server._Shitmed.Medical.Surgery;
using Content.Server._WG.Shards;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._WG.Psionics;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.StatusEffect;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Psionics.Hush;

/// <summary>
/// Lull: somebody who has said yes sleeps deeply enough to be operated on. A surgeon's hands don't wake them. Being hurt
/// by anything else does, and so does wanting to.
/// </summary>
public sealed partial class WGPsionicLullSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SleepingSystem _sleeping = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private WGPsionicAskSystem _ask = default!;
    [Dependency] private WGPsionicsSystem _psionics = default!;

    private static readonly ProtoId<StatusEffectPrototype> Asleep = "ForcedSleep";

    /// <summary>What wakes them: blows, cuts and burns. Losing blood or breath on the table doesn't.</summary>
    private static readonly ProtoId<DamageGroupPrototype>[] Harm = { "Brute", "Burn" };

    /// <summary>Less harm than this at once is a bad dream.</summary>
    private const float WakeDamage = 3f;

    /// <summary>They stay this deep for at least this long after every step of an operation, however late it gets.</summary>
    private static readonly TimeSpan Operating = TimeSpan.FromSeconds(90);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPsionicLulledComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGPsionicLulledComponent, SurgeryDoAfterEvent>(OnSurgery, before: new[] { typeof(SurgerySystem) });
        SubscribeLocalEvent<WGPsionicLulledComponent, WakeActionEvent>(OnWakeAction, before: new[] { typeof(SleepingSystem) });
        SubscribeLocalEvent<WGPsionicLulledComponent, SleepStateChangedEvent>(OnSleepChanged);
        SubscribeLocalEvent<WGPsionicLulledComponent, WGShardBodyLoadedEvent>(OnLoaded);
    }

    /// <summary>Asks somebody whether they will sleep. What it cost comes back if they say no.</summary>
    public bool Ask(EntityUid psion, EntityUid target, TimeSpan time, int spent, out string? refusal)
    {
        refusal = null;
        if (psion == target || HasComp<SleepingComponent>(target) || !_ask.Ask(psion, target, "lull", yes => Answered(psion, target, time, spent, yes)))
        {
            refusal = Loc.GetString("wg-psionics-lull-cannot");
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-psionics-lull-asked", ("name", Identity.Name(target, EntityManager, psion))), psion, psion);
        return true;
    }

    private void Answered(EntityUid psion, EntityUid target, TimeSpan time, int spent, bool yes)
    {
        if (yes && Lull(target, time) || TerminatingOrDeleted(psion) || !TryComp<WGPsionComponent>(psion, out var comp))
            return;

        _psionics.SetHolds((psion, comp), comp.Holds + spent, comp.Debt);
        _popup.PopupEntity(Loc.GetString("wg-psionics-lull-no"), psion, psion);
    }

    /// <summary>Sends somebody to sleep. Once the time is up it is a sleep like any other. False if they can't.</summary>
    public bool Lull(EntityUid target, TimeSpan time)
    {
        if (!_status.TryAddStatusEffect<ForcedSleepingComponent>(target, Asleep, time, true) || !HasComp<SleepingComponent>(target))
            return false;

        EnsureComp<WGPsionicLulledComponent>(target);
        _popup.PopupEntity(Loc.GetString("wg-psionics-lull-felt"), target, target, PopupType.Medium);
        return true;
    }

    /// <summary>What a surgeon does lands in this same tick, right after this. While they work, the sleep doesn't lighten.</summary>
    private void OnSurgery(Entity<WGPsionicLulledComponent> ent, ref SurgeryDoAfterEvent args)
    {
        ent.Comp.Worked = _timing.CurTick;
        if (!_status.TryGetTime(ent, Asleep, out var time) || time.Value.Item2 - _timing.CurTime < Operating)
            _status.TryAddStatusEffect<ForcedSleepingComponent>(ent, Asleep, Operating, true);
    }

    private void OnDamaged(Entity<WGPsionicLulledComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.DamageDelta is not { } delta || ent.Comp.Worked == _timing.CurTick)
            return;

        var harm = FixedPoint2.Zero;
        foreach (var group in Harm)
        {
            if (delta.TryGetDamageInGroup(_proto.Index(group), out var amount))
                harm += amount;
        }

        if (harm < WakeDamage)
            return;

        _status.TryRemoveStatusEffect(ent, Asleep);
        _sleeping.TryWaking(ent.Owner, true);
        _popup.PopupEntity(Loc.GetString("wg-psionics-lull-hurt"), ent, ent, PopupType.MediumCaution);
    }

    /// <summary>They said yes, and may change their mind: nothing else holds them under.</summary>
    private void OnWakeAction(Entity<WGPsionicLulledComponent> ent, ref WakeActionEvent args)
    {
        _status.TryRemoveStatusEffect(ent, Asleep);
    }

    /// <summary>How long a sleep was forced isn't saved with the body, so it goes on as a sleep like any other.</summary>
    private void OnLoaded(Entity<WGPsionicLulledComponent> ent, ref WGShardBodyLoadedEvent args)
    {
        RemComp<ForcedSleepingComponent>(ent);
    }

    private void OnSleepChanged(Entity<WGPsionicLulledComponent> ent, ref SleepStateChangedEvent args)
    {
        if (!args.FellAsleep)
            RemCompDeferred<WGPsionicLulledComponent>(ent);
    }
}
