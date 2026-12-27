using System.Linq;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.BloodChemistry;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Preferences;
using Content.Shared.Traits;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.PersonalFiles;

/// <summary>The facts the game puts in a file: what is true of a character, and what their file says instead.</summary>
public static class WGPersonalFileFacts
{
    private static readonly ProtoId<TraitCategoryPrototype> Allergies = "WGAllergies";

    /// <summary>
    /// What is true of a character, by their profile. A fact without anything to it has a line that says so, but nobody is told that
    /// they have no secrets.
    /// </summary>
    public static Dictionary<WGFileFact, string> Truths(HumanoidCharacterProfile profile, IPrototypeManager proto)
    {
        var secretTraits = new HashSet<ProtoId<TraitPrototype>>();
        var secretOrgans = new HashSet<ProtoId<WGOrganOptionPrototype>>();
        foreach (var secrets in proto.EnumeratePrototypes<WGFileSecretsPrototype>())
        {
            secretTraits.UnionWith(secrets.Traits);
            secretOrgans.UnionWith(secrets.Organs);
        }

        var allergies = new List<string>();
        var traits = new List<string>();
        var hidden = new List<string>();
        foreach (var id in profile.TraitPreferences)
        {
            // An adult trait is never named, not even to its player.
            if (!proto.TryIndex(id, out var trait) || trait.WgAdult)
                continue;

            var list = trait.Category == Allergies ? allergies : secretTraits.Contains(id) ? hidden : traits;
            list.Add(Loc.GetString(trait.Name));
        }

        foreach (var pick in profile.InnateOrgans)
        {
            if (proto.TryIndex(pick.Option, out var organ))
                (secretOrgans.Contains(pick.Option) ? hidden : traits).Add(Loc.GetString(organ.Name));
        }

        var augments = new List<string>();
        foreach (var pick in WGAugmentRules.Picked(profile))
        {
            if (proto.TryIndex(pick.Augment, out var augment))
                augments.Add(WGAugmentRules.Name(augment, proto));
        }

        var truths = new Dictionary<WGFileFact, string>
        {
            [WGFileFact.BloodType] = BloodType(profile, proto),
            [WGFileFact.Allergies] = Listed(allergies),
            [WGFileFact.Augments] = Listed(augments),
            [WGFileFact.Biotype] = Loc.GetString(WGBiotypeGates.NameKey(WGBiotypeGates.Effective(profile, proto))),
            [WGFileFact.Traits] = Listed(traits),
        };
        if (hidden.Count > 0)
            truths[WGFileFact.Secrets] = Listed(hidden);

        return truths;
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
        var stated = file.Stated(fact);
        if (stated.Statement == WGFactStatement.LeftOut || !truths.TryGetValue(fact, out var truth))
            return null;

        return new WGFileFactLine(fact, stated.Statement == WGFactStatement.False ? stated.Words : truth);
    }

    private static string BloodType(HumanoidCharacterProfile profile, IPrototypeManager proto)
    {
        if (WGBiotypeGates.Effective(profile, proto) == WGBiotype.Synthetic)
            return Loc.GetString("wg-file-fact-no-blood");

        WGBloodChemistryPrototype? blood = null;
        if (profile.BloodChemistry is { } picked)
            proto.TryIndex(picked, out blood);
        blood ??= WGBloodChemistryRules.Native(proto, profile.Species);
        return blood == null ? Loc.GetString("wg-file-fact-none") : Loc.GetString(blood.Name);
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
