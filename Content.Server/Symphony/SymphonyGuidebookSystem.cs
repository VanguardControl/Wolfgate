using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Web;
using Content.Server.Database;
using Content.Shared.Symphony;
using Robust.Server.ServerStatus;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Server.Symphony;

/// <summary>
/// What the SSymphony panel reads about the guidebook: daily reading totals per page, page votes per version of the
/// text, and the searches that found nothing. All read-only GETs behind the admin API token.
/// </summary>
public sealed class SymphonyGuidebookSystem : EntitySystem
{
    /// <summary>GET daily page totals: ?from=YYYY-MM-DD&amp;to=YYYY-MM-DD&amp;page=EntryId (page optional).</summary>
    public const string StatsPath = "/symphony/guidebook/stats";

    /// <summary>GET vote totals per page and text hash: ?page=EntryId (optional).</summary>
    public const string RatingsPath = "/symphony/guidebook/ratings";

    /// <summary>GET the most made searches that found nothing: ?from=YYYY-MM-DD&amp;to=YYYY-MM-DD&amp;limit=N.</summary>
    public const string MissesPath = "/symphony/guidebook/misses";

    /// <summary>Days a range covers when the panel gives none.</summary>
    public const int DefaultDays = 30;

    /// <summary>The longest range answered, in days.</summary>
    public const int MaxDays = 366;

    public const int DefaultMissLimit = 50;
    public const int MaxMissLimit = 500;

    private const string DayFormat = "yyyy-MM-dd";

    [Dependency] private IStatusHost _statusHost = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IServerDbManager _db = default!;

    public override void Initialize()
    {
        base.Initialize();
        _statusHost.AddHandler(HandleAsync);
    }

    // Runs on the status host's thread; the database calls start on the main thread.
    private async Task<bool> HandleAsync(IStatusHandlerContext context)
    {
        var path = context.Url.AbsolutePath;
        if (path != StatsPath && path != RatingsPath && path != MissesPath)
            return false;
        if (!await SymphonyApi.AuthorisedAsync(_cfg, context))
            return true;
        if (context.RequestMethod != HttpMethod.Get)
        {
            await context.RespondErrorAsync(HttpStatusCode.MethodNotAllowed);
            return true;
        }

        try
        {
            var query = HttpUtility.ParseQueryString(context.Url.Query);
            if (path == StatsPath)
                await RespondStats(context, query["from"], query["to"], query["page"]);
            else if (path == RatingsPath)
                await RespondRatings(context, query["page"]);
            else
                await RespondMisses(context, query["from"], query["to"], query["limit"]);
        }
        catch (Exception e)
        {
            Log.Error($"Guidebook endpoint {path} failed: {e}");
            await context.RespondErrorAsync(HttpStatusCode.InternalServerError);
        }

        return true;
    }

    private async Task RespondStats(IStatusHandlerContext context, string? fromText, string? toText, string? page)
    {
        if (!TryReadRange(fromText, toText, out var from, out var to, out var problem))
        {
            await Refuse(context, problem);
            return;
        }

        page = string.IsNullOrWhiteSpace(page) ? null : page.Trim();
        var rows = await await _tasks.OnMainThread(() => _db.GetGuidebookPageStatsAsync(from, to, page));
        var days = new JsonArray();
        foreach (var row in rows)
        {
            days.Add(new JsonObject
            {
                ["day"] = row.Day.ToString(DayFormat, CultureInfo.InvariantCulture),
                ["page"] = row.Page,
                ["views"] = row.Views,
                ["unique_players"] = row.UniquePlayers,
                ["seconds"] = row.Seconds,
            });
        }

        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["from"] = from.ToString(DayFormat, CultureInfo.InvariantCulture),
            ["to"] = to.ToString(DayFormat, CultureInfo.InvariantCulture),
            ["page"] = page,
            ["days"] = days,
        });
    }

    private async Task RespondRatings(IStatusHandlerContext context, string? page)
    {
        page = string.IsNullOrWhiteSpace(page) ? null : page.Trim();
        var totals = await await _tasks.OnMainThread(() => _db.GetGuidebookRatingTotalsAsync(page));
        var list = new JsonArray();
        foreach (var total in totals)
        {
            var reasons = new JsonObject();
            foreach (var (reason, count) in total.Reasons)
            {
                reasons[reason] = count;
            }

            list.Add(new JsonObject
            {
                ["page"] = total.Page,
                ["hash"] = total.PageHash,
                ["yes"] = total.Yes,
                ["no"] = total.No,
                ["reasons"] = reasons,
            });
        }

        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["page"] = page,
            ["ratings"] = list,
        });
    }

    private async Task RespondMisses(IStatusHandlerContext context, string? fromText, string? toText, string? limitText)
    {
        if (!TryReadRange(fromText, toText, out var from, out var to, out var problem))
        {
            await Refuse(context, problem);
            return;
        }

        var limit = DefaultMissLimit;
        if (!string.IsNullOrEmpty(limitText)
            && (!int.TryParse(limitText, NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit < 1 || limit > MaxMissLimit))
        {
            await Refuse(context, $"limit is a whole number from 1 to {MaxMissLimit}.");
            return;
        }

        var misses = await await _tasks.OnMainThread(() => _db.GetGuidebookSearchMissesAsync(from, to, limit));
        var list = new JsonArray();
        foreach (var miss in misses)
        {
            list.Add(new JsonObject { ["term"] = miss.Term, ["count"] = miss.Count });
        }

        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["from"] = from.ToString(DayFormat, CultureInfo.InvariantCulture),
            ["to"] = to.ToString(DayFormat, CultureInfo.InvariantCulture),
            ["misses"] = list,
        });
    }

    /// <summary>
    /// Reads a range of UTC days, both ends included. A missing end is today; a missing start is
    /// <see cref="DefaultDays"/> days before the end, the end included.
    /// </summary>
    public static bool TryReadRange(string? fromText, string? toText, out DateTime from, out DateTime to, out string problem)
    {
        from = default;
        problem = string.Empty;
        to = DateTime.SpecifyKind(DateTime.UtcNow.Date, DateTimeKind.Utc);

        if (!string.IsNullOrEmpty(toText) && !TryReadDay(toText, out to))
        {
            problem = "to is a day written YYYY-MM-DD.";
            return false;
        }

        from = to.AddDays(1 - DefaultDays);
        if (!string.IsNullOrEmpty(fromText) && !TryReadDay(fromText, out from))
        {
            problem = "from is a day written YYYY-MM-DD.";
            return false;
        }

        if (from > to)
        {
            problem = "from is after to.";
            return false;
        }

        if ((to - from).TotalDays >= MaxDays)
        {
            problem = $"The range is longer than {MaxDays} days.";
            return false;
        }

        return true;
    }

    private static bool TryReadDay(string text, out DateTime day)
    {
        if (!DateTime.TryParseExact(text, DayFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out day))
            return false;

        day = DateTime.SpecifyKind(day.Date, DateTimeKind.Utc);
        return true;
    }

    private static Task Refuse(IStatusHandlerContext context, string message)
    {
        return context.RespondJsonAsync(new JsonObject { ["error"] = "bad_request", ["message"] = message }, HttpStatusCode.BadRequest);
    }
}
