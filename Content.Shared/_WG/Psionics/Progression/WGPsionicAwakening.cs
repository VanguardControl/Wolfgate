using System.Linq;
using Content.Shared.Eui;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Progression;

/// <summary>One question of the awakening. Its words are in <c>awakening.ftl</c>.</summary>
[Prototype("wgPsionicQuestion")]
public sealed partial class WGPsionicQuestionPrototype : IPrototype
{
    /// <summary>The most answers there is room for.</summary>
    public const int MostAnswers = 6;

    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>When it is asked, lowest first.</summary>
    [DataField]
    public int Order;

    [DataField(required: true)]
    public LocId Question;

    [DataField(required: true)]
    public List<WGPsionicAnswer> Answers = new();
}

/// <summary>One answer and what it says about whoever gives it.</summary>
[DataDefinition]
public sealed partial class WGPsionicAnswer
{
    [DataField(required: true)]
    public LocId Text;

    /// <summary>The discipline it leans towards.</summary>
    [DataField(required: true)]
    public ProtoId<WGPsionicDisciplinePrototype> Leans;

    /// <summary>The one it leans towards a little.</summary>
    [DataField]
    public ProtoId<WGPsionicDisciplinePrototype>? Also;
}

/// <summary>Works out which discipline a set of answers leans towards.</summary>
public static class WGPsionicAwakening
{
    public const int Strong = 2;
    public const int Slight = 1;

    /// <summary>The questions in the order they are asked.</summary>
    public static List<WGPsionicQuestionPrototype> Questions(IPrototypeManager prototypes)
    {
        return prototypes.EnumeratePrototypes<WGPsionicQuestionPrototype>()
            .Where(question => question.Answers.Count > 1)
            .OrderBy(question => question.Order)
            .ThenBy(question => question.ID, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>How far the answers given so far lean towards each discipline.</summary>
    public static Dictionary<string, int> Scores(IReadOnlyList<WGPsionicQuestionPrototype> questions, IReadOnlyList<int> answers)
    {
        var scores = new Dictionary<string, int>();
        foreach (var (_, answer) in Given(questions, answers))
        {
            scores[answer.Leans] = scores.GetValueOrDefault(answer.Leans) + Strong;
            if (answer.Also is { } also)
                scores[also] = scores.GetValueOrDefault(also) + Slight;
        }

        return scores;
    }

    /// <summary>
    /// The discipline the answers lean towards most. A draw goes to the one leant towards strongly more often, then to the
    /// latest. Null when there is nothing to go by.
    /// </summary>
    public static string? Leaning(IReadOnlyList<WGPsionicQuestionPrototype> questions, IReadOnlyList<int> answers)
    {
        var strong = new Dictionary<string, int>();
        var latest = new Dictionary<string, int>();
        foreach (var (asked, answer) in Given(questions, answers))
        {
            strong[answer.Leans] = strong.GetValueOrDefault(answer.Leans) + 1;
            latest[answer.Leans] = asked * 2 + 1;
            if (answer.Also is { } also)
                latest[also] = Math.Max(latest.GetValueOrDefault(also), asked * 2);
        }

        return Scores(questions, answers)
            .OrderByDescending(score => score.Value)
            .ThenByDescending(score => strong.GetValueOrDefault(score.Key))
            .ThenByDescending(score => latest.GetValueOrDefault(score.Key))
            .ThenBy(score => score.Key, StringComparer.Ordinal)
            .Select(score => score.Key)
            .FirstOrDefault();
    }

    /// <summary>Whether every question has an answer it really has.</summary>
    public static bool Complete(IReadOnlyList<WGPsionicQuestionPrototype> questions, IReadOnlyList<int> answers)
    {
        return questions.Count == answers.Count && Given(questions, answers).Count() == questions.Count;
    }

    private static IEnumerable<(int Asked, WGPsionicAnswer Answer)> Given(
        IReadOnlyList<WGPsionicQuestionPrototype> questions,
        IReadOnlyList<int> answers)
    {
        for (var i = 0; i < Math.Min(questions.Count, answers.Count); i++)
        {
            if (answers[i] >= 0 && answers[i] < questions[i].Answers.Count)
                yield return (i, questions[i].Answers[answers[i]]);
        }
    }
}

/// <summary>What the paths are shown for.</summary>
public enum WGPsionicPathStep : byte
{
    /// <summary>Choosing the first path.</summary>
    First,
    /// <summary>Choosing a second beside it.</summary>
    Second,
    /// <summary>Looking at the paths already taken. One can be let go.</summary>
    Own,
}

/// <summary>What letting go of a path costs.</summary>
public enum WGPsionicPathPrice : byte
{
    /// <summary>A rank, and the growth towards the next: alone at a shrine.</summary>
    Rank,
    /// <summary>Only the growth, because the first rank is never lost.</summary>
    Growth,
    /// <summary>Only the growth, because a Handler is there.</summary>
    Guided,
}

/// <summary>What a psion's awakening shows now.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicChoiceState : EuiStateBase
{
    public WGPsionicPathStep Step;

    /// <summary>The disciplines that can be taken, or let go of.</summary>
    public List<string> Disciplines = new();

    /// <summary>The questions come first: this character was never asked.</summary>
    public bool Ask;

    /// <summary>The discipline their answers leaned towards, if it is among those on offer.</summary>
    public string? Leaning;

    /// <summary>What was just chosen, which ends it.</summary>
    public string? Taken;

    /// <summary>What was just let go of. With no disciplines left to choose from, that ends it too.</summary>
    public string? Released;

    public WGPsionicPathPrice Price;

    /// <summary>Whether powers that stop whole ships are switched on.</summary>
    public bool ShipScale = true;
}

/// <summary>The answers to every question, in order.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicAnswersMessage(List<int> answers) : EuiMessageBase
{
    public readonly List<int> Answers = answers;
}

[Serializable, NetSerializable]
public sealed class WGPsionicChoiceMessage(string discipline) : EuiMessageBase
{
    public readonly string Discipline = discipline;
}

/// <summary>Lets go of a path.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicReleaseMessage(string discipline) : EuiMessageBase
{
    public readonly string Discipline = discipline;
}
