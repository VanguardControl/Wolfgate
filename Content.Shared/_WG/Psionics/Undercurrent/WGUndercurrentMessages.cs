using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Undercurrent;

/// <summary>How a tint moves.</summary>
[Serializable, NetSerializable]
public enum WGUndercurrentPattern : byte
{
    Steady,
    /// <summary>A slow breath.</summary>
    Breath,
    Heartbeat,
}

/// <summary>What someone says to a psion who reaches for them the first time.</summary>
[Serializable, NetSerializable]
public enum WGUndercurrentAnswer : byte
{
    LetThem,
    NotNow,
    /// <summary>Not for the rest of the round.</summary>
    Never,
}

/// <summary>The Undercurrent's limits, checked on both sides.</summary>
public static class WGUndercurrentLimits
{
    /// <summary>A psion's own words in a thought.</summary>
    public const int MaxWords = 100;
    public const float MinTint = 10f;
    public const float MaxTint = 120f;
    public const float MinThread = 30f;
    public const float MaxThread = 300f;
}

/// <summary>The reached person ends everything on them and keeps those psions out, for a while or for the round.</summary>
[Serializable, NetSerializable]
public sealed class WGUndercurrentShakeOffEvent(bool shutOut) : EntityEventArgs
{
    /// <summary>For the rest of the round.</summary>
    public readonly bool ShutOut = shutOut;
}

/// <summary>The reached person goes along with the urge they were sent.</summary>
[Serializable, NetSerializable]
public sealed class WGUndercurrentGoAlongEvent : EntityEventArgs;

/// <summary>The reached person cuts the thread.</summary>
[Serializable, NetSerializable]
public sealed class WGUndercurrentCutThreadEvent : EntityEventArgs;

/// <summary>What the psion's picker shows: which power, on whom, and the psion's own colour.</summary>
[Serializable, NetSerializable]
public sealed class WGUndercurrentPickState(WGUndercurrentKind kind, string target, Color colour) : EuiStateBase
{
    public readonly WGUndercurrentKind Kind = kind;
    public readonly string Target = target;
    public readonly Color Colour = colour;
}

/// <summary>What the psion picked. Each power reads only the fields it needs.</summary>
[Serializable, NetSerializable]
public sealed class WGUndercurrentPickMessage : EuiMessageBase
{
    /// <summary>A wgUndercurrentOption: a thought's frame, an urge, a feeling or a touch.</summary>
    public string? Option;

    /// <summary>The psion's own words for a thought.</summary>
    public string? Words;

    public Color Colour;
    public WGUndercurrentPattern Pattern;

    /// <summary>A clear tint rather than a faint one.</summary>
    public bool Clear;

    public float Seconds;

    /// <summary>Take the tint or the thread away instead.</summary>
    public bool Stop;
}

/// <summary>The card: who is reaching.</summary>
[Serializable, NetSerializable]
public sealed class WGUndercurrentAskState(string psion) : EuiStateBase
{
    public readonly string Psion = psion;
}

[Serializable, NetSerializable]
public sealed class WGUndercurrentAskMessage(WGUndercurrentAnswer answer) : EuiMessageBase
{
    public readonly WGUndercurrentAnswer Answer = answer;
}
