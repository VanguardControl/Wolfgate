using Content.Shared._WG.PersonalFiles;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PersonalFiles;

/// <summary>A character in this round's register: what everybody knows of them, and each side's copy of their file.</summary>
public sealed class WGRoundFile(int number, NetUserId user, int? slot)
{
    /// <summary>Their number in this round's register. It says nothing about the account.</summary>
    public readonly int Number = number;

    public readonly NetUserId User = user;

    /// <summary>The slot they are saved in, or null for a character that isn't saved or was deleted since.</summary>
    public int? Slot = slot;

    /// <summary>The number the slot had when they arrived. It has another one once they are deleted.</summary>
    public int Use;

    /// <summary>Their row in the database, once the file is loaded. It stays null for a character that isn't saved.</summary>
    public int? ProfileId;

    /// <summary>Whether what is saved has been read, or there is nothing to read.</summary>
    public bool Loaded;

    /// <summary>The body they last arrived in.</summary>
    public EntityUid Mob;

    /// <summary>
    /// What is known of them without their file: the name and job they arrived with, and what is true of them. A disguise put on or a
    /// card changed later doesn't show here.
    /// </summary>
    public WGFileSubject Subject = new();

    public WGPublicEntry Public => Subject.Public;

    /// <summary>The side they were filed with when they arrived, or null if nobody files their company.</summary>
    public ProtoId<WGFileSidePrototype>? Home;

    /// <summary>Every side they were filed with this round.</summary>
    public readonly HashSet<ProtoId<WGFileSidePrototype>> Homes = new();

    /// <summary>The sides the database knows they were filed with.</summary>
    public List<ProtoId<WGFileSidePrototype>> OldSides = new();

    /// <summary>What the player wrote, for the emergency card and for a side they join later in the round. Null until it is loaded, and if it couldn't be.</summary>
    public WGPersonalFileData? Card;

    /// <summary>The copy of each side that has one.</summary>
    public readonly Dictionary<ProtoId<WGFileSidePrototype>, WGSideCopy> Copies = new();

    /// <summary>Who in the round opened the file, oldest first. Ghosts and mentors are only in the admin log.</summary>
    public readonly List<WGFileOpening> Openings = new();

    /// <summary>The ghosts and mentors already logged.</summary>
    public readonly HashSet<(NetUserId Reader, WGFileKind Kind)> Watched = new();
}

/// <summary>One side's copy of a file for this round. Changing it changes nothing for the other sides or in the database.</summary>
public sealed class WGSideCopy
{
    /// <summary>What the player wrote, or null at a side that only holds entries of its own.</summary>
    public WGPersonalFileData? Written;

    /// <summary>What others wrote for this side: kept from earlier rounds or added in this one, oldest first.</summary>
    public readonly List<WGRoundEntry> Entries = new();
}

/// <summary>An entry in a side's copy.</summary>
public sealed class WGRoundEntry
{
    /// <summary>Its number in the database, 0 until it is saved.</summary>
    public int Id;

    /// <summary>Whether it is on its way to the database.</summary>
    public bool Saving;

    public required int RoundId;
    public required WGFileEntryKind Kind;
    public required ProtoId<WGFileSidePrototype> Side;
    public required string Text;

    /// <summary>Whoever signed it, as their ID card said.</summary>
    public required string AuthorName;
    public required string AuthorTitle;

    /// <summary>The account that wrote it, for staff.</summary>
    public NetUserId? Author;

    /// <summary>When it was written, in real UTC time.</summary>
    public required DateTime Time;

    /// <summary>It was forged, and is never offered to the player to keep.</summary>
    public bool Forged;
}

/// <summary>Somebody opened a part of a file, as their ID card named them.</summary>
public sealed record WGFileOpening(string Name, string Title, ProtoId<WGFileSidePrototype> Side, WGFileKind Kind, TimeSpan Time);
