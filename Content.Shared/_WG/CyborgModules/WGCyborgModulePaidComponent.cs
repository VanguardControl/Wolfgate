using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.CyborgModules;

/// <summary>
/// On a module a character bought and started this shift with. A saved ship keeps the module without the mark. Clients
/// only learn that it is there.
/// </summary>
[RegisterComponent, NetworkedComponent, UnsavedComponent]
public sealed partial class WGCyborgModulePaidComponent : Component
{
    [ViewVariables]
    public ProtoId<WGCyborgModulePrototype> Module;

    /// <summary>The player who owns it, null once their character gave it up or lost it.</summary>
    [ViewVariables]
    public NetUserId? User;

    /// <summary>The owner's character slot.</summary>
    [ViewVariables]
    public int Slot;

    /// <summary>The cyborg it was fitted to.</summary>
    [ViewVariables]
    public EntityUid Chassis;
}
