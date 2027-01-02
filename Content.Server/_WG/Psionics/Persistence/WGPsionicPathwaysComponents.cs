using Content.Server.Database;
using Robust.Shared.Network;

namespace Content.Server._WG.Psionics.Persistence;

/// <summary>What somebody was: their saved character, whose it is and their record. Without a record they were never an Esper.</summary>
public sealed record WGPsionicMemory(int ProfileId, NetUserId? User, WolfgatePsion? Record);

/// <summary>A brain an Esper's pathways are burned into. Outside a body it holds on to what they were.</summary>
[RegisterComponent, Access(typeof(WGPsionicPathwaysSystem))]
public sealed partial class WGPsionicPathwaysComponent : Component
{
    [ViewVariables]
    public WGPsionicMemory? Kept;
}

/// <summary>
/// A body that will be an Esper again once the player it is waiting for is in it: a clone, or one whose brain was changed. A
/// machine's waits longer, until it is flesh. A body out of a file is read again, so it isn't saved.
/// </summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGPsionicPathwaysSystem))]
public sealed partial class WGPsionicAwaitedComponent : Component
{
    [ViewVariables]
    public WGPsionicMemory Memory = default!;

    /// <summary>The brain in it has none of their pathways, so every power has to be burned in again.</summary>
    [ViewVariables]
    public bool Fresh;

    /// <summary>Whether its player has been told that their gift sleeps in a machine.</summary>
    [ViewVariables]
    public bool Told;
}
