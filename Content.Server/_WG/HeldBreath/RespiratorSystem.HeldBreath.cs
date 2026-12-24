using Content.Server._WG.HeldBreath;
using Content.Server.Body.Components;
using Content.Server.EntityEffects.EffectConditions;
using Content.Server.EntityEffects.Effects;
using Content.Shared.Atmos;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;

namespace Content.Server.Body.Systems;

public sealed partial class RespiratorSystem
{
    [Dependency] private WGHeldBreathSystem _wgHeldBreath = default!;

    /// <summary>Whether a held breath covers this cycle. Where the body breathes from what it holds, it counts as a good breath.</summary>
    private bool WgHeldAir(EntityUid uid, RespiratorComponent respirator)
    {
        if (!TryComp<WGHeldBreathComponent>(uid, out var breath) || !_wgHeldBreath.IsHolding(uid))
            return false;

        if (!breath.Breathes)
            return true;

        respirator.Saturation = respirator.MaxSaturation;
        StopSuffocation((uid, respirator));
        respirator.SuffocationCycles = 0;
        return true;
    }

    /// <summary>
    /// Whether one breath of this gas feeds the body and does it no harm. Unlike <see cref="CanMetabolizeGas"/> it lets
    /// pass what is too little to hurt, such as the carbon dioxide everyone breathes out.
    /// </summary>
    public bool WgIsGoodBreath(Entity<RespiratorComponent?> ent, GasMixture gas)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        var organs = _bodySystem.GetBodyOrganEntityComps<LungComponent>((ent, null));
        if (organs.Count == 0)
            return false;

        // One lung's share of a breath, as CanMetabolizeGas takes it.
        var share = 1f / organs.Count;
        gas = new GasMixture(gas);
        gas.Multiply(MathF.Min(share * gas.Volume / Atmospherics.BreathVolume, share));
        var solution = _lungSystem.GasToReagent(gas);

        var saturation = 0f;
        foreach (var organ in organs)
        {
            if (!TryComp<MetabolizerComponent>(organ.Owner, out var metabolizer) || metabolizer.MetabolismGroups == null)
                continue;

            foreach (var (id, quantity) in solution.Contents)
            {
                if (_protoMan.Index<ReagentPrototype>(id.Prototype).Metabolisms is not { } metabolisms
                    || !metabolisms.TryGetValue(GasId, out var entry))
                    continue;

                foreach (var effect in entry.Effects)
                {
                    if (!WgActsAt(effect, organ.Owner, quantity))
                        continue;

                    if (effect is HealthChange health && health.Damage.AnyPositive())
                        return false;

                    if (effect is Oxygenate oxygen)
                        saturation += oxygen.Factor * quantity.Float();
                }
            }
        }

        return saturation > ent.Comp.UpdateInterval.TotalSeconds;
    }

    /// <summary>Whether an effect works on this lung at this amount of its own reagent.</summary>
    private bool WgActsAt(EntityEffect effect, EntityUid lung, FixedPoint2 quantity)
    {
        if (effect.Conditions == null)
            return true;

        foreach (var condition in effect.Conditions)
        {
            if (condition is OrganType organ && !organ.Condition(lung, EntityManager))
                return false;

            if (condition is ReagentThreshold { Reagent: null } threshold && (quantity < threshold.Min || quantity > threshold.Max))
                return false;
        }

        return true;
    }
}
