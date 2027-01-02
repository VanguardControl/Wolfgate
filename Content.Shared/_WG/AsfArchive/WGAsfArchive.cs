using Robust.Shared.Serialization;

namespace Content.Shared._WG.AsfArchive;

/// <summary>The limits on archived reports. The lengths are also the widths of the columns in the database.</summary>
public static class WGArchiveRules
{
    public const int MaxTitle = 80;
    public const int MaxText = 1000;
    public const int MaxName = 64;
    public const int MaxQuery = 40;

    /// <summary>Reports on one page of the window.</summary>
    public const int PerPage = 8;

    /// <summary>How many of the newest reports the archive shows. Older ones stay in the database.</summary>
    public const int Shown = 500;
}

[Serializable, NetSerializable]
public enum WGAsfArchiveUiKey : byte
{
    Key,
}

/// <summary>One report as readers see it.</summary>
[Serializable, NetSerializable]
public sealed record WGArchiveReport(int Id, string Title, string Text, string Author, int Round, DateTime Time);

/// <summary>What one viewer sees of the archive: a page of what was kept, and what still waits to be accepted.</summary>
[Serializable, NetSerializable]
public sealed class WGArchivePageMessage : BoundUserInterfaceMessage
{
    public List<WGArchiveReport> Reports = new();
    public int Page;
    public int Pages;
    public string Query = "";

    /// <summary>Reports nobody has accepted yet: all of them for an ASF member, a viewer's own for anybody else.</summary>
    public List<WGArchiveReport> Waiting = new();

    /// <summary>The viewer's own reports among the waiting ones, which somebody else has to accept.</summary>
    public HashSet<int> Own = new();

    /// <summary>Whether the viewer is an ASF member, who accepts reports.</summary>
    public bool Member;

    /// <summary>Whether the viewer's character can still file a report this round.</summary>
    public bool CanFile;

    /// <summary>Whether the kept reports are still being read from the database.</summary>
    public bool Loading;

    /// <summary>Whether there is a lore book page to go on to.</summary>
    public bool Lore;
}

/// <summary>Asks for a page of the archive, by a word in the title, text or author's name.</summary>
[Serializable, NetSerializable]
public sealed class WGArchiveBrowseMessage(int page, string query) : BoundUserInterfaceMessage
{
    public readonly int Page = page;
    public readonly string Query = query;
}

/// <summary>Files this round's report.</summary>
[Serializable, NetSerializable]
public sealed class WGArchiveFileMessage(string title, string text) : BoundUserInterfaceMessage
{
    public readonly string Title = title;
    public readonly string Text = text;
}

/// <summary>Accepts a waiting report into the archive, or turns it down.</summary>
[Serializable, NetSerializable]
public sealed class WGArchiveJudgeMessage(int id, bool accept) : BoundUserInterfaceMessage
{
    public readonly int Id = id;
    public readonly bool Accept = accept;
}

/// <summary>Opens the lore book on the page the records are kept beside.</summary>
[Serializable, NetSerializable]
public sealed class WGArchiveLoreMessage : BoundUserInterfaceMessage;
