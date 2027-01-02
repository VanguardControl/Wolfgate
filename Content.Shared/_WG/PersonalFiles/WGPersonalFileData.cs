using System.Linq;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.PersonalFiles;

/// <summary>The parts of a personal file. Saved as text, so a member can't be renamed.</summary>
[Serializable, NetSerializable]
public enum WGFileKind : byte
{
    Personnel = 0,
    Medical = 1,
    Security = 2,

    /// <summary>For the player only. No other player is ever sent it.</summary>
    Private = 3,
}

/// <summary>What the game knows about a character and puts in their medical file. Saved as text, so a member can't be renamed.</summary>
[Serializable, NetSerializable]
public enum WGFileFact : byte
{
    BloodType = 0,
    Allergies = 1,
    Augments = 2,
    Biotype = 3,
    Traits = 4,

    /// <summary>Traits and organs the character has reason to hide, from <see cref="WGFileSecretsPrototype"/>.</summary>
    Secrets = 5,
}

/// <summary>What a file says about a fact.</summary>
[Serializable, NetSerializable]
public enum WGFactStatement : byte
{
    /// <summary>The truth.</summary>
    OnFile = 0,

    /// <summary>Nothing, and no sign that something is missing.</summary>
    LeftOut = 1,

    /// <summary>The player's own words, which look like the truth to whoever reads them.</summary>
    False = 2,
}

/// <summary>The kinds of entries others write. Saved by number, so new ones go last.</summary>
[Serializable, NetSerializable]
public enum WGFileEntryKind : byte
{
    MedicalNote = 0,
    Commendation = 1,
    Reprimand = 2,
    Charge = 3,
    Remark = 4,
}

/// <summary>What became of an entry. Saved by number, so new ones go last.</summary>
[Serializable, NetSerializable]
public enum WGFileEntryState : byte
{
    /// <summary>The player hasn't said yet whether it stays.</summary>
    Undecided = 0,
    Kept = 1,
    Dropped = 2,

    /// <summary>Taken out by staff.</summary>
    Removed = 3,
}

/// <summary>What a file says about one fact, with the player's own words where it is false.</summary>
[DataRecord, Serializable, NetSerializable]
public partial record struct WGFactLine(WGFactStatement Statement, string Words);

/// <summary>
/// What a player wrote for a character's file. It is no part of the character's profile, which every login sends.
/// Anything from outside goes through <see cref="WGPersonalFileRules.Clean"/> first.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class WGPersonalFileData
{
    /// <summary>The free text of each part. A part without text is left out.</summary>
    [DataField]
    public Dictionary<WGFileKind, string> Texts = new();

    /// <summary>The answer to each prompt. The prompt says which part it belongs to.</summary>
    [DataField]
    public Dictionary<ProtoId<WGFilePromptPrototype>, string> Answers = new();

    /// <summary>What the file says about each fact. One left out of here is as <see cref="WGPersonalFileRules.Unstated"/> has it.</summary>
    [DataField]
    public Dictionary<WGFileFact, WGFactLine> Facts = new();

    /// <summary>The sides with a copy besides the character's own.</summary>
    [DataField]
    public HashSet<ProtoId<WGFileSidePrototype>> Sides = new();

    /// <summary>The facts on the emergency card. Only the blood type is on it at first: an allergy can be used against somebody.</summary>
    [DataField]
    public HashSet<WGFileFact> CardFacts = new() { WGFileFact.BloodType };

    /// <summary>The prompts whose answers are on the emergency card.</summary>
    [DataField]
    public HashSet<ProtoId<WGFilePromptPrototype>> CardPrompts = new();

    public WGPersonalFileData Clone()
    {
        return new WGPersonalFileData
        {
            Texts = new(Texts),
            Answers = new(Answers),
            Facts = new(Facts),
            Sides = new(Sides),
            CardFacts = new(CardFacts),
            CardPrompts = new(CardPrompts),
        };
    }

    /// <summary>What the file says about a fact.</summary>
    public WGFactLine Stated(WGFileFact fact)
    {
        return Facts.TryGetValue(fact, out var line) ? line : new WGFactLine(WGPersonalFileRules.Unstated(fact), string.Empty);
    }

    /// <summary>Sets what the file says about a fact.</summary>
    public void State(WGFileFact fact, WGFactStatement statement, string words = "")
    {
        if (statement == WGPersonalFileRules.Unstated(fact))
            Facts.Remove(fact);
        else
            Facts[fact] = new WGFactLine(statement, words);
    }

    /// <summary>Whether another file says the same.</summary>
    public bool Matches(WGPersonalFileData other)
    {
        return Same(Texts, other.Texts)
               && Same(Answers, other.Answers)
               && Same(Facts, other.Facts)
               && Sides.SetEquals(other.Sides)
               && CardFacts.SetEquals(other.CardFacts)
               && CardPrompts.SetEquals(other.CardPrompts);
    }

    private static bool Same<TKey, TValue>(Dictionary<TKey, TValue> one, Dictionary<TKey, TValue> other) where TKey : notnull
    {
        return one.Count == other.Count
               && one.All(pair => other.TryGetValue(pair.Key, out var value) && EqualityComparer<TValue>.Default.Equals(pair.Value, value));
    }
}

/// <summary>One text in a file, for taking it out: the free text of a part, an answer, or the words of a false fact.</summary>
[Serializable, NetSerializable]
public readonly record struct WGFileTextRef(WGFileKind? Part, ProtoId<WGFilePromptPrototype>? Prompt, WGFileFact? Fact)
{
    public static WGFileTextRef Of(WGFileKind part) => new(part, null, null);

    public static WGFileTextRef Of(ProtoId<WGFilePromptPrototype> prompt) => new(null, prompt, null);

    public static WGFileTextRef Of(WGFileFact fact) => new(null, null, fact);
}
