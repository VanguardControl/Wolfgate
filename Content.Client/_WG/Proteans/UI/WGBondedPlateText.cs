using System.Linq;
using Content.Shared.Stunnable;
using Content.Shared._WG.ArmorSpecialization;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Modsuits.Components;
using Content.Shared.Armor;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Explosion.Components;
using Content.Shared.Localizations;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.Proteans.UI;

/// <summary>
/// One line on what a plate does, read off its prototypes: what its chestplate stops, the wounds it wards off, the room
/// for modules, what is built in, and whether it leaks.
/// </summary>
public static class WGBondedPlateText
{
    private const string ChestSlot = "outerClothing";

    public static string Describe(ModPatternPrototype pattern, IPrototypeManager proto, IComponentFactory factory)
    {
        var lines = new List<string>();
        if (!pattern.Airtight)
            lines.Add(Loc.GetString("wg-bonded-suit-plate-leaks"));

        if (pattern.Parts.TryGetValue(ChestSlot, out var chestId) && proto.TryIndex<EntityPrototype>(chestId, out var chest))
        {
            var stops = Stops(chest, proto, factory);
            if (stops.Count > 0)
                lines.Add(Loc.GetString("wg-bonded-suit-plate-stops", ("protection", ContentLocalizationManager.FormatList(stops))));

            var wards = Wards(chest, factory).Select(Label).ToList();
            if (wards.Count > 0)
                lines.Add(Loc.GetString("wg-bonded-suit-plate-wards", ("wards", string.Join(", ", wards))));
        }

        var modules = pattern.InbuiltModules.AsEnumerable();
        if (proto.TryIndex(pattern.Theme, out var theme))
        {
            lines.Add(Loc.GetString("wg-bonded-suit-plate-room", ("room", theme.ComplexityMax)));
            modules = theme.InbuiltModules.Concat(modules);
        }

        var names = modules.Select(id => proto.TryIndex<EntityPrototype>(id, out var module) ? ModuleName(module) : id.Id).ToList();
        if (names.Count > 0)
            lines.Add(Loc.GetString("wg-bonded-suit-plate-builtin", ("modules", string.Join(", ", names))));

        return string.Join(" ", lines);
    }

    /// <summary>The shares of damage, blasts and stamina damage a chestplate stops.</summary>
    private static List<string> Stops(EntityPrototype chest, IPrototypeManager proto, IComponentFactory factory)
    {
        var stops = new List<string>();
        if (chest.TryComp<ArmorComponent>(out var armor, factory))
        {
            var types = armor.Modifiers.Coefficients.Where(c => Percent(c.Value) > 0).ToList();
            if (types.Count > 0)
            {
                var low = types.Min(c => Percent(c.Value));
                var high = types.Max(c => Percent(c.Value));
                var names = types.Select(c => TypeName(c.Key, proto)).OrderBy(name => name).ToList();
                stops.Add(Loc.GetString("wg-bonded-suit-plate-damage",
                    ("percent", low == high ? high.ToString() : Loc.GetString("wg-bonded-suit-plate-range", ("low", low), ("high", high))),
                    ("types", ContentLocalizationManager.FormatList(names))));
            }
        }

        if (chest.TryComp<ExplosionResistanceComponent>(out var blast, factory) && Percent(blast.DamageCoefficient) is > 0 and var blasts)
            stops.Add(Loc.GetString("wg-bonded-suit-plate-blasts", ("percent", blasts)));

        if (Stamina(chest, factory) is { } stamina && Percent(stamina.Coefficient) is > 0 and var tired)
            stops.Add(Loc.GetString("wg-bonded-suit-plate-stamina", ("percent", tired)));

        return stops;
    }

    private static int Percent(float coefficient) => (int) MathF.Round((1f - coefficient) * 100f);

    private static string TypeName(string type, IPrototypeManager proto)
    {
        return (proto.TryIndex<DamageTypePrototype>(type, out var damage) ? damage.LocalizedName : type).ToLowerInvariant();
    }

    /// <summary>Some chestplates only resist stamina damage once they seal.</summary>
    private static StaminaDamageResistanceComponent? Stamina(EntityPrototype chest, IComponentFactory factory)
    {
        if (chest.TryComp<StaminaDamageResistanceComponent>(out var worn, factory))
            return worn;

        if (!chest.TryComp<ModSealedComponentsComponent>(out var sealedComps, factory))
            return null;

        foreach (var entry in sealedComps.Components.Values)
        {
            if (entry.Component is StaminaDamageResistanceComponent stamina)
                return stamina;
        }

        return null;
    }

    /// <summary>The examine lines of the armour specializations on a chestplate.</summary>
    private static IEnumerable<LocId> Wards(EntityPrototype chest, IComponentFactory factory)
    {
        if (chest.TryComp<WGWoundWardComponent>(out var ward, factory) && ward.Examine is { } examine)
            yield return examine;
        if (chest.TryComp<WGAblativeCoatComponent>(out var coat, factory))
            yield return coat.Examine;
        if (chest.TryComp<WGPainDampenerComponent>(out var dampener, factory))
            yield return dampener.Examine;
        if (chest.HasComp<WGBlastLinerComponent>(factory))
            yield return "wg-armor-spec-blast-liner-examine";
        if (chest.HasComp<WGLimbLockComponent>(factory))
            yield return "wg-armor-spec-limb-lock-total-examine";
        if (chest.HasComp<WGAutoTourniquetComponent>(factory))
            yield return "wg-armor-spec-tourniquet-examine";
        if (chest.HasComp<WGSteadyHandsComponent>(factory))
            yield return "wg-armor-spec-steady-hands-examine";
        if (chest.HasComp<WGSterileWeaveComponent>(factory))
            yield return "wg-armor-spec-sterile-examine";
        if (chest.HasComp<WGStasisWeaveComponent>(factory))
            yield return "wg-armor-spec-stasis-weave-examine-ready";
        if (chest.HasComp<WGPlasmaReserveComponent>(factory))
            yield return "wg-armor-spec-plasma-examine";
        if (chest.HasComp<WGLivingTissueComponent>(factory))
            yield return "wg-armor-spec-living-tissue-examine";
        if (chest.HasComp<WGServoAssistComponent>(factory))
            yield return "wg-armor-spec-servo-examine";
        if (chest.HasComp<WGRadSinkComponent>(factory))
            yield return "wg-armor-spec-rad-sink-examine";
        if (chest.HasComp<WGEmpHardenedComponent>(factory))
            yield return "wg-armor-spec-emp-hardened-examine";
        if (chest.HasComp<WGDeconCoatingComponent>(factory))
            yield return "wg-armor-spec-decon-examine";
        if (chest.HasComp<WGHaulFrameComponent>(factory))
            yield return "wg-armor-spec-haul-frame-examine";
        if (chest.HasComp<WGWildlifePaddingComponent>(factory))
            yield return "wg-armor-spec-wildlife-examine";
        if (chest.HasComp<WGSuitThrustersComponent>(factory))
            yield return "wg-armor-spec-thrusters-examine";
        if (chest.HasComp<WGVowOfSilenceComponent>(factory))
            yield return "wg-armor-spec-vow-examine";
    }

    /// <summary>The name an examine line opens with, as in "Spall Liner: ...", without any charge after it.</summary>
    private static string Label(LocId examine)
    {
        var line = FormattedMessage.RemoveMarkupPermissive(Loc.GetString(examine,
            ("percent", 0), ("units", 0), ("max", 0), ("charges", 0)));
        return line.Split(':')[0].Split(" (")[0].Trim();
    }

    /// <summary>A module's name without the "MOD ... module" every loose one carries.</summary>
    private static string ModuleName(EntityPrototype module)
    {
        var name = module.Name;
        if (name.StartsWith("MOD "))
            name = name.Substring(4);
        if (name.EndsWith(" module"))
            name = name.Substring(0, name.Length - 7);
        return name;
    }
}
