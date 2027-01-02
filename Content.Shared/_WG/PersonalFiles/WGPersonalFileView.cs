using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.PersonalFiles;

/// <summary>What everybody knows of a character in the round. It says nothing of where they are, how they are or who plays them.</summary>
/// <param name="Number">Their number in this round's register.</param>
/// <param name="FiledWith">The sides that hold what their player wrote.</param>
[Serializable, NetSerializable]
public sealed record WGPublicEntry(int Number, string Name, string Title, string Species, List<ProtoId<WGFileSidePrototype>> FiledWith);

/// <summary>A fact as a file states it. Whether it is true isn't said.</summary>
[Serializable, NetSerializable]
public sealed record WGFileFactLine(WGFileFact Fact, string Text);

/// <summary>An answered prompt.</summary>
[Serializable, NetSerializable]
public sealed record WGFileAnswer(ProtoId<WGFilePromptPrototype> Prompt, string Text);

/// <summary>An entry somebody else wrote, dated by the calendar of the side it is filed with.</summary>
/// <param name="Id">Its number in the database; 0 while it is being saved.</param>
/// <param name="State">Only told to the character's own player. Any other reader gets <see cref="WGFileEntryState.Kept"/>.</param>
[Serializable, NetSerializable]
public sealed record WGFileEntryView(
    int Id,
    WGFileEntryKind Kind,
    ProtoId<WGFileSidePrototype> Side,
    string Text,
    string AuthorName,
    string AuthorTitle,
    DateTime Date,
    WGFileEntryState State);

/// <summary>One part of a file in one side's copy, as somebody who may read it gets it. Never the Private part.</summary>
[Serializable, NetSerializable]
public sealed record WGFileView(
    WGPublicEntry Public,
    WGFileKind Kind,
    ProtoId<WGFileSidePrototype> Side,
    string FileNumber,
    List<WGFileAnswer> Answers,
    string Text,
    List<WGFileFactLine> Facts,
    List<WGFileEntryView> Entries);

/// <summary>What the emergency card shows.</summary>
[Serializable, NetSerializable]
public sealed record WGFileCard(WGPublicEntry Public, List<WGFileFactLine> Facts, List<WGFileAnswer> Answers);

/// <summary>How a wish about one's own file, or an entry in somebody's, went.</summary>
[Serializable, NetSerializable]
public enum WGPersonalFileResult : byte
{
    Done,

    /// <summary>Files, or entries in them, are switched off.</summary>
    Off,

    /// <summary>There is no such character, entry or file.</summary>
    NotFound,

    /// <summary>A guest's characters aren't saved.</summary>
    NotStored,

    /// <summary>Staff took away the player's right to write files.</summary>
    Locked,

    /// <summary>Asked too often.</summary>
    TooFast,

    /// <summary>The player has kept as many entries as a file holds, or enough was written in it this round.</summary>
    Full,

    /// <summary>The card doesn't open this part.</summary>
    NoAccess,

    /// <summary>The person it is about has to be asked first.</summary>
    Ask,

    /// <summary>Nobody writes in their own file.</summary>
    OwnFile,
    Empty,
    TooLong,

    /// <summary>The database failed.</summary>
    Failed,
}
