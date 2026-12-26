using Content.Server._WG.Augments;

namespace Content.Server._WG.CyborgModules;

/// <summary>On a cyborg a character spawned as, until it has picked its type and got the character's modules.</summary>
[RegisterComponent, UnsavedComponent]
[Access(typeof(WGCyborgModuleSystem))]
public sealed partial class WGCyborgModulesComponent : Component
{
    /// <summary>The character playing it.</summary>
    [ViewVariables]
    public WGAugmentOwner Character;

    /// <summary>Whether its modules have gone in.</summary>
    [ViewVariables]
    public bool Fitted;
}
