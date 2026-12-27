using Content.Shared._WG.PlayerPanel;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.PersonalFiles;

/// <summary>The Files tab of the Player Panel: the files of all of a player's characters, and what happened to them.</summary>
[Serializable, NetSerializable]
public sealed class WGPersonalFilePanelData : WGPlayerPanelData
{
    public List<WGPersonalFilePanelCharacter> Characters = new();

    /// <summary>Whether the player can't write files.</summary>
    public bool Locked;

    /// <summary>The admin log about their files, newest first.</summary>
    public List<WGPlayerPanelLogEntry> History = new();
}

/// <summary>A character's file as staff see it.</summary>
/// <param name="PrivateHidden">Whether the Private part has something in it that staff aren't shown.</param>
[Serializable, NetSerializable]
public sealed record WGPersonalFilePanelCharacter(
    int ProfileId,
    int Slot,
    string Name,
    WGPersonalFileData File,
    bool PrivateHidden,
    List<WGPersonalFilePanelEntry> Entries);

/// <summary>An entry somebody wrote, with the account that did.</summary>
/// <param name="Written">When, in real time.</param>
[Serializable, NetSerializable]
public sealed record WGPersonalFilePanelEntry(
    int Id,
    WGFileEntryKind Kind,
    ProtoId<WGFileSidePrototype> Side,
    string Text,
    string Signed,
    string Account,
    DateTime Written,
    WGFileEntryState State,
    bool Forged);

/// <summary>The text to take out of a character's file.</summary>
[Serializable, NetSerializable]
public sealed class WGPersonalFileTextArgs(int profileId, WGFileTextRef text) : WGPlayerPanelArgs
{
    public readonly int ProfileId = profileId;
    public readonly WGFileTextRef Text = text;
}

/// <summary>The entry to take out or put back.</summary>
[Serializable, NetSerializable]
public sealed class WGPersonalFileEntryArgs(int entry) : WGPlayerPanelArgs
{
    public readonly int Entry = entry;
}
