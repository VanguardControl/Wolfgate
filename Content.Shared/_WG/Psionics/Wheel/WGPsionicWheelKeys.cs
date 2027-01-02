using Robust.Shared.Input;

namespace Content.Shared._WG.Psionics.Wheel;

/// <summary>The psionic wheel's key, bound in the common input context.</summary>
[KeyFunctions]
public static class WGPsionicWheelKeys
{
    /// <summary>Held, it opens the wheel until it is let go; tapped, it leaves the wheel open.</summary>
    public static readonly BoundKeyFunction WGOpenPsionicWheel = "WGOpenPsionicWheel";
    public static readonly BoundKeyFunction WGEsperOne = "WGEsperOne";
    public static readonly BoundKeyFunction WGEsperTwo = "WGEsperTwo";
    public static readonly BoundKeyFunction WGEsperThree = "WGEsperThree";
    public static readonly BoundKeyFunction WGEsperFour = "WGEsperFour";
}
