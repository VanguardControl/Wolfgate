using Content.Shared.Eui;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Progression;

/// <summary>What a shrine asks of a psion who is ready to go deeper.</summary>
public enum WGPsionicTrial : byte
{
    /// <summary>A relic to be set right.</summary>
    Relic,
    /// <summary>A phantom with questions.</summary>
    Phantom,
}

/// <summary>One thing a phantom may ask. The first answer is the right one; they are shuffled when asked.</summary>
[Prototype("wgPsionicRiddle")]
public sealed partial class WGPsionicRiddlePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Question;

    [DataField(required: true)]
    public List<LocId> Answers = new();
}

/// <summary>The relic as it stands: how wide, which cells hum, how many touches so far.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicRelicState(int radius, ulong humming, int touches, bool done) : EuiStateBase
{
    public readonly int Radius = radius;
    public readonly ulong Humming = humming;
    public readonly int Touches = touches;
    public readonly bool Done = done;
}

/// <summary>The psion touches one cell.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicRelicPressMessage(int cell) : EuiMessageBase
{
    public readonly int Cell = cell;
}

/// <summary>What the phantom is asking now, or how it ended.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicPhantomState(int asked, int total, string question, List<string> answers, bool passed, bool failed, bool literal = false)
    : EuiStateBase
{
    /// <summary>Which question this is, from 1.</summary>
    public readonly int Asked = asked;
    public readonly int Total = total;

    /// <summary>Use the supplied text directly instead of looking up Fluent keys.</summary>
    public readonly bool Literal = literal;

    /// <summary>The current question and its choices in display order.</summary>
    public readonly string Question = question;
    public readonly List<string> Answers = answers;
    public readonly bool Passed = passed;
    public readonly bool Failed = failed;
}

[Serializable, NetSerializable]
public sealed class WGPsionicPhantomAnswerMessage(int answer) : EuiMessageBase
{
    public readonly int Answer = answer;
}
