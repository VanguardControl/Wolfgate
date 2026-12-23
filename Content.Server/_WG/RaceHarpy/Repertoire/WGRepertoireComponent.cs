using Content.Shared._WG.RaceHarpy.Repertoire;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceHarpy.Repertoire;

/// <summary>Learns sounds by listening and makes them again. What was learned belongs to the player, not to this body.</summary>
[RegisterComponent, Access(typeof(WGRepertoireSystem))]
public sealed partial class WGRepertoireComponent : Component
{
    /// <summary>How many sounds a player can hold.</summary>
    [DataField]
    public int Slots = 6;

    /// <summary>How long it has to listen.</summary>
    [DataField]
    public TimeSpan ListenTime = TimeSpan.FromSeconds(3);

    /// <summary>How close it has to be to listen, in tiles.</summary>
    [DataField]
    public float Reach = 1.5f;

    /// <summary>The wait between two sounds.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(5);

    /// <summary>How near others have to be to see who made the sound, in tiles.</summary>
    [DataField]
    public float SeenRange = 3f;

    /// <summary>When it can make a sound again.</summary>
    [ViewVariables]
    public TimeSpan NextSound;

    /// <summary>The sound it is about to make, until its emote has gone through.</summary>
    [ViewVariables]
    public ProtoId<WGMimicSoundPrototype>? Making;
}