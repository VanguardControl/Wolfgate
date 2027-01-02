namespace Content.Server._WG.Psionics.Persistence;

/// <summary>
/// The saved character a body was spawned as. Only bodies with it are loaded and saved as psions. In a zone's file or through
/// a crossing a body only remembers whose it is, so the record is read again once its player gets in.
/// </summary>
[RegisterComponent, Access(typeof(WGPsionicPersistenceSystem))]
public sealed partial class WGPsionicCharacterComponent : Component
{
    /// <summary>The character's profile in the database.</summary>
    [DataField]
    public int ProfileId;

    /// <summary>
    /// Whether the saved record has been read into this body. Nothing is written before it is, so neither a spawn nor an old
    /// body of theirs can overwrite it.
    /// </summary>
    [ViewVariables]
    public bool Loaded;

    /// <summary>What the record said when it was last read into this body.</summary>
    [ViewVariables]
    public string? Said;

    /// <summary>True from the spawn, or from its player getting in, until the database has answered, whatever it said.</summary>
    [ViewVariables]
    public bool Reading;

    /// <summary>Set while psionics is taken for good, so the removal that follows writes nothing back.</summary>
    [ViewVariables]
    public bool Forgetting;
}
