using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSynth.HelmLink;

/// <summary>A Synth plugged into a ship's helm. Its body stays in the chair; what it sees and works is the ship's.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGHelmLinkComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public EntityUid Helm;

    /// <summary>What the Synth looks through and moves about.</summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid Eye;

    [ViewVariables]
    public EntityUid? Action;

    /// <summary>Whether the body's own sight stops at walls, put back afterwards.</summary>
    [ViewVariables]
    public bool DrawFov = true;

    /// <summary>When the Synth is next told that its body is being hit.</summary>
    [ViewVariables]
    public TimeSpan NextHurt;
}

/// <summary>Come back from the ship into the body.</summary>
public sealed partial class WGHelmUnplugActionEvent : InstantActionEvent;

[Serializable, NetSerializable]
public sealed partial class WGHelmPlugDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class WGHelmUnplugDoAfterEvent : SimpleDoAfterEvent;
