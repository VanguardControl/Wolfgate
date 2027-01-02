using Content.Shared.Actions;
using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Strain;

/// <summary>Whom an Esper is about to give their life for. The words are the window's own.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicTradeEuiState(string name) : EuiStateBase
{
    public readonly string Name = name;
}

/// <summary>What the Esper answered.</summary>
[Serializable, NetSerializable]
public sealed class WGPsionicTradeAnswerMessage(bool accepted) : EuiMessageBase
{
    public readonly bool Accepted = accepted;
}

/// <summary>The button a burnt-out Esper is given for a few seconds, if they are lucky.</summary>
public sealed partial class WGPsionicLastChanceActionEvent : InstantActionEvent;
