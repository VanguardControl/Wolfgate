using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cyborgs;

/// <summary>What becomes of an AI's player who leaves the core.</summary>
[Serializable, NetSerializable]
public sealed class WGAiLeaveEuiState(string text) : EuiStateBase
{
    public readonly string Text = text;
}

/// <summary>The AI's player confirms that they leave.</summary>
[Serializable, NetSerializable]
public sealed class WGAiLeaveMessage : EuiMessageBase;
