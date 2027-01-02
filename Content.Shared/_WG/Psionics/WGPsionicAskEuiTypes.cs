using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics;

/// <summary>A question an Esper puts to somebody before doing a thing to them. The words are the window's own, by topic.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicAskEuiState(string topic, string name) : EuiStateBase
{
    /// <summary>Which question it is: <c>wg-psionics-ask-{topic}-title</c>, <c>-text</c>, <c>-yes</c> and <c>-no</c>.</summary>
    public readonly string Topic = topic;

    /// <summary>Who is asking.</summary>
    public readonly string Name = name;
}

/// <summary>What they answered.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicAskAnswerMessage(bool accepted) : EuiMessageBase
{
    public readonly bool Accepted = accepted;
}
