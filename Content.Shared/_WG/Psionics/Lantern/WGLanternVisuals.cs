using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Lantern;

/// <summary>Appearance keys for the Lantern anchor and its seals.</summary>
[Serializable, NetSerializable]
public enum WGLanternVisuals : byte
{
    /// <summary>A <see cref="WGLanternMode"/>.</summary>
    Mode,
    /// <summary>On a seal: the holder's colour while it is held.</summary>
    Colour,
    /// <summary>On a seal: the anchor it projects from is finished.</summary>
    Built,
    /// <summary>On a seal: the anchor has a fault while someone is holding.</summary>
    Warning,
}

/// <summary>Per-seal channel keys on the anchor; each holds the holder's colour while that seal is held.</summary>
[Serializable, NetSerializable]
public enum WGLanternChannel : byte
{
    One,
    Two,
    Three,
    Four,
    Five,
    Six,
}

/// <summary>What the finished anchor shows: by how many seals are held, or a fault.</summary>
[Serializable, NetSerializable]
public enum WGLanternMode : byte
{
    Asleep,
    Listening,
    Awake,
    Spin,
    Still,
    Failure,
}

[Serializable, NetSerializable]
public enum WGLanternLayers : byte
{
    Body,
    Glow,
    Channel1,
    Channel2,
    Channel3,
    Channel4,
    Channel5,
    Channel6,
    Seal,
    SealChannel,
    SealStar,
    SealWarning,
}

/// <summary>Marks the finished anchor for its client visualizer.</summary>
[RegisterComponent]
public sealed partial class WGLanternAnchorVisualsComponent : Component;

/// <summary>Marks a seal for its client visualizer.</summary>
[RegisterComponent]
public sealed partial class WGLanternSealVisualsComponent : Component;
