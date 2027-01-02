using Content.Shared.Atmos;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Psionics.Lab;

/// <summary>
/// A bed with straps and a separate canopy. Lying down, buckling in and closing the canopy are three different things;
/// only somebody buckled in under a closed, intact canopy gets the shelter.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedWGMeditationChamberSystem))]
public sealed partial class WGMeditationChamberComponent : Component
{
    /// <summary>The canopy is down. Who is in the bed is the strap's business.</summary>
    [DataField, AutoNetworkedField]
    public bool Closed;

    [DataField]
    public float DriftReduction = 0.5f;

    /// <summary>The shell keeps Drift out on its own; shutting out noise as well takes a powered dock.</summary>
    [DataField]
    public bool SilenceNeedsPower = true;

    /// <summary>The least time between two moves of the canopy.</summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(0.6);

    [DataField]
    public SoundSpecifier? OpenSound = new SoundPathSpecifier("/Audio/Machines/windoor_open.ogg");

    [DataField]
    public SoundSpecifier? CloseSound = new SoundPathSpecifier("/Audio/Machines/windoor_open.ogg");

    /// <summary>The air the canopy closed on. Breathed only without power, and only if the room's is worse.</summary>
    [DataField]
    public GasMixture Air = new(200f);

    /// <summary>The collision layers taken off while the canopy is up.</summary>
    [DataField]
    public int Lowered;

    public TimeSpan Next;
}

/// <summary>On whoever is buckled in under a closed canopy. Nothing outside reaches them, and they reach nothing outside.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedWGMeditationChamberSystem))]
public sealed partial class WGChamberOccupantComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Chamber;
}

/// <summary>Raised on a chamber when its canopy moves or the bed's occupant changes.</summary>
[ByRefEvent]
public readonly record struct WGChamberChangedEvent(EntityUid? User);

[Serializable, NetSerializable]
public enum WGChamberVisuals : byte
{
    /// <summary>Bool: the canopy is down.</summary>
    Closed,
}

[Serializable, NetSerializable]
public enum WGChamberLayers : byte
{
    Pod,
    Strap,
    Canopy,
}
