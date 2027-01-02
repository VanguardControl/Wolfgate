using Content.Shared._WG.Cathedral.People;

namespace Content.Server._WG.Cathedral.People;

/// <summary>Two people who pass each other at the same second of every turn, given as line numbers. At leaves strokes out.</summary>
public readonly record struct WGTimetableMeet(double At, int Caller, int Answerer);

/// <summary>Everyone who walks the Shard's roads and when, for as long as the world is there.</summary>
public sealed record WGCathedralTimetable
{
    /// <summary>The squads of beadles there are lines for, and how many walk in each.</summary>
    public const int Squads = 18, SquadSize = 5;

    /// <summary>The packs of hounds there are lines for, and how many run in each. They are numbered on from the squads.</summary>
    public const int Packs = 2, PackSize = 4;

    /// <summary>
    /// One line for each person: those who walk alone and in twos, then the files, then the beadles, then the hounds. At the
    /// end is every kept line once more, for whoever stays.
    /// </summary>
    public required WGTimetableLine[] Lines { get; init; }

    /// <summary>The first line of the first file. They follow each other, the pairs of each from the front.</summary>
    public required int Files { get; init; }

    /// <summary>The first beadle's line. From there on they go by squads, whoever carries the lantern first.</summary>
    public required int Beadles { get; init; }

    /// <summary>The first hound's line.</summary>
    public int Hounds => Beadles + Squads * SquadSize;

    /// <summary>The first of the lines that are walked by those who have stayed.</summary>
    public int Stays => Hounds + Packs * PackSize;

    /// <summary>Lines nobody walks, one of them for each visitor.</summary>
    public required WGTimetableLine[] Kept { get; init; }

    /// <summary>The spaces in the files where another pair would be, two to a file, and the first of them has a pair behind it.</summary>
    public required WGTimetableLine[] Gaps { get; init; }

    /// <summary>Everyone's meetings, by the time of the turn.</summary>
    public required WGTimetableMeet[] Meets { get; init; }

    /// <summary>Who says good evening to a line that nobody walks, by the time of the turn. The answerer is the number of the kept line.</summary>
    public required WGTimetableMeet[] Greets { get; init; }

    /// <summary>The squad or pack whose line this is, or -1.</summary>
    public int SquadOf(int line)
    {
        return line < Beadles || line >= Stays ? -1 : line < Hounds ? (line - Beadles) / SquadSize : Squads + (line - Hounds) / PackSize;
    }

    /// <summary>The first line of a squad, its lantern bearer's, or of a pack; the others' follow it.</summary>
    public int LineOf(int squad) => squad < Squads ? Beadles + squad * SquadSize : Hounds + (squad - Squads) * PackSize;

    /// <summary>Whether a squad's number is that of a pack.</summary>
    public static bool IsPack(int squad) => squad >= Squads;
}
