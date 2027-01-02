namespace Content.Server._WG.Psionics.Persistence;

/// <summary>The saved character a body was spawned as. Only bodies with it are loaded and saved as psions.</summary>
[RegisterComponent, Access(typeof(WGPsionicPersistenceSystem))]
public sealed partial class WGPsionicCharacterComponent : Component
{
    /// <summary>The character's profile in the database.</summary>
    [ViewVariables]
    public int ProfileId;

    /// <summary>Whether the saved record has been read. Nothing is written before it is, so a spawn can't overwrite it.</summary>
    [ViewVariables]
    public bool Loaded;

    /// <summary>True from the spawn until the database has answered, whatever it said.</summary>
    [ViewVariables]
    public bool Reading;

    /// <summary>Set while psionics is taken for good, so the removal that follows writes nothing back.</summary>
    [ViewVariables]
    public bool Forgetting;
}
