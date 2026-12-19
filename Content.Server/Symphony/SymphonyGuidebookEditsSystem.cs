using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Web;
using Content.Server._WG.Guidebook;
using Content.Server._WG.Guidebook.Editing;
using Content.Server.Database;
using Content.Shared.Symphony;
using Robust.Server.ServerStatus;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Server.Symphony;

/// <summary>
/// How the SSymphony panel reviews suggested guidebook page edits: it lists them by status, opens one with its text,
/// approves or rejects one through the same path the game uses, marks revisions merged once the bot's pull request
/// with them has merged, and lists the live revisions the bot builds that pull request from. Behind the admin API token.
/// </summary>
public sealed class SymphonyGuidebookEditsSystem : EntitySystem
{
    /// <summary>GET lists revisions: <c>?status=pending&amp;page=EntryId&amp;limit=100</c>, all optional.</summary>
    public const string RevisionsPath = "/symphony/guidebook/revisions";

    /// <summary>GET one revision with its text: <c>?id=1</c>.</summary>
    public const string RevisionPath = "/symphony/guidebook/revision";

    /// <summary>POST approves or rejects a revision.</summary>
    public const string DecidePath = "/symphony/guidebook/decide";

    /// <summary>POST marks revisions merged.</summary>
    public const string MergedPath = "/symphony/guidebook/merged";

    /// <summary>GET lists the live revisions with their text and authors.</summary>
    public const string LivePath = "/symphony/guidebook/live";

    private const int DefaultLimit = 100;
    private const int MaxLimit = 500;

    [Dependency] private IStatusHost _statusHost = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private WGGuideEditSystem _edits = default!;

    public override void Initialize()
    {
        base.Initialize();
        _statusHost.AddHandler(HandleAsync);
    }

    // Runs on the status host's thread; the work itself hops to the main thread.
    private async Task<bool> HandleAsync(IStatusHandlerContext context)
    {
        var path = context.Url.AbsolutePath;
        if (path != RevisionsPath && path != RevisionPath && path != DecidePath && path != MergedPath && path != LivePath)
            return false;
        if (!await SymphonyApi.AuthorisedAsync(_cfg, context))
            return true;

        var post = path == DecidePath || path == MergedPath;
        if (context.RequestMethod != (post ? HttpMethod.Post : HttpMethod.Get))
        {
            await context.RespondErrorAsync(HttpStatusCode.MethodNotAllowed);
            return true;
        }

        try
        {
            switch (path)
            {
                case RevisionsPath:
                    await RespondList(context);
                    break;
                case RevisionPath:
                    await RespondOne(context);
                    break;
                case DecidePath:
                    await RespondDecide(context);
                    break;
                case MergedPath:
                    await RespondMerged(context);
                    break;
                default:
                    await RespondLive(context);
                    break;
            }
        }
        catch (Exception e)
        {
            Log.Error($"Guidebook edits endpoint {path} failed: {e}");
            await context.RespondErrorAsync(HttpStatusCode.InternalServerError);
        }

        return true;
    }

    private async Task RespondList(IStatusHandlerContext context)
    {
        var query = HttpUtility.ParseQueryString(context.Url.Query);
        var status = query["status"];
        var page = query["page"];
        var limit = DefaultLimit;
        if (query["limit"] is { } rawLimit
            && (!int.TryParse(rawLimit, NumberStyles.Integer, CultureInfo.InvariantCulture, out limit) || limit <= 0))
        {
            await Refuse(context, HttpStatusCode.BadRequest, "bad_request", "limit must be a positive number.");
            return;
        }

        limit = Math.Min(limit, MaxLimit);
        var rows = await await _tasks.OnMainThread(() =>
            _db.GetGuidebookRevisionsAsync(string.IsNullOrEmpty(status) ? null : status, string.IsNullOrEmpty(page) ? null : page, limit));

        var list = new JsonArray();
        foreach (var row in rows)
        {
            list.Add(new JsonObject
            {
                ["id"] = row.Id,
                ["page"] = row.Page,
                ["author_user_id"] = row.AuthorUserId.ToString(),
                ["author_name"] = row.AuthorName,
                ["base_hash"] = row.BaseHash,
                ["summary"] = row.Summary,
                ["status"] = row.Status,
                ["reviewer_name"] = row.ReviewerName,
                ["created"] = Time(row.Created),
                ["reviewed"] = row.Reviewed is { } reviewed ? Time(reviewed) : null,
                ["live"] = row.Live,
            });
        }

        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["revisions"] = list,
        });
    }

    private async Task RespondOne(IStatusHandlerContext context)
    {
        var raw = HttpUtility.ParseQueryString(context.Url.Query)["id"];
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
        {
            await Refuse(context, HttpStatusCode.BadRequest, "bad_request", "Expected ?id=<revision number>.");
            return;
        }

        if (await await _tasks.OnMainThread(() => _edits.OpenForReviewAsync(id)) is not { } open)
        {
            await Refuse(context, HttpStatusCode.NotFound, "not_found", $"There is no revision #{id}.");
            return;
        }

        var rev = open.Revision;
        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["id"] = rev.Id,
            ["page"] = rev.Page,
            ["author_user_id"] = rev.AuthorUserId.ToString(),
            ["author_name"] = rev.AuthorName,
            ["base_hash"] = rev.BaseHash,
            ["text"] = rev.Text,
            ["summary"] = rev.Summary,
            ["status"] = rev.Status,
            ["reviewer_user_id"] = rev.ReviewerUserId?.ToString(),
            ["reviewer_name"] = rev.ReviewerName,
            ["review_note"] = rev.ReviewNote,
            ["created"] = Time(rev.Created),
            ["reviewed"] = rev.Reviewed is { } reviewed ? Time(reviewed) : null,
            ["live"] = rev.Live,
            ["shipped_hash"] = open.ShippedHash,
            ["stale"] = open.Stale,
        });
    }

    private async Task RespondDecide(IStatusHandlerContext context)
    {
        using var body = await ReadBody(context);
        if (body?.RootElement is not { ValueKind: JsonValueKind.Object } root
            || !root.TryGetProperty("id", out var idProp)
            || idProp.ValueKind != JsonValueKind.Number
            || !idProp.TryGetInt32(out var id)
            || !root.TryGetProperty("approve", out var approveProp)
            || approveProp.ValueKind is not (JsonValueKind.True or JsonValueKind.False)
            || !root.TryGetProperty("reviewer", out var reviewerProp)
            || reviewerProp.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(reviewerProp.GetString()))
        {
            await Refuse(context, HttpStatusCode.BadRequest, "bad_request",
                "Expected {\"id\": 1, \"approve\": true, \"reviewer\": \"name\", \"reviewer_user_id\": \"<uuid, optional>\", \"note\": \"optional\"}.");
            return;
        }

        Guid? reviewerId = null;
        if (root.TryGetProperty("reviewer_user_id", out var userProp) && userProp.ValueKind == JsonValueKind.String)
        {
            if (!Guid.TryParse(userProp.GetString(), out var parsed))
            {
                await Refuse(context, HttpStatusCode.BadRequest, "bad_request", "reviewer_user_id must be a user id.");
                return;
            }

            reviewerId = parsed;
        }

        var note = root.TryGetProperty("note", out var noteProp) && noteProp.ValueKind == JsonValueKind.String
            ? noteProp.GetString()
            : null;
        var approve = approveProp.GetBoolean();
        var reviewer = reviewerProp.GetString()!.Trim();

        var decision = await await _tasks.OnMainThread(() => _edits.DecideAsync(id, approve, reviewerId, reviewer, note));
        switch (decision.Outcome)
        {
            case WGGuideDecideOutcome.NotFound:
                await Refuse(context, HttpStatusCode.NotFound, "not_found", $"There is no revision #{id}.");
                return;
            case WGGuideDecideOutcome.Busy:
                await Refuse(context, HttpStatusCode.Conflict, "busy", $"Revision #{id} is being decided already.");
                return;
            case WGGuideDecideOutcome.Stale:
                await Refuse(context, HttpStatusCode.Conflict, "stale",
                    $"The page changed since revision #{id} was written. It is marked stale and can only be rejected.");
                return;
            case WGGuideDecideOutcome.WrongStatus:
                await Refuse(context, HttpStatusCode.Conflict, "wrong_status",
                    $"Revision #{id} is {decision.Status}, so it can't be {(approve ? "approved" : "rejected")}.");
                return;
        }

        Log.Info($"{reviewer} {(approve ? "approved" : "rejected")} guidebook edit #{id} from the panel");
        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["id"] = id,
            ["status"] = decision.Status,
            ["live"] = decision.Live,
        });
    }

    private async Task RespondMerged(IStatusHandlerContext context)
    {
        using var body = await ReadBody(context);
        var ids = new List<int>();
        if (body?.RootElement is not { ValueKind: JsonValueKind.Object } root
            || !root.TryGetProperty("ids", out var idsProp)
            || idsProp.ValueKind != JsonValueKind.Array
            || !ReadIds(idsProp, ids)
            || ids.Count == 0)
        {
            await Refuse(context, HttpStatusCode.BadRequest, "bad_request", "Expected {\"ids\": [1, 2], \"actor\": \"optional\"}.");
            return;
        }

        var actor = root.TryGetProperty("actor", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : null;
        var (merged, missing, retired) = await await _tasks.OnMainThread(() => _edits.MarkMergedAsync(ids));

        Log.Info($"{actor ?? "The panel"} marked guidebook edits {string.Join(", ", merged)} merged");
        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["merged"] = ToArray(merged),
            ["missing"] = ToArray(missing),
            ["retired"] = ToArray(retired),
        });
    }

    private async Task RespondLive(IStatusHandlerContext context)
    {
        var rows = await await _tasks.OnMainThread(() => LiveAsync());
        var list = new JsonArray();
        foreach (var (rev, status, authors) in rows)
        {
            var names = new JsonArray();
            foreach (var author in authors)
            {
                names.Add(new JsonObject { ["user_id"] = author.UserId.ToString(), ["name"] = author.Name });
            }

            list.Add(new JsonObject
            {
                ["id"] = rev.Id,
                ["page"] = rev.Page,
                ["base_hash"] = rev.BaseHash,
                ["status"] = status,
                ["text"] = rev.Text,
                ["authors"] = names,
            });
        }

        await context.RespondJsonAsync(new JsonObject
        {
            ["symphony_module"] = SharedSymphony.ModuleVersion,
            ["revisions"] = list,
        });
    }

    /// <summary>Each live revision with its status and the page's contributors.</summary>
    private async Task<List<(WGGuideLiveRevision Revision, string Status, List<WGGuideRevisionAuthor> Authors)>> LiveAsync()
    {
        var result = new List<(WGGuideLiveRevision, string, List<WGGuideRevisionAuthor>)>();
        foreach (var rev in await _db.GetGuidebookLiveRevisionsAsync())
        {
            var full = await _db.GetGuidebookRevisionAsync(rev.Id);
            result.Add((rev, full?.Status ?? string.Empty, await _edits.ContributorsAsync(rev.Page)));
        }

        return result;
    }

    private static bool ReadIds(JsonElement array, List<int> ids)
    {
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out var id))
                return false;

            ids.Add(id);
        }

        return true;
    }

    private static JsonArray ToArray(IEnumerable<int> ids)
    {
        var array = new JsonArray();
        foreach (var id in ids)
        {
            array.Add(JsonValue.Create(id));
        }

        return array;
    }

    private static string Time(DateTime time)
    {
        return DateTime.SpecifyKind(time, DateTimeKind.Utc).ToString("o", CultureInfo.InvariantCulture);
    }

    private static async Task<JsonDocument?> ReadBody(IStatusHandlerContext context)
    {
        try
        {
            return await JsonDocument.ParseAsync(context.RequestBody);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Task Refuse(IStatusHandlerContext context, HttpStatusCode code, string error, string message)
    {
        return context.RespondJsonAsync(new JsonObject { ["error"] = error, ["message"] = message }, code);
    }
}
