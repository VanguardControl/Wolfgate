using System.Numerics;
using Content.Shared.Actions;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Cathedral.Sight;

/// <summary>On everybody on the Shard: they can shut their eyes there, and see it as it is sung.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGShutEyesComponent : Component
{
    /// <summary>Only players have it: nobody else's side may know of it.</summary>
    public override bool SendOnlyToOwner => true;

    [DataField, AutoNetworkedField]
    public bool Shut;

    /// <summary>They are of the Choir, or dead: it costs them nothing, and they see everyone.</summary>
    [DataField, AutoNetworkedField]
    public bool Theirs;

    /// <summary>The song doesn't carry to where they are. Shut eyes are only dark there.</summary>
    [DataField, AutoNetworkedField]
    public bool Quiet;

    /// <summary>They see it as it is sung, whatever their own eyes are worth.</summary>
    public bool Sees => Shut && !Quiet;

    [DataField, AutoNetworkedField]
    public EntityUid? Action;

    /// <summary>They have used the button before in this round, or never needed it: it has stopped glowing.</summary>
    [DataField, AutoNetworkedField]
    public bool Known;

    /// <summary>Where the place is that is kept for them, on the ground's map: their seat while they are in the nave, their grave anywhere else.</summary>
    [DataField, AutoNetworkedField]
    public Vector2? Place;

    /// <summary>The tile they have in the close, from the middle of the church, if their own name is on the Wall.</summary>
    [DataField, AutoNetworkedField]
    public Vector2i? Hollows;

    /// <summary>For whoever can't hold Drift: when their eyes open by themselves, and from when they can shut them again.</summary>
    [ViewVariables]
    public TimeSpan Opens, Rested;

    /// <summary>For whoever has them shut by nature: when they shut again, if something has made them look up.</summary>
    [ViewVariables]
    public TimeSpan? Glimpses;
}

/// <summary>Raised on somebody who shuts their eyes or opens them.</summary>
public sealed partial class WGCathedralShutEyesActionEvent : InstantActionEvent;
