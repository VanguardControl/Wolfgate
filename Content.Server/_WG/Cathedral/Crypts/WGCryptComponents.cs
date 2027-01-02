namespace Content.Server._WG.Cathedral.Crypts;

/// <summary>Whose words a recorder has.</summary>
public enum WGRecorderKind : byte
{
    /// <summary>One of those who walk the roads.</summary>
    Pilgrim,

    /// <summary>A ship that was lost this round.</summary>
    Ship,

    /// <summary>A player who joined the Choir this round.</summary>
    Joined,
}

/// <summary>A recorder off a shelf in the crypts. Used in the hand it plays its next line.</summary>
[RegisterComponent, Access(typeof(WGCryptBoxSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGRecorderComponent : Component
{
    [DataField]
    public WGRecorderKind Kind;

    /// <summary>The name on it.</summary>
    [ViewVariables]
    public string Whose = string.Empty;

    /// <summary>What is on it, and who said each.</summary>
    [ViewVariables]
    public readonly List<(string Who, string Line)> Lines = new();

    /// <summary>The line of the timetable that whoever is on it walks, and which of the six they are; -1 for a ship's or a player's.</summary>
    [ViewVariables]
    public int Walks = -1, Set = -1;

    /// <summary>The body of the player who is on it.</summary>
    [ViewVariables]
    public EntityUid? Body;

    /// <summary>Where on the crypts' level it was put, until somebody takes it.</summary>
    [ViewVariables]
    public Vector2i? Stands;

    /// <summary>How many lines have been played, and how many of them in a row beside whoever said them.</summary>
    [ViewVariables]
    public int Played, Heard;

    /// <summary>The breath in which it last had the player who is on it open their eyes.</summary>
    [ViewVariables]
    public long Opened = -1;

    /// <summary>When the line that is playing is over.</summary>
    [ViewVariables]
    public TimeSpan Next;
}

/// <summary>The recorder in the round room, which has been recording all this while.</summary>
[RegisterComponent, Access(typeof(WGLastRecorderSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGLastRecorderComponent : Component
{
    /// <summary>What is left to be played, and when the next of it is.</summary>
    [ViewVariables]
    public readonly Queue<(string Who, string Line)> Says = new();

    [ViewVariables]
    public TimeSpan Next;
}
