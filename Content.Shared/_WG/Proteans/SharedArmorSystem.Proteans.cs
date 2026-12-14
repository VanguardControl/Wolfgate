using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Proteans;
using Content.Shared._WG.Wolfmed.Armor;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Inventory;
using Robust.Shared.Random;

namespace Content.Shared.Armor;

/// <summary>
/// A Protean is no wound host, so without this every piece it wore armoured every hit and the pieces multiplied. Here
/// a Protean's armour works as a wound host's does: the types Wolfmed routes to a part (Blunt, Slash, Piercing, Heat,
/// Cold, Shock, Caustic) are armoured only by what covers the part hit, the aimed part or a weighted random one, and
/// the rest by everything worn. Shitmed relays a part's own damage to the body's armour without naming the part, so
/// that pass picks a weighted part too; it only changes the limb's integrity, not the Protean's damage.
/// </summary>
public abstract partial class SharedArmorSystem
{
    [Dependency] private SharedBodySystem _proteanBody = default!;
    [Dependency] private IRobustRandom _proteanRandom = default!;

    /// <summary>Wolfmed's defaults for the localized types and hit weights, so a Protean matches everyone else.</summary>
    private static readonly WoundHostComponent ProteanWoundDefaults = new();

    /// <summary>The hit the part below was picked for: every piece of armour sees the same event and the same part.</summary>
    private DamageModifyEvent? _proteanHit;

    private (BodyPartType Type, BodyPartSymmetry Symmetry) _proteanHitPart;

    /// <summary>Armours a Protean's hit as a wound host's; false for anyone else.</summary>
    private bool TryApplyProteanArmor(EntityUid uid, ArmorComponent component, InventoryRelayedEvent<DamageModifyEvent> args)
    {
        var wearer = Transform(uid).ParentUid;
        if (!HasComp<WGProteanComponent>(wearer))
            return false;

        var hit = args.Args;
        if (!ReferenceEquals(_proteanHit, hit))
        {
            _proteanHit = hit;
            _proteanHitPart = ProteanHitPart(wearer, hit.TargetPart);
        }

        var (type, symmetry) = _proteanHitPart;
        var localized = LocalizedModifiers(component, type, symmetry);
        var result = new DamageSpecifier();
        foreach (var (damageType, amount) in hit.Damage.DamageDict)
        {
            var modifiers = ProteanWoundDefaults.LocalizedDamageTypes.Contains(damageType) ? localized : component.Modifiers;
            var part = new DamageSpecifier { DamageDict = { [damageType] = amount } };
            if (modifiers != null)
                part = DamageSpecifier.ApplyModifierSet(part, DamageSpecifier.PenetrateArmor(modifiers, hit.ArmorPenetration));

            foreach (var (kept, value) in part.DamageDict)
            {
                result.DamageDict[kept] = value;
            }
        }

        hit.Damage = result;
        return true;
    }

    /// <summary>
    /// The modifiers this armour puts on a localized hit to the part, as <see cref="WolfmedPartArmorSystem"/> picks
    /// them: the first matching per-part entry, else its own modifiers if it covers the part, else none.
    /// </summary>
    private static DamageModifierSet? LocalizedModifiers(ArmorComponent component, BodyPartType type, BodyPartSymmetry symmetry)
    {
        foreach (var profile in component.PartModifiers)
        {
            if (profile.Parts.Count != 0 && !WolfmedPartArmorSystem.Includes(profile.Parts, type)
                || profile.Symmetry.Count != 0 && !profile.Symmetry.Contains(symmetry))
                continue;

            return profile.Modifiers;
        }

        return WolfmedPartArmorSystem.Covers(component, type, symmetry) ? component.Modifiers : null;
    }

    /// <summary>The aimed part when the hit names one, else one of the Protean's parts by Wolfmed's hit weights.</summary>
    private (BodyPartType, BodyPartSymmetry) ProteanHitPart(EntityUid protean, TargetBodyPart? target)
    {
        if (target is { } aimed && SharedTargetingSystem.IsSelectable(aimed))
            return _proteanBody.ConvertTargetBodyPart(aimed);

        var parts = new List<(BodyPartType, BodyPartSymmetry, float)>();
        var total = 0f;
        foreach (var (_, part) in _proteanBody.GetBodyChildren(protean))
        {
            var weight = ProteanWoundDefaults.TargetWeights.GetValueOrDefault(part.PartType, 1f);
            if (weight <= 0f)
                continue;

            parts.Add((part.PartType, part.Symmetry, weight));
            total += weight;
        }

        var roll = _proteanRandom.NextFloat() * total;
        foreach (var (type, symmetry, weight) in parts)
        {
            roll -= weight;
            if (roll < 0f)
                return (type, symmetry);
        }

        return (BodyPartType.Torso, BodyPartSymmetry.None);
    }
}
