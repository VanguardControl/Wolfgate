using System.Linq;
using Content.Shared._WG.Proteans;
using Content.Shared.Materials;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Proteans;

/// <summary>What materials are worth to a Protean, whatever they are part of, and what each tastes of the first time.</summary>
public sealed partial class WGNanomassSystem
{
    /// <summary>Mass a whole item, or a whole stack of it, would give.</summary>
    public float MassOf(Entity<WGNanomassComponent> ent, EntityUid item)
    {
        return YieldPerItem(ent, item, out _) * _stacks.GetCount(item);
    }

    /// <summary>Mass this many units of each material would give.</summary>
    public float MassOf(Entity<WGNanomassComponent> ent, IReadOnlyDictionary<ProtoId<MaterialPrototype>, int> materials)
    {
        if (!_proto.TryIndex(ent.Comp.Diet, out var diet))
            return 0f;

        return materials.Sum(pair => diet.Materials.TryGetValue(pair.Key, out var entry) ? entry.Mass * pair.Value : 0f);
    }

    /// <summary>Room left in the Protean, or 0 without a seed.</summary>
    public float Room(EntityUid protean)
    {
        return GetSeed(protean) is { } seed ? MathF.Max(0f, seed.Comp.MaxCharge - seed.Comp.CurrentCharge) : 0f;
    }

    /// <summary>
    /// Empties the seed without the Protean running thin over it: for folding down, which puts the mass back with
    /// <see cref="SetMass"/> in the same breath.
    /// </summary>
    public void Drain(EntityUid protean)
    {
        if (GetSeed(protean) is { } seed)
            _battery.SetCharge(seed, 0f, seed.Comp);
    }

    /// <summary>Takes in part of something made of these materials: the mass, the traces they leave and the sound of it.</summary>
    public void TakeIn(Entity<WGNanomassComponent> ent, float mass, IEnumerable<ProtoId<MaterialPrototype>> materials)
    {
        if (GetSeed(ent) is not { } seed)
            return;

        _battery.SetCharge(seed, seed.Comp.CurrentCharge + mass, seed.Comp);
        if (_proto.TryIndex(ent.Comp.Diet, out var diet))
        {
            foreach (var material in materials)
            {
                if (diet.Materials.TryGetValue(material, out var entry) && entry.Trace is { } trace)
                    _status.TrySetStatusEffectDuration(ent, trace, diet.TraceDuration);
            }
        }

        Refresh(ent);
        var fed = new WGProteanFedEvent(null, mass);
        RaiseLocalEvent(ent, ref fed);
    }

    /// <summary>What the first new material here tastes of, or null when it has tasted them all this round or is in its seed.</summary>
    public string? Taste(EntityUid protean, IEnumerable<string> materials)
    {
        if (HasComp<WGProteanDormantComponent>(protean)
            || !TryComp(protean, out WGProteanWorkComponent? work)
            || !_proto.TryIndex(work.Appetite, out var appetite))
            return null;

        foreach (var material in materials)
        {
            if (appetite.Tastes.TryGetValue(material, out var taste) && work.Tasted.Add(material))
                return Loc.GetString(taste);
        }

        return null;
    }

    /// <inheritdoc cref="Taste(EntityUid,IEnumerable{string})"/>
    private string? Taste(EntityUid protean, EntityUid item)
    {
        return TryComp(item, out PhysicalCompositionComponent? composition) ? Taste(protean, composition.MaterialComposition.Keys) : null;
    }
}
