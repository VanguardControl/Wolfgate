using Robust.Shared.GameStates;

namespace Content.Shared._WG.Psionics.Pair;

/// <summary>
/// Something an Esper has put in two places at once: the thing itself, and the place it might be as well. Whichever anybody
/// takes first is where it was.
/// </summary>
[RegisterComponent, NetworkedComponent, UnsavedComponent, AutoGenerateComponentState]
public sealed partial class WGPsionicPairedComponent : Component
{
    /// <summary>The other place.</summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid? Other;

    /// <summary>Whether this is only the look of it. The thing itself, and all it can do, is in the other place.</summary>
    [ViewVariables, AutoNetworkedField]
    public bool Echo;

    /// <summary>Whose thought holds it in two.</summary>
    [ViewVariables]
    public EntityUid Psion;

    [ViewVariables]
    public TimeSpan Until;
}
