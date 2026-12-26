using Content.Shared.Eye;

namespace Content.Shared._WG.AiSight;

/// <summary>The visibility layer that keeps people an AI's cameras don't show from being sent to it.</summary>
public static class WGAiSightLayer
{
    public const int Unseen = (int) VisibilityFlags.WGAiUnseen;

    /// <summary>An entity's visibility mask without this layer, for code that takes any unusual layer for a cloak or a ghost.</summary>
    public static int Without(int mask) => mask & ~Unseen;
}
