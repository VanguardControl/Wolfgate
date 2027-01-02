using Content.Shared._WG.Psionics.Lab;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Counters;

/// <summary>
/// A collar that makes the lab's interference for whoever wears it, and for nobody else. It behaves the same on anyone,
/// so it never gives an Esper away.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
[Access(typeof(SharedWGSuppressionCollarSystem))]
public sealed partial class WGSuppressionCollarComponent : Component
{
    [DataField, AutoNetworkedField]
    public WGEsperInterferenceLevel Level = WGEsperInterferenceLevel.Silence;

    /// <summary>A locked collar can't simply be taken off by its wearer. Anyone else still can.</summary>
    [DataField, AutoNetworkedField]
    public bool Locked = true;

    /// <summary>The controller it answers to. Not kept between rounds.</summary>
    [ViewVariables]
    public EntityUid? Controller;

    /// <summary>How long the wearer needs to work out of a locked one.</summary>
    [DataField]
    public TimeSpan StruggleTime = TimeSpan.FromMinutes(1);

    /// <summary>How long somebody else needs to change it by hand while it is worn.</summary>
    [DataField]
    public TimeSpan SetTime = TimeSpan.FromSeconds(2);

    /// <summary>Only an Esper hears it, and only the one who wears it.</summary>
    [DataField]
    public SoundSpecifier Whine = new SoundPathSpecifier("/Audio/Effects/inneranomaly.ogg",
        AudioParams.Default.WithVolume(-16f).WithPitchScale(1.9f).WithMaxDistance(3f));

    [DataField]
    public SoundSpecifier Click = new SoundPathSpecifier("/Audio/Machines/button.ogg", AudioParams.Default.WithVolume(-6f).WithMaxDistance(5f));
}

/// <summary>Sets every collar linked to it from a distance. Whoever holds it can use it.</summary>
[RegisterComponent]
[Access(typeof(SharedWGSuppressionCollarSystem))]
public sealed partial class WGCollarControllerComponent : Component
{
    [ViewVariables]
    public List<EntityUid> Collars = new();

    [DataField]
    public int Max = 4;

    /// <summary>How far it reaches, in tiles, on the same map.</summary>
    [DataField]
    public float Range = 60f;
}

[Serializable, NetSerializable]
public enum WGCollarVisuals : byte
{
    Level,
}

[Serializable, NetSerializable]
public enum WGCollarLayers : byte
{
    Light,
}

[Serializable, NetSerializable]
public enum WGCollarControllerUiKey : byte
{
    Key,
}

/// <summary>One linked collar. It says who wears it and never whether they are an Esper.</summary>
[Serializable, NetSerializable]
public readonly record struct WGCollarEntry(NetEntity Collar, string? Wearer, bool InRange, WGEsperInterferenceLevel Level, bool Locked);

[Serializable, NetSerializable]
public sealed class WGCollarControllerState(WGCollarEntry[] collars, int max) : BoundUserInterfaceState
{
    public readonly WGCollarEntry[] Collars = collars;
    public readonly int Max = max;
}

[Serializable, NetSerializable]
public sealed class WGCollarSetLevelMessage(NetEntity collar, WGEsperInterferenceLevel level) : BoundUserInterfaceMessage
{
    public readonly NetEntity Collar = collar;
    public readonly WGEsperInterferenceLevel Level = level;
}

[Serializable, NetSerializable]
public sealed class WGCollarSetLockMessage(NetEntity collar, bool locked) : BoundUserInterfaceMessage
{
    public readonly NetEntity Collar = collar;
    public readonly bool Locked = locked;
}

[Serializable, NetSerializable]
public sealed class WGCollarUnlinkMessage(NetEntity collar) : BoundUserInterfaceMessage
{
    public readonly NetEntity Collar = collar;
}

[Serializable, NetSerializable]
public sealed partial class WGCollarStruggleDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Somebody finishes changing a worn collar by hand: a new setting, or the lock if there is none.</summary>
[Serializable, NetSerializable]
public sealed partial class WGCollarSetDoAfterEvent : DoAfterEvent
{
    public WGEsperInterferenceLevel? Level;
    public bool Locked;

    public WGCollarSetDoAfterEvent(WGEsperInterferenceLevel? level, bool locked)
    {
        Level = level;
        Locked = locked;
    }

    public override DoAfterEvent Clone() => this;
}
