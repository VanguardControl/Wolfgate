using Content.Shared._EinsteinEngines.Language;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.PersonalFiles;

/// <summary>Asks for the file of one of the player's own characters.</summary>
[Serializable, NetSerializable]
public sealed class WGPersonalFileRequestEvent(int slot, int request) : EntityEventArgs
{
    public readonly int Slot = slot;

    /// <summary>The client's number for it, which the answer carries. A slot can have another character by then.</summary>
    public readonly int Request = request;
}

/// <summary>The answer to <see cref="WGPersonalFileRequestEvent"/>. Nobody but the character's own player is sent this.</summary>
[Serializable, NetSerializable]
public sealed class WGPersonalFileEvent(
    int slot,
    WGPersonalFileResult result,
    WGPersonalFileData? file,
    bool locked,
    List<WGFileEntryView> entries,
    List<ProtoId<WGFileSidePrototype>> oldSides,
    Dictionary<ProtoId<SpeciesPrototype>, List<ProtoId<LanguagePrototype>>> spoken) : EntityEventArgs
{
    public readonly int Slot = slot;
    public readonly WGPersonalFileResult Result = result;

    /// <summary>The request it answers.</summary>
    public int Request;

    /// <summary>Null unless the result is <see cref="WGPersonalFileResult.Done"/>.</summary>
    public readonly WGPersonalFileData? File = file;

    /// <summary>Whether staff stopped this player from writing.</summary>
    public readonly bool Locked = locked;

    /// <summary>The entries kept and those to decide on, oldest first. Those of the round that is still running are left out.</summary>
    public readonly List<WGFileEntryView> Entries = entries;

    /// <summary>The sides the character was filed with in earlier rounds. They keep their copies.</summary>
    public readonly List<ProtoId<WGFileSidePrototype>> OldSides = oldSides;

    /// <summary>What each species speaks, which only the server knows. The creator can change the species before anything is saved.</summary>
    public readonly Dictionary<ProtoId<SpeciesPrototype>, List<ProtoId<LanguagePrototype>>> Spoken = spoken;
}

/// <summary>
/// Saves the file of one of the player's own characters. Sent after the character itself is, and the server waits for a new
/// character to be saved first.
/// </summary>
/// <param name="name">The character's name, so that a file overtaking its character isn't written to the one that was in the slot.</param>
[Serializable, NetSerializable]
public sealed class WGPersonalFileSaveEvent(int slot, string name, WGPersonalFileData file, int request) : EntityEventArgs
{
    public readonly int Slot = slot;
    public readonly string Name = name;
    public readonly WGPersonalFileData File = file;

    /// <summary>The client's number for it, which the answer carries.</summary>
    public readonly int Request = request;
}

/// <summary>
/// Whether a file was saved. Sent once the database has it. One that a newer file for the slot overtook gets no answer of its own.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGPersonalFileSavedEvent(int slot, WGPersonalFileResult result, int request) : EntityEventArgs
{
    public readonly int Slot = slot;
    public readonly WGPersonalFileResult Result = result;

    /// <summary>The <see cref="WGPersonalFileSaveEvent"/> it answers.</summary>
    public readonly int Request = request;
}

/// <summary>Keeps or drops an entry in the file of one of the player's own characters. A dropped one can't be kept again.</summary>
[Serializable, NetSerializable]
public sealed class WGPersonalFileDecideEvent(int entry, bool keep) : EntityEventArgs
{
    public readonly int Entry = entry;
    public readonly bool Keep = keep;
}

/// <summary>The answer to <see cref="WGPersonalFileDecideEvent"/>.</summary>
[Serializable, NetSerializable]
public sealed class WGPersonalFileDecidedEvent(int entry, bool keep, WGPersonalFileResult result) : EntityEventArgs
{
    public readonly int Entry = entry;
    public readonly bool Keep = keep;
    public readonly WGPersonalFileResult Result = result;
}
