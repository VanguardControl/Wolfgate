using System.Linq;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Reckoning;
using Content.Shared.Access;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.PersonalFiles;

/// <summary>A side that keeps its own copies of personal files, and who on it may read them.</summary>
[Prototype("wgFileSide")]
public sealed partial class WGFileSidePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>The companies whose members are filed here.</summary>
    [DataField]
    public List<ProtoId<CompanyPrototype>> Companies = new();

    /// <summary>Whether everyone no side lists is filed here. Exactly one side sets it.</summary>
    [DataField]
    public bool Fallback;

    /// <summary>The calendar its files are dated by.</summary>
    [DataField(required: true)]
    public ProtoId<WGReckoningPrototype> Reckoning;

    /// <summary>
    /// The access its own people have. A card with a job from <see cref="WGFileAccess.Jobs"/> needs one of these as well, or a
    /// title typed on an agent ID would open the files.
    /// </summary>
    [DataField]
    public List<ProtoId<AccessLevelPrototype>> Crew = new();

    /// <summary>Who may read and write in each part. One left out is closed to everybody.</summary>
    [DataField]
    public Dictionary<WGFileKind, WGFileAccess> Access = new();

    [DataField]
    public int Order;

    /// <summary>Whether a card with these access levels and this job opens a part. Nothing opens the Private part.</summary>
    public bool Opens(WGFileKind kind, ICollection<ProtoId<AccessLevelPrototype>> tags, ProtoId<JobPrototype>? job)
    {
        if (kind == WGFileKind.Private || !Access.TryGetValue(kind, out var access))
            return false;

        return access.Levels.Any(set => set.Count > 0 && set.All(tags.Contains))
               || job is { } held && access.Jobs.Contains(held) && Crew.Any(tags.Contains);
    }

    /// <summary>The side a company's members are filed with: the one that lists it, else the fallback.</summary>
    public static WGFileSidePrototype? For(string? company, IPrototypeManager proto)
    {
        WGFileSidePrototype? fallback = null;
        foreach (var side in proto.EnumeratePrototypes<WGFileSidePrototype>())
        {
            if (!string.IsNullOrEmpty(company) && side.Companies.Contains(company))
                return side;

            if (side.Fallback)
                fallback = side;
        }

        return fallback;
    }
}

/// <summary>What opens a part of a file. One of either list is enough.</summary>
[DataDefinition]
public sealed partial class WGFileAccess
{
    /// <summary>Sets of access levels. All of one set have to be on the card, as in an access reader.</summary>
    [DataField]
    public List<HashSet<ProtoId<AccessLevelPrototype>>> Levels = new();

    /// <summary>Jobs on the card, for posts without an access level of their own, such as every medic's.</summary>
    [DataField]
    public List<ProtoId<JobPrototype>> Jobs = new();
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

    /// <summary>Answers to pick from or start with.</summary>
    [DataField]
    public List<WGFileSuggestion> Suggestions = new();

    /// <summary>The species that are asked. Empty asks all.</summary>
    [DataField]
    public List<ProtoId<SpeciesPrototype>> Species = new();

    /// <summary>The sides whose people are asked. Empty asks all.</summary>
    [DataField]
    public List<ProtoId<WGFileSidePrototype>> Sides = new();

    /// <summary>Lowest first.</summary>
    [DataField]
    public int Order;

    /// <summary>The most letters in an answer.</summary>
    [DataField]
    public int MaxLength = 300;

    /// <summary>Whether the player can put the answer on the emergency card.</summary>
    [DataField]
    public bool Card;

    /// <summary>Whether a character of this species and side is asked.</summary>
    public bool Asks(ProtoId<SpeciesPrototype> species, ProtoId<WGFileSidePrototype>? side)
    {
        return Fits(Species, Sides, species, side);
    }

    /// <summary>Whether a filter lets a species and side through.</summary>
    public static bool Fits(List<ProtoId<SpeciesPrototype>> allowedSpecies,
        List<ProtoId<WGFileSidePrototype>> allowedSides,
        ProtoId<SpeciesPrototype> species,
        ProtoId<WGFileSidePrototype>? side)
    {
        return (allowedSpecies.Count == 0 || allowedSpecies.Contains(species))
               && (allowedSides.Count == 0 || side is { } own && allowedSides.Contains(own));
    }
}

/// <summary>A suggested answer, for everyone or for some species and sides.</summary>
[DataDefinition]
public sealed partial class WGFileSuggestion
{
    [DataField(required: true)]
    public LocId Text;

    [DataField]
    public List<ProtoId<SpeciesPrototype>> Species = new();

    [DataField]
    public List<ProtoId<WGFileSidePrototype>> Sides = new();

    /// <summary>Whether it is offered to a character of this species and side.</summary>
    public bool Fits(ProtoId<SpeciesPrototype> species, ProtoId<WGFileSidePrototype>? side)
    {
        return WGFilePromptPrototype.Fits(Species, Sides, species, side);
    }
}
