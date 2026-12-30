using Content.Server._WG.WolfChem.DrowsyNaps;
using Content.Shared.Bed.Sleep;
using Content.Shared.StatusEffect;

namespace Content.Server.Drowsiness;

public sealed partial class DrowsinessSystem
{
    [Dependency] private SleepingSystem _sleeping = default!;

    private void InitializeNaps()
    {
        SubscribeLocalEvent<WGDrowsyNapComponent, StatusEffectAddedEvent>(OnNapTakenOver);
    }

    /// <summary>One drowsy nap. A body it put to sleep wakes by itself when the nap ends.</summary>
    private void Nap(EntityUid uid, TimeSpan duration)
    {
        // Somebody already asleep when this starts stays asleep after it.
        var ours = HasComp<WGDrowsyNapComponent>(uid) || !HasComp<SleepingComponent>(uid);
        if (_statusEffects.TryAddStatusEffect<ForcedSleepingComponent>(uid, SleepKey, duration, false) && ours)
            EnsureComp<WGDrowsyNapComponent>(uid);
    }

    // Anything else forcing sleep, as anaesthetic and N2O do, takes the nap over, and theirs ends as it always has.
    private void OnNapTakenOver(EntityUid uid, WGDrowsyNapComponent component, StatusEffectAddedEvent args)
    {
        if (args.Key == SleepKey.Id)
            RemComp<WGDrowsyNapComponent>(uid);
    }

    private void EndNaps()
    {
        var query = EntityQueryEnumerator<WGDrowsyNapComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (HasComp<ForcedSleepingComponent>(uid))
                continue;

            RemCompDeferred<WGDrowsyNapComponent>(uid);
            _sleeping.TryWaking(uid);
        }
    }
}
