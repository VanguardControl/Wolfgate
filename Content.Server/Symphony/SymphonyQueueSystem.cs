using System;
using System.Net;
using System.Net.Http;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Content.Server._WG.JoinQueue;
using Content.Server.Administration.Logs;
using Content.Shared._WG.JoinQueue;
using Content.Shared.Database;
using Content.Shared.Symphony;
using Robust.Server.ServerStatus;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Network;

namespace Content.Server.Symphony;

/// <summary>
/// The join queue and the seats in the round for the SSymphony panel: who is waiting, letting one of them in past the
/// cap, and who never waits. Behind the admin API token.
/// </summary>
public sealed partial class SymphonyQueueSystem : EntitySystem
{
    /// <summary>GET answers how full the server and the round are and who is waiting.</summary>
    public const string QueuePath = "/symphony/queue";

    /// <summary>POST lets one waiting player in at once, or offers them a seat if they are in line for one.</summary>
    public const string AdmitPath = "/symphony/queue/admit";

    /// <summary>POST replaces the list of players who skip the queue.</summary>
    public const string SkipPath = "/symphony/queue/skip";

    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IStatusHost _statusHost = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private JoinQueueManager _queue = default!;
    [Dependency] private WGSeatSystem _seats = default!;

    public override void Initialize()
    {
        base.Initialize();
        _statusHost.AddHandler(HandleAsync);
    }

    // Runs on the status host's thread; the queue belongs to the main one.
    private async Task<bool> HandleAsync(IStatusHandlerContext context)
    {
        var path = context.Url.AbsolutePath;
        if (path is not (QueuePath or AdmitPath or SkipPath))
            return false;

        if (!await SymphonyApi.AuthorisedAsync(_cfg, context))
            return true;

        switch (path)
        {
            case QueuePath when context.RequestMethod == HttpMethod.Get:
                await context.RespondJsonAsync(await _tasks.OnMainThread(Snapshot));
                break;
            case AdmitPath when context.RequestMethod == HttpMethod.Post:
                await AdmitAsync(context);
                break;
            case SkipPath when context.RequestMethod == HttpMethod.Post:
                await SkipAsync(context);
                break;
            default:
                await context.RespondErrorAsync(HttpStatusCode.MethodNotAllowed);
                break;
        }

        return true;
    }

    private async Task AdmitAsync(IStatusHandlerContext context)
    {
        var body = await ReadAsync<AdmitBody>(context);
        if (body?.Actor is not { Length: > 0 } actor || !Guid.TryParse(body.UserId, out var user))
        {
            await context.RespondJsonAsync(new ErrorResponse { Error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        // Null when the player isn't waiting, so the panel can tell that from a build without this endpoint.
        var answer = await _tasks.OnMainThread(() => Admit(new NetUserId(user), actor) ? Snapshot() : null);
        if (answer == null)
            await context.RespondJsonAsync(new ErrorResponse { Error = "not_waiting" }, HttpStatusCode.NotFound);
        else
            await context.RespondJsonAsync(answer);
    }

    private async Task SkipAsync(IStatusHandlerContext context)
    {
        var body = await ReadAsync<SkipBody>(context);
        var users = new List<NetUserId>();
        foreach (var id in body?.Users ?? new List<string>())
        {
            // All or nothing: a list with one entry dropped would leave that player waiting for no visible reason.
            if (!Guid.TryParse(id, out var user))
            {
                body = null;
                break;
            }

            users.Add(new NetUserId(user));
        }

        if (body?.Users == null)
        {
            await context.RespondJsonAsync(new ErrorResponse { Error = "bad_request" }, HttpStatusCode.BadRequest);
            return;
        }

        await context.RespondJsonAsync(await _tasks.OnMainThread(() =>
        {
            _queue.SetSkippers(users);
            return new SkipResponse { SymphonyModule = SharedSymphony.ModuleVersion, Users = users.Count };
        }));
    }

    private static async Task<T?> ReadAsync<T>(IStatusHandlerContext context) where T : class
    {
        try
        {
            return await context.RequestBodyJsonAsync<T>();
        }
        catch (Exception)
        {
            // Not JSON, which the caller answers.
            return null;
        }
    }

    /// <summary>
    /// Lets a waiting player in for the panel user <paramref name="actor"/>, or offers them a seat if they are in line for
    /// one. False if they aren't waiting, or have an offer already.
    /// </summary>
    public bool Admit(NetUserId user, string actor)
    {
        if (_queue.LetIn(user, actor))
            _adminLog.Add(LogType.AdminCommands, LogImpact.Medium, $"{actor} let {user} in from the join queue from the panel");
        else if (_seats.LetIn(user, actor))
            _adminLog.Add(LogType.AdminCommands, LogImpact.Medium, $"{actor} offered {user} a seat in the round from the panel");
        else
            return false;

        return true;
    }

    public QueueResponse Snapshot()
    {
        var state = _queue.Snapshot();
        return new QueueResponse
        {
            SymphonyModule = SharedSymphony.ModuleVersion,
            Enabled = state.Enabled,
            Players = state.Players,
            Cap = state.Cap,
            Places = state.Places,
            MaxSize = state.MaxSize,
            HoldSeconds = state.HoldSeconds,
            Waiting = state.Waiting.ConvertAll(player => new WaitingEntry
            {
                UserId = $"{player.User}",
                Name = player.Name,
                Position = player.Position,
                WaitedSeconds = player.WaitedSeconds,
                EstimateSeconds = player.EstimateSeconds,
                Admin = player.Admin,
            }),
            Seats = SeatsNow(),
        };
    }

    private SeatsEntry? SeatsNow()
    {
        if (_seats.Snapshot() is not { } state)
            return null;

        return new SeatsEntry
        {
            Open = state.Seats,
            Taken = state.Used,
            Offered = state.Offers,
            Waiting = state.Waiting.ConvertAll(player => new SeatWaitingEntry
            {
                UserId = $"{player.User}",
                Name = player.Name,
                State = player.Status switch
                {
                    WGSeatStatus.Offered => "offered",
                    WGSeatStatus.Waiting => "waiting",
                    _ => "paused",
                },
                Position = player.Position,
                WaitedSeconds = player.WaitedSeconds,
                EstimateSeconds = player.EstimateSeconds,
                OfferSeconds = player.OfferSeconds,
                Watching = player.Watching,
                Admin = player.Admin,
            }),
        };
    }

    private sealed class AdmitBody
    {
        [JsonPropertyName("user_id")] public string? UserId { get; set; }
        [JsonPropertyName("actor")] public string? Actor { get; set; }
    }

    private sealed class SkipBody
    {
        [JsonPropertyName("users")] public List<string>? Users { get; set; }
    }

    private sealed class SkipResponse
    {
        [JsonPropertyName("symphony_module")] public int SymphonyModule { get; set; }
        [JsonPropertyName("users")] public int Users { get; set; }
    }

    private sealed class ErrorResponse
    {
        [JsonPropertyName("error")] public string Error { get; set; } = "";
    }

    public sealed class QueueResponse
    {
        [JsonPropertyName("symphony_module")] public int SymphonyModule { get; set; }
        [JsonPropertyName("enabled")] public bool Enabled { get; set; }

        /// <summary>Players the cap counts, without those waiting.</summary>
        [JsonPropertyName("players")] public int Players { get; set; }
        [JsonPropertyName("cap")] public int Cap { get; set; }

        /// <summary>Places taken, with those held for players who disconnected.</summary>
        [JsonPropertyName("places")] public int Places { get; set; }
        [JsonPropertyName("max_size")] public int MaxSize { get; set; }
        [JsonPropertyName("hold_seconds")] public int HoldSeconds { get; set; }

        /// <summary>The connected players who are waiting, in order.</summary>
        [JsonPropertyName("waiting")] public List<WaitingEntry> Waiting { get; set; } = new();

        /// <summary>The seats in the round, or null without a round or without seats.</summary>
        [JsonPropertyName("seats")] public SeatsEntry? Seats { get; set; }
    }

    public sealed class SeatsEntry
    {
        [JsonPropertyName("open")] public int Open { get; set; }

        /// <summary>Seats that are taken, held for someone or on offer.</summary>
        [JsonPropertyName("taken")] public int Taken { get; set; }
        [JsonPropertyName("offered")] public int Offered { get; set; }

        /// <summary>The connected players in line for a seat, in order, with those who let others go first.</summary>
        [JsonPropertyName("waiting")] public List<SeatWaitingEntry> Waiting { get; set; } = new();
    }

    public sealed class SeatWaitingEntry : WaitingEntry
    {
        /// <summary>"waiting" takes the next seat, "paused" is passed over until they are ready, "offered" has one to take.</summary>
        [JsonPropertyName("state")] public string State { get; set; } = "";

        /// <summary>What is left to take the seat on offer, or null without one.</summary>
        [JsonPropertyName("offer_seconds")] public int? OfferSeconds { get; set; }

        /// <summary>Whether they watch as a ghost; the others are in the lobby.</summary>
        [JsonPropertyName("watching")] public bool Watching { get; set; }
    }

    [Virtual]
    public class WaitingEntry
    {
        [JsonPropertyName("user_id")] public string UserId { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("position")] public int Position { get; set; }
        [JsonPropertyName("waited_seconds")] public int WaitedSeconds { get; set; }

        /// <summary>The expected wait, or null while it isn't known.</summary>
        [JsonPropertyName("estimate_seconds")] public int? EstimateSeconds { get; set; }
        [JsonPropertyName("admin")] public bool Admin { get; set; }
    }
}
