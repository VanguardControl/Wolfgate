using Content.Shared._Mono.Company;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Reckoning;
using Content.Shared.Access;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Traits;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.PersonalFiles;

/// <summary>A side that keeps its own copies of personal files, and who on it counts as a doctor, an officer or a head.</summary>
[Prototype("wgFileSide")]
public sealed partial class WGFileSidePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>The letter before the numbers of its files.</summary>
    [DataField(required: true)]
    public string Letter = string.Empty;

    /// <summary>The companies whose members are filed here.</summary>
    [DataField]
    public List<ProtoId<CompanyPrototype>> Companies = new();

    /// <summary>Whether everyone no side lists is filed here. Exactly one side sets it.</summary>
    [DataField]
    public bool Fallback;

    /// <summary>For the fallback side: companies whose members nobody files. They have a public entry and no more.</summary>
    [DataField]
    public List<ProtoId<CompanyPrototype>> Unfiled = new();

    /// <summary>The calendar its files are dated by.</summary>
    [DataField(required: true)]
    public ProtoId<WGReckoningPrototype> Reckoning;

    /// <summary>
    /// The access its own people have. A card with a job from <see cref="WGFileAccess.Jobs"/> needs one of these as well, or a
    /// title typed on an agent ID would open the files.
    /// </summary>
    [DataField]
    public List<ProtoId<AccessLevelPrototype>> Crew = new();

    [DataField]
    public WGFileAccess Doctors = new();

    [DataField]
    public WGFileAccess Officers = new();

    [DataField]
    public WGFileAccess Heads = new();

    [DataField]
    public WGFileAccess Chaplains = new();

    /// <summary>The kinds of cyborg that count as doctors, if they belong to the side.</summary>
    [DataField]
    public List<ProtoId<BorgTypePrototype>> CyborgDoctors = new();

    /// <summary>Whether its heads can pardon, and so see the charges in the files of every other side.</summary>
    [DataField]
    public bool Pardons;

    [DataField]
    public int Order;

    /// <summary>What somebody with this card is to the side's own files.</summary>
    /// <param name="jobs">Every job the card's title stands for: two jobs can have the same name.</param>
    public List<WGFileRole> RolesOf(ICollection<ProtoId<AccessLevelPrototype>> tags, IReadOnlyCollection<ProtoId<JobPrototype>> jobs)
    {
        var roles = new List<WGFileRole>();
        if (Doctors.Opens(tags, jobs, Crew))
            roles.Add(WGFileRole.Doctor);
        if (Officers.Opens(tags, jobs, Crew))
            roles.Add(WGFileRole.Officer);
        if (Heads.Opens(tags, jobs, Crew))
            roles.Add(WGFileRole.Head);
        if (Chaplains.Opens(tags, jobs, Crew))
            roles.Add(WGFileRole.Chaplain);
        return roles;
    }

    /// <summary>The side that lists a company, or null for Vagrants and companies no side lists.</summary>
    public static WGFileSidePrototype? Listing(string? company, IPrototypeManager proto)
    {
        if (string.IsNullOrEmpty(company))
            return null;

        foreach (var side in proto.EnumeratePrototypes<WGFileSidePrototype>())
        {
            if (side.Companies.Contains(company))
                return side;
        }

        return null;
    }

    /// <summary>The side a company's members are filed with: the one that lists it, else the fallback, else none.</summary>
    public static WGFileSidePrototype? For(string? company, IPrototypeManager proto)
    {
        if (Listing(company, proto) is { } own)
            return own;

        foreach (var side in proto.EnumeratePrototypes<WGFileSidePrototype>())
        {
            if (side.Fallback)
                return !string.IsNullOrEmpty(company) && side.Unfiled.Contains(company) ? null : side;
        }

        return null;
    }

    /// <summary>Every side, in order.</summary>
    public static List<WGFileSidePrototype> All(IPrototypeManager proto)
    {
        var sides = new List<WGFileSidePrototype>(proto.EnumeratePrototypes<WGFileSidePrototype>());
        sides.Sort((one, other) => one.Order != other.Order ? one.Order.CompareTo(other.Order) : string.CompareOrdinal(one.ID, other.ID));
        return sides;
    }
}

/// <summary>Whose card counts. One of either list is enough.</summary>
[DataDefinition]
public sealed partial class WGFileAccess
{
    /// <summary>Sets of access levels. All of one set have to be on the card, as in an access reader.</summary>
    [DataField]
    public List<HashSet<ProtoId<AccessLevelPrototype>>> Levels = new();

    /// <summary>Jobs on the card, for posts without an access level of their own, such as every medic's.</summary>
    [DataField]
    public List<ProtoId<JobPrototype>> Jobs = new();

    /// <summary>Whether a card counts. A job needs one of the side's own access levels as well.</summary>
    public bool Opens(ICollection<ProtoId<AccessLevelPrototype>> tags, IReadOnlyCollection<ProtoId<JobPrototype>> jobs, List<ProtoId<AccessLevelPrototype>> crew)
    {
        foreach (var set in Levels)
        {
            if (set.Count > 0 && HasAll(tags, set))
                return true;
        }

        foreach (var job in jobs)
        {
            if (Jobs.Contains(job))
                return HasAny(tags, crew);
        }

        return false;
    }

    private static bool HasAll(ICollection<ProtoId<AccessLevelPrototype>> tags, HashSet<ProtoId<AccessLevelPrototype>> set)
    {
        foreach (var level in set)
        {
            if (!tags.Contains(level))
                return false;
        }

        return true;
    }

    private static bool HasAny(ICollection<ProtoId<AccessLevelPrototype>> tags, List<ProtoId<AccessLevelPrototype>> levels)
    {
        foreach (var level in levels)
        {
            if (tags.Contains(level))
                return true;
        }

        return false;
    }
}

/// <summary>A question a player can answer in a part of their file. Answers are saved by its ID, so its wording can change.</summary>
[Prototype("wgFilePrompt")]
public sealed partial class WGFilePromptPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public WGFileKind File;

    [DataField(required: true)]
    public LocId Label;

    /// <summary>What belongs in it, in a sentence.</summary>
    [DataField]
    public LocId? Hint;

    /// <summary>Answers to pick from or start with.</summary>
    [DataField]
    public List<WGFileSuggestions> Suggestions = new();

    /// <summary>Whether the character's languages stand here until the player writes something else.</summary>
    [DataField]
    public bool Languages;

    /// <summary>Lowest first.</summary>
    [DataField]
    public int Order;

    /// <summary>The most letters in an answer.</summary>
    [DataField]
    public int MaxLength = 300;

    /// <summary>Whether the player can put the answer on the emergency card.</summary>
    [DataField]
    public bool Card;

    /// <summary>
    /// The suggestions for a character: those of their species first, then those of their side, then the ones for everybody. Each
    /// text once.
    /// </summary>
    public List<string> SuggestionsFor(WGFileBackground background)
    {
        var texts = new List<string>();
        for (var closeness = 2; closeness >= 0; closeness--)
        {
            foreach (var group in Suggestions)
            {
                if (group.Closeness != closeness || !group.Fits(background))
                    continue;

                foreach (var id in group.Texts)
                {
                    var text = Loc.GetString(id);
                    if (!texts.Contains(text))
                        texts.Add(text);
                }
            }
        }

        return texts;
    }

    /// <summary>The prompts of a part, in order.</summary>
    public static List<WGFilePromptPrototype> Of(WGFileKind kind, IPrototypeManager proto)
    {
        var prompts = new List<WGFilePromptPrototype>();
        foreach (var prompt in proto.EnumeratePrototypes<WGFilePromptPrototype>())
        {
            if (prompt.File == kind)
                prompts.Add(prompt);
        }

        prompts.Sort(Compare);
        return prompts;
    }

    public static int Compare(WGFilePromptPrototype one, WGFilePromptPrototype other)
    {
        return one.Order != other.Order ? one.Order.CompareTo(other.Order) : string.CompareOrdinal(one.ID, other.ID);
    }
}

/// <summary>Suggested answers for everybody, or for some species, the people of some sides, or Vagrants.</summary>
[DataDefinition]
public sealed partial class WGFileSuggestions
{
    [DataField]
    public List<ProtoId<SpeciesPrototype>> Species = new();

    /// <summary>Sides whose own companies the character has to be in. Being filed there isn't enough.</summary>
    [DataField]
    public List<ProtoId<WGFileSidePrototype>> Sides = new();

    /// <summary>Whether they are for people without a company.</summary>
    [DataField]
    public bool Vagrants;

    [DataField(required: true)]
    public List<LocId> Texts = new();

    /// <summary>How closely they are cut to a character: 2 by species, 1 by side, 0 for everybody.</summary>
    public int Closeness => Species.Count > 0 ? 2 : Sides.Count > 0 || Vagrants ? 1 : 0;

    public bool Fits(WGFileBackground background)
    {
        if (Species.Count > 0 && !Species.Contains(background.Species))
            return false;

        if (Sides.Count == 0 && !Vagrants)
            return true;

        return Vagrants && background.Vagrant || background.Member is { } side && Sides.Contains(side);
    }
}

/// <summary>What suggestions go by: the species, the side whose company the character is in, and whether they have no company.</summary>
public readonly record struct WGFileBackground(ProtoId<SpeciesPrototype> Species, ProtoId<WGFileSidePrototype>? Member, bool Vagrant)
{
    public static WGFileBackground Of(ProtoId<SpeciesPrototype> species, string? company, IPrototypeManager proto)
    {
        ProtoId<WGFileSidePrototype>? member = null;
        if (WGFileSidePrototype.Listing(company, proto) is { } side)
            member = side.ID;

        return new WGFileBackground(species, member, string.IsNullOrEmpty(company) || company == "None");
    }
}

/// <summary>
/// Traits and organs a character has reason to hide. They come up among the facts as secrets, left out of the file until the
/// player puts them in. All prototypes of this kind count together.
/// </summary>
[Prototype("wgFileSecrets")]
public sealed partial class WGFileSecretsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public List<ProtoId<TraitPrototype>> Traits = new();

    [DataField]
    public List<ProtoId<WGOrganOptionPrototype>> Organs = new();
}
