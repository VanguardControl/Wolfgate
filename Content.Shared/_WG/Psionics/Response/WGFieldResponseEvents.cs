using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Response;

/// <summary>Kind of visual effect shown to one player.</summary>
[Serializable, NetSerializable]
public enum WGFieldResponseVisionKind : byte
{
    /// <summary>Eyes open over the view for a moment.</summary>
    Eyes,

    /// <summary>The flash, the eyes and the order: the view whites out and every sound goes with it.</summary>
    Silence,
}

/// <summary>One player's vision.</summary>
[Serializable, NetSerializable]
public sealed class WGFieldResponseVisionEvent(WGFieldResponseVisionKind kind, string? line, float seconds) : EntityEventArgs
{
    public readonly WGFieldResponseVisionKind Kind = kind;

    /// <summary>Words under the eyes, already localized; none for the eyes alone.</summary>
    public readonly string? Line = line;

    public readonly float Seconds = seconds;
}

/// <summary>Strength of a global effect.</summary>
[Serializable, NetSerializable]
public enum WGFieldResponsePresence : byte
{
    /// <summary>A doubt: the sound dips and the edges of the view cool.</summary>
    Doubt,

    /// <summary>A hush: most of the sound goes, and the line is shown on the view.</summary>
    Hush,

    /// <summary>A weight: silence, and eyes over everyone's view.</summary>
    Weight,
}

/// <summary>Global effect: the sound drops away, the edges of the view cool, and one line arrives.</summary>
[Serializable, NetSerializable]
public sealed class WGFieldResponsePresenceEvent(WGFieldResponsePresence strength, string? line, float seconds) : EntityEventArgs
{
    public readonly WGFieldResponsePresence Strength = strength;

    /// <summary>The line, already localized or written by a storyteller; none for the feeling alone.</summary>
    public readonly string? Line = line;

    public readonly float Seconds = seconds;
}

/// <summary>How to display an announcement.</summary>
[Serializable, NetSerializable]
public enum WGFieldResponseVoiceMode : byte
{
    /// <summary>In words, for everyone.</summary>
    Words,

    /// <summary>In silence code. Psions are given the words beneath it.</summary>
    SilenceCode,

    /// <summary>In shapes nobody is given the words for, and nobody can work out.</summary>
    Sealed,
}

/// <summary>Limits the panel and the server share.</summary>
public static class WGFieldResponseLimits
{
    public const int MaxLine = 200;
    public const int MaxSender = 48;
    public const int MaxTitle = 80;
    public const int MaxBody = 600;
}
