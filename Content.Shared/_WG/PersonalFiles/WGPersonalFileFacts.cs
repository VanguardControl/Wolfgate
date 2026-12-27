using System.Linq;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.BloodChemistry;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.PersonalFiles;

/// <summary>The facts the game puts in a file: what is true of a character, and what their file says instead.</summary>
public static class WGPersonalFileFacts
{
    private static readonly ProtoId<TraitCategoryPrototype> Allergies = "WGAllergies";

    /// <summary>What is true of a character, by their profile. Never empty: a character without any has a line that says so.</summary>
    public static Dictionary<WGFileFact, string> Truths(HumanoidCharacterProfile profile, IPrototypeManager proto)
    {
        return WGPersonalFileRules.Facts.ToDictionary(fact => fact, fact => Truth(profile, fact, proto));
    }

    /// <summary>
    /// The lines a reader gets. A false one looks like any other, and one left out leaves no gap to notice.
    /// </summary>
    public static List<WGFileFactLine> Lines(WGPersonalFileData file, IReadOnlyDictionary<WGFileFact, string> truths)
    {
        var lines = new List<WGFileFactLine>();
        foreach (var fact in WGPersonalFileRules.Facts)
        {
            if (Line(file, fact, truths) is { } line)
                lines.Add(line);
        }

        return lines;
    }

    /// <summary>The fact lines on the emergency card: those ticked, as the file states them.</summary>
    public static List<WGFileFactLine> CardLines(WGPersonalFileData file, IReadOnlyDictionary<WGFileFact, string> truths)
    {
        return Lines(file, truths).Where(line => file.CardFacts.Contains(line.Fact)).ToList();
    }

    private static WGFileFactLine? Line(WGPersonalFileData file, WGFileFact fact, IReadOnlyDictionary<WGFileFact, string> truths)
    {
        var stated = file.Facts.GetValueOrDefault(fact);
        return stated.Statement switch
        {
            WGFactStatement.LeftOut => null,
            WGFactStatement.False => new WGFileFactLine(fact, stated.Words),
            _ => truths.TryGetValue(fact, out var truth) ? new WGFileFactLine(fact, truth) : null,
        };
    }

    private static string Truth(HumanoidCharacterProfile profile, WGFileFact fact, IPrototypeManager proto)
    {
        switch (fact)
        {
            case WGFileFact.BloodType:
                if (WGBiotypeGates.Effective(profile, proto) == WGBiotype.Synthetic)
                    return Loc.GetString("wg-file-fact-no-blood");

                WGBloodChemistryPrototype? blood = null;
                if (profile.BloodChemistry is { } picked)
                    proto.TryIndex(picked, out blood);
                blood ??= WGBloodChemistryRules.Native(proto, profile.Species);
                return blood == null ? Loc.GetString("wg-file-fact-none") : Loc.GetString(blood.Name);
            case WGFileFact.Allergies:
                return Listed(TraitNames(profile, proto, true));
            case WGFileFact.Augments:
                var augments = new List<string>();
                foreach (var pick in WGAugmentRules.Picked(profile))
                {
                    if (proto.TryIndex(pick.Augment, out var augment))
                        augments.Add(WGAugmentRules.Name(augment, proto));
                }

                return Listed(augments);
            case WGFileFact.Biotype:
                return Loc.GetString(WGBiotypeGates.NameKey(WGBiotypeGates.Effective(profile, proto)));
            case WGFileFact.Traits:
                return Listed(TraitNames(profile, proto, false));
            default:
                return Loc.GetString("wg-file-fact-none");
        }
    }

    /// <summary>The names of a character's traits, or of their allergies. An adult trait is never named.</summary>
    private static List<string> TraitNames(HumanoidCharacterProfile profile, IPrototypeManager proto, bool allergies)
    {
        var names = new List<string>();
        foreach (var id in profile.TraitPreferences)
        {
            if (proto.TryIndex(id, out var trait) && !trait.WgAdult && trait.Category == Allergies == allergies)
                names.Add(Loc.GetString(trait.Name));
        }

        return names;
    }

    private static string Listed(List<string> names)
    {
        if (names.Count == 0)
            return Loc.GetString("wg-file-fact-none");

        var sorted = names.Distinct().ToList();
        sorted.Sort(StringComparer.CurrentCulture);
        return string.Join(", ", sorted);
    }
}
