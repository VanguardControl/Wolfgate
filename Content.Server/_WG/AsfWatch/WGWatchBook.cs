using System.Linq;
using Content.Shared._WG.AsfWatch;
using Robust.Shared.Localization;
using static Content.Shared._WG.AsfWatch.WGWatchOrder;

namespace Content.Server._WG.AsfWatch;

/// <summary>One record per station, discarded when that station goes away.</summary>
[RegisterComponent]
public sealed partial class WGWatchStationComponent : Component
{
    internal readonly WGWatchBook Book = new();
    internal int NextOfficer;
    internal bool EnvoyPresent;
#if DEBUG
    internal bool Exercise;
#endif
    internal TimeSpan? LostAt;
}

/// <summary>The dedicated watch desk retains ordinary radar activation.</summary>
[RegisterComponent]
public sealed partial class WGWatchTerminalComponent : Component;

/// <summary>A station-local officer number represents one spawned mind, never an ID card.</summary>
internal readonly record struct WGWatchOfficer(int Id, string Name, bool Envoy);

/// <summary>Server-only register. A single revision covers both sides of a transfer and the duty holder.</summary>
internal sealed class WGWatchBook
{
    internal sealed class Passage(int id, string ship)
    {
        internal readonly int Id = id;
        internal readonly string Ship = ship;
        internal bool Docked;
        internal string Report = "";
    }

    internal sealed class Traveller(int id, string name, int passage)
    {
        internal readonly int Id = id;
        internal readonly string Name = name;
        internal int Aboard = passage;
        internal int Lift;
        internal bool Missing;
        internal string From = "";
        internal string Last = "";
    }

    internal readonly Dictionary<int, Passage> Trips = new();
    internal readonly Dictionary<int, Traveller> Active = new();
    internal readonly List<WGWatchEntry> Log = new();
    internal WGWatchOfficer? Holder;
    internal WGWatchOfficer? Offered;
    internal TimeSpan Until;
    internal int Revision;
    private int _next;
    private bool _returned;

    private static string Stamp(TimeSpan now) => now.ToString(@"hh\:mm\:ss");
    private static bool Match(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
    private static bool Clean(string? text, int max) => !string.IsNullOrWhiteSpace(text) && text.Length <= max
        && !text.Any(c => char.IsControl(c) || c is '[' or ']' or '\u202e' or '\u202d');
    private static string Ref(Traveller p) => $"{p.Name} #{p.Id}";

    private void Note(TimeSpan now, string by, string action, string subject = "", string ship = "")
    {
        Revision++;
        var detail = Loc.GetString("wg-watch-log-" + action, ("subject", subject), ("ship", ship));
        var kind = action switch
        {
            "fix" => "fix",
            "note" => "note",
            "report" or "missing" or "seen" => "report",
            "file" or "add" or "close" or "dock" or "arrange" or "board" or "cancel" or "home" => "passage",
            _ => "watch",
        };
        Log.Add(new WGWatchEntry { Time = Stamp(now), Author = by, Detail = detail,
            Kind = Loc.GetString("wg-watch-entry-" + kind) });
        if (Log.Count > 200)
            Log.RemoveAt(0);
    }

    /// <summary>Only a real change publishes an update. A new holder never inherits the previous offer.</summary>
    internal void Maintain(TimeSpan now, bool lost, bool cancel)
    {
        if (lost && Holder is { } old)
        {
            Holder = null;
            Note(now, old.Name, "vacant");
        }
        if (Offered is { } offer && (cancel || now >= Until))
        {
            Offered = null;
            Note(now, offer.Name, "expired");
        }
    }

    /// <summary>Validate the caller and every affected row before making any change.</summary>
    internal string? Apply(WGWatchOfficer who, WGWatchRequest r, TimeSpan now, bool envoyPresent,
        WGWatchOfficer? candidate = null)
    {
        const string denied = "wg-watch-denied";
        const string stale = "wg-watch-stale";
        const string invalid = "wg-watch-invalid";
        if (who.Id <= 0 || r.Revision != Revision)
            return stale;
        var mine = Holder?.Id == who.Id;
        switch (r.Order)
        {
            case TakeWatch:
                if (mine || !who.Envoy && (Holder != null || envoyPresent))
                    return denied;
                Holder = who;
                Offered = null;
                Note(now, who.Name, who.Envoy ? "take" : "provisional");
                return null;
            case StandDown:
            case Relieve:
                if (Holder is not { } old || (r.Order == StandDown ? !mine : !who.Envoy))
                    return denied;
                Holder = Offered = null;
                Note(now, who.Name, "stand", old.Name);
                return null;
            case Offer:
                if (!who.Envoy || candidate is not { } target || target.Id <= 0 || r.Id != target.Id ||
                    target.Id == who.Id || target.Id == Holder?.Id)
                    return denied;
                Offered = target;
                Until = now + TimeSpan.FromSeconds(45);
                Note(now, who.Name, "offer", target.Name);
                return null;
            case Withdraw:
                if (Offered == null || (!who.Envoy && Offered?.Id != who.Id))
                    return denied;
                Offered = null;
                Note(now, who.Name, "withdraw");
                return null;
            case Accept:
                if (Offered?.Id != who.Id || now >= Until || !envoyPresent)
                    return denied;
                Holder = who;
                Offered = null;
                Note(now, who.Name, "accept");
                return null;
        }
        if (!mine && !who.Envoy)
            return denied;

        if (r.Order is Sign or Fix)
        {
            if (!Clean(r.Text, 100))
                return invalid;
            Note(now, who.Name, r.Order == Sign ? "note" : "fix", r.Text.Trim());
            return null;
        }

        if (r.Order is File or Add)
        {
            if (r.Names == null || r.Names.Length > 640)
                return invalid;
            var names = string.IsNullOrWhiteSpace(r.Names)
                ? Array.Empty<string>()
                : r.Names.Split(',', StringSplitOptions.TrimEntries);
            if (names.Any(n => !Clean(n, 28)))
                return invalid;
            if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length ||
                Active.Values.Any(p => names.Contains(p.Name, StringComparer.OrdinalIgnoreCase)))
                return "wg-watch-duplicate";
            Passage trip;
            if (r.Order == File)
            {
                if (!Clean(r.Text, 28) || Trips.Values.Any(t => Match(t.Ship, r.Text.Trim())))
                    return "wg-watch-ship-error";
                trip = new Passage(++_next, r.Text.Trim());
                Trips.Add(trip.Id, trip);
            }
            else
            {
                if (names.Length == 0 || !Trips.TryGetValue(r.Id, out var existing) || existing.Docked)
                    return invalid;
                trip = existing;
            }
            foreach (var name in names)
            {
                var person = new Traveller(++_next, name, trip.Id);
                Active.Add(person.Id, person);
            }
            Note(now, who.Name, r.Order == File ? "file" : "add", string.Join(", ", names), trip.Ship);
            return null;
        }

        if (r.Order is Dock or Report or Close)
        {
            if (!Trips.TryGetValue(r.Id, out var vessel))
                return stale;
            if (r.Order == Close)
            {
                if (Active.Values.Any(p => p.Aboard == r.Id || p.Lift == r.Id))
                    return "wg-watch-still-out";
                Trips.Remove(r.Id);
                Note(now, who.Name, "close", "", vessel.Ship);
            }
            else if (r.Order == Dock)
            {
                if (vessel.Docked)
                    return invalid;
                vessel.Docked = true;
                foreach (var p in Active.Values.Where(p => p.Lift == vessel.Id))
                    p.Lift = 0;
                Note(now, who.Name, "dock", "", vessel.Ship);
            }
            else
            {
                if (!Clean(r.Text, 80))
                    return invalid;
                vessel.Report = $"{Stamp(now)}  {who.Name} · {r.Text.Trim()}";
                Note(now, who.Name, "report", r.Text.Trim(), vessel.Ship);
            }
            return null;
        }

        if (!Active.TryGetValue(r.Id, out var personRow) || !Trips.TryGetValue(personRow.Aboard, out var from))
            return stale;
        var pName = Ref(personRow);
        switch (r.Order)
        {
            case Arrange:
                if (personRow.Missing || personRow.Lift != 0 || from.Id == r.To ||
                    !Trips.TryGetValue(r.To, out var to) || to.Docked)
                    return invalid;
                personRow.Lift = to.Id;
                Note(now, who.Name, "arrange", pName, to.Ship);
                break;
            case Board:
                if (personRow.Missing || personRow.Lift != r.To ||
                    !Trips.TryGetValue(r.To, out var destination) || destination.Docked)
                    return invalid;
                personRow.From = from.Ship;
                personRow.Aboard = destination.Id;
                personRow.Lift = 0;
                personRow.Last = $"{Stamp(now)}  {who.Name}";
                Note(now, who.Name, "board", pName, $"{from.Ship} → {destination.Ship}");
                break;
            case Cancel:
                if (personRow.Lift == 0)
                    return invalid;
                personRow.Lift = 0;
                Note(now, who.Name, "cancel", pName, from.Ship);
                break;
            case Missing:
            case Sighted:
                if (personRow.Missing == (r.Order == Missing))
                    return invalid;
                personRow.Missing = r.Order == Missing;
                personRow.Lift = 0;
                personRow.Last = $"{Stamp(now)}  {who.Name}";
                Note(now, who.Name, personRow.Missing ? "missing" : "seen", pName, from.Ship);
                break;
            case Home:
                Active.Remove(personRow.Id);
                _returned = true;
                Note(now, who.Name, "home", pName, from.Ship);
                break;
            default:
                return invalid;
        }
        return null;
    }

    /// <summary>Never send the roster or its counts to someone waiting for the watch.</summary>
    internal WGWatchState View(WGWatchOfficer who, bool envoyPresent, int selected = 0,
        int page = 0, int crewPage = 0, string query = "")
    {
        var mine = Holder?.Id == who.Id;
        var state = new WGWatchState
        {
            Revision = Revision, Holder = Holder?.Name ?? "", OnWatch = mine, Envoy = who.Envoy,
            CanClaim = !mine && (who.Envoy || Holder == null && !envoyPresent),
            CanEdit = mine || who.Envoy, Invited = Offered?.Id == who.Id,
            Offer = who.Envoy ? Offered?.Name ?? "" : "",
        };
        if (!state.CanEdit)
            return state;
        state.Outstanding = Active.Count;
        state.AllHome = _returned && Active.Count == 0;
        state.Missing = Active.Values.Count(p => p.Missing);
        state.Query = Clean(query, 32) ? query.Trim() : "";
        state.Writer = who.Name;
        state.PassageCount = Trips.Count;
        state.Journal = Log.ToArray();
        var byShip = Active.Values.ToLookup(t => t.Aboard);
        bool Matches(string s) => s.Contains(state.Query, StringComparison.OrdinalIgnoreCase);
        var rows = Trips.Values.Where(t => Matches(t.Ship) || byShip[t.Id].Any(p => Matches(p.Name)))
            .Select(t => new WGWatchPassage
            {
                Id = t.Id, Ship = t.Ship, Count = byShip[t.Id].Count(), Docked = t.Docked,
                Missing = byShip[t.Id].Count(p => p.Missing), Report = t.Report,
            }).OrderByDescending(t => t.Missing).ThenBy(t => t.Id).ToArray();
        state.Pages = Math.Max(1, (rows.Length + WGWatchState.ShipsPerPage - 1) / WGWatchState.ShipsPerPage);
        state.Page = Math.Clamp(page, 0, state.Pages - 1);
        state.Ships = rows.Skip(state.Page * WGWatchState.ShipsPerPage).Take(WGWatchState.ShipsPerPage).ToArray();
        state.Current = rows.FirstOrDefault(t => t.Id == selected) ?? state.Ships.FirstOrDefault();
        if (state.Current is not { } current)
            return state;

        var people = byShip[current.Id].Where(t => Matches(current.Ship) || Matches(t.Name))
            .OrderByDescending(t => t.Missing).ThenBy(t => t.Id).ToArray();
        state.CrewPages = Math.Max(1, (people.Length + WGWatchState.PeoplePerPage - 1) / WGWatchState.PeoplePerPage);
        state.CrewPage = Math.Clamp(crewPage, 0, state.CrewPages - 1);
        state.People = people.Skip(state.CrewPage * WGWatchState.PeoplePerPage).Take(WGWatchState.PeoplePerPage)
            .Select(t => new WGWatchLamp
            {
                Id = t.Id, Name = t.Name, Missing = t.Missing, From = t.From, Last = t.Last,
                LiftId = t.Lift, Lift = Trips.TryGetValue(t.Lift, out var dest) ? dest.Ship : "",
            }).ToArray();
        return state;
    }
}
