using System.Numerics;
using Content.Shared.Alert;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Echo;

/// <summary>A psion keeping a vigil over one person who has let them: which way that person is, and how they are. Sent only to the psion.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGPsionicVigilComponent : Component
{
    public override bool SendOnlyToOwner => true;

    /// <summary>Where they were last felt, in the world.</summary>
    [DataField, AutoNetworkedField]
    public Vector2 At;

    /// <summary>The map they are on. On another one there is no telling which way they are. In no file, where it may mean nothing.</summary>
    [ViewVariables, AutoNetworkedField]
    public MapId Map;

    [DataField, AutoNetworkedField]
    public WGPsionicVigilState State;

    /// <summary>What the psion knows them as.</summary>
    [DataField, AutoNetworkedField]
    public string Name = string.Empty;

    /// <summary>Who it is.</summary>
    [ViewVariables]
    public EntityUid Watched;
}

/// <summary>Somebody a psion is keeping a vigil over. They can end it from the alert whenever they like.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGPsionicWatchedOverComponent : Component
{
    [ViewVariables]
    public HashSet<EntityUid> By = new();
}

/// <summary>How somebody under a vigil is doing.</summary>
[Serializable, NetSerializable]
public enum WGPsionicVigilState : byte
{
    Well,
    Hurt,
    Dying,
    Dead,
}

/// <summary>Somebody ends every vigil kept over them.</summary>
public sealed partial class WGPsionicVigilAlertEvent : BaseAlertEvent;
