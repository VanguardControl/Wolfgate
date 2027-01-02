using System.Linq;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Nave;

namespace Content.Server._WG.Cathedral.Memory;

/// <summary>What the Shard remembers of one round in the next, and how it is written down: a kind and a value to a line. Pure.</summary>
public sealed class WGCathedralMemory
{
    /// <summary>The most seats a round begins with filled, how many feasts are left for later, and how many faces and ships are kept.</summary>
    public const int MostSeats = 50, Feasts = 3, FacesKept = 3, ShipsKept = 6;

    /// <summary>Letters of a value that there is room for.</summary>
    public const int Longest = 128;

    /// <summary>How long it remembers.</summary>
    public static readonly TimeSpan Lasts = TimeSpan.FromDays(7);

    private const string BrokenKind = "chapel-broken", TurnedKind = "chapel-turned", PewsKind = "pews", FeastKind = "feast", FaceKind = "face", PrecentorKind = "precentor", ShipKind = "ship";

    /// <summary>Between who said it and what they said.</summary>
    public const string SaidKind = "said", Colon = ": ";

    /// <summary>The chapels that were broken as it ended, and those that were turned.</summary>
    public readonly List<WGCathedralChapelKind> Broken = new(), Turned = new();

    /// <summary>The feasts it kept, oldest first.</summary>
    public readonly List<string> Feast = new();

    /// <summary>The names of those the Shard knew by sight, the worst first.</summary>
    public readonly List<string> Faces = new();

    /// <summary>How many seats in the great church were filled.</summary>
    public int Pews = WGCathedralNave.AtFirst;

    /// <summary>Whose name was in the Precentor's collar.</summary>
    public string? Precentor;

    /// <summary>The last thing that was said before the altar or under it, and by whom.</summary>
    public (string Who, string Line)? Said;

    /// <summary>Ships that were left on it as it sank, and when that was.</summary>
    public readonly List<(string Name, string Date)> Ships = new();

    /// <summary>The seats that are filled when the next round begins: a quarter of what was over the ordinary number carries on.</summary>
    public int Seats => Math.Clamp(WGCathedralNave.AtFirst + (Pews - WGCathedralNave.AtFirst) / 4, WGCathedralNave.AtFirst, MostSeats);

    /// <summary>Reads what was written. Whatever makes no sense is passed over.</summary>
    public static WGCathedralMemory Read(IEnumerable<(string Kind, string Value)> marks)
    {
        var memory = new WGCathedralMemory();
        foreach (var (kind, value) in marks)
        {
            switch (kind)
            {
                case BrokenKind when Chapel(value) is { } chapel && !memory.Broken.Contains(chapel):
                    memory.Broken.Add(chapel);
                    break;
                case TurnedKind when Chapel(value) is { } chapel && !memory.Turned.Contains(chapel):
                    memory.Turned.Add(chapel);
                    break;
                case PewsKind when int.TryParse(value, out var pews):
                    memory.Pews = Math.Clamp(pews, 0, WGCathedralNave.Seats);
                    break;
                case FeastKind when value.Length > 0:
                    memory.Feast.Add(value);
                    break;
                case FaceKind when value.Length > 0 && memory.Faces.Count < FacesKept:
                    memory.Faces.Add(value);
                    break;
                case PrecentorKind when value.Length > 0:
                    memory.Precentor = value;
                    break;
                case ShipKind when value.LastIndexOf(Colon, StringComparison.Ordinal) is > 0 and var before && memory.Ships.Count < ShipsKept:
                    memory.Ships.Add((value[..before], value[(before + Colon.Length)..]));
                    break;
                case SaidKind when value.IndexOf(Colon, StringComparison.Ordinal) is > 0 and var colon:
                    memory.Said = (value[..colon], value[(colon + Colon.Length)..]);
                    break;
            }
        }

        return memory;
    }

    /// <summary>Writes it down.</summary>
    public List<(string Kind, string Value)> Write()
    {
        var marks = new List<(string, string)>();
        marks.AddRange(Broken.Select(chapel => (BrokenKind, chapel.ToString())));
        marks.AddRange(Turned.Select(chapel => (TurnedKind, chapel.ToString())));
        marks.AddRange(Feast.TakeLast(Feasts).Select(feast => (FeastKind, feast)));
        marks.AddRange(Faces.Take(FacesKept).Select(face => (FaceKind, face)));
        marks.AddRange(Ships.TakeLast(ShipsKept).Select(ship => (ShipKind, ship.Name + Colon + ship.Date)));
        marks.Add((PewsKind, Pews.ToString()));
        if (Precentor is { Length: > 0 } name)
            marks.Add((PrecentorKind, name));
        if (Said is { } said)
        {
            var line = said.Who + Colon + said.Line;
            marks.Add((SaidKind, line.Length > Longest ? line[..Longest] : line));
        }

        return marks;
    }

    private static WGCathedralChapelKind? Chapel(string value)
    {
        // Only by name: a number would be read as a chapel that isn't there.
        return Enum.GetNames<WGCathedralChapelKind>().Contains(value) ? Enum.Parse<WGCathedralChapelKind>(value) : null;
    }
}
