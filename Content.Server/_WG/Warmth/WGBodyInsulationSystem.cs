using Content.Server.Temperature.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Temperature;

namespace Content.Server._WG.Warmth;

/// <summary>
/// Applies a body's own <see cref="TemperatureProtectionComponent"/>, such as vulpkanin fur, which upstream only reads
/// from worn clothing (#1114).
/// </summary>
public sealed class WGBodyInsulationSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TemperatureProtectionComponent, ModifyChangedTemperatureEvent>(OnModifyTemperature);
    }

    private void OnModifyTemperature(Entity<TemperatureProtectionComponent> ent, ref ModifyChangedTemperatureEvent args)
    {
        // Clothing lying about keeps its protection for whoever wears it, not for itself.
        if (!HasComp<MobStateComponent>(ent))
            return;

        var coefficient = args.TemperatureDelta < 0
            ? ent.Comp.CoolingCoefficient
            : ent.Comp.HeatingCoefficient;

        var ev = new GetTemperatureProtectionEvent(coefficient);
        RaiseLocalEvent(ent, ref ev);

        args.TemperatureDelta *= ev.Coefficient;
    }
}
