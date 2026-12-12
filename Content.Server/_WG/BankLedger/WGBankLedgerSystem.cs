using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Companies;
using Content.Server.Database;
using Content.Shared._WG.BankLedger;
using Content.Shared.GameTicking;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.BankLedger;

/// <summary>
/// Keeps each character's bank ledger (#1347). Every bank deposit and withdrawal is queued here and written to the
/// database in one batch every few seconds, never waited on by the game thread, and each character keeps only its
/// newest rows. Callers that know what a change was for open a <see cref="Reason"/> around it; anything else is a plain
/// deposit or withdrawal. The PDA asks for the newest rows, served from memory once loaded.
/// </summary>
public sealed partial class WGBankLedgerSystem : EntitySystem
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WGCompanySystem _companies = default!;
    [Dependency] private WGEconomyDumpSystem _dump = default!;

    /// <summary>Rows the PDA shows.</summary>
    public const int Shown = 25;

    /// <summary>Rows each character keeps in the database; older ones are deleted as new ones are written.</summary>
    public const int Kept = 200;

    private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan RequestCooldown = TimeSpan.FromSeconds(1);

    private readonly List<WGBankLedgerWrite> _queue = new();
    private readonly Dictionary<(Guid User, int Slot), List<WGBankLedgerRow>> _recent = new();
    private readonly Stack<(WGBankLedgerKind Kind, string Note)> _reasons = new();
    private readonly Dictionary<NetUserId, TimeSpan> _nextRequest = new();
    private TimeSpan _nextFlush;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGBankLedgerRequestEvent>(OnRequest);
        SubscribeNetworkEvent<WGBankLedgerAdminRequestEvent>(OnAdminRequest);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            Flush();
            _recent.Clear();
            _nextRequest.Clear();
        });
    }

    public override void Shutdown()
    {
        base.Shutdown();
        Flush();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextFlush)
            return;

        _nextFlush = _timing.CurTime + FlushInterval;
        Flush();
    }

    /// <summary>Labels the bank changes made until the scope is disposed, such as a ship purchase and the ship's name.</summary>
    public ReasonScope Reason(WGBankLedgerKind kind, string note = "")
    {
        _reasons.Push((kind, note));
        return new ReasonScope(this);
    }

    /// <summary>The label open now, kept by a change that is recorded only after an await.</summary>
    public (WGBankLedgerKind Kind, string Note)? CurrentReason()
    {
        return _reasons.TryPeek(out var reason) ? reason : null;
    }

    /// <summary>
    /// Queues a change to the bank account of the character in a player's slot, under the given label, else the one
    /// open now, else a plain deposit or withdrawal.
    /// </summary>
    public void Record(Guid user, int slot, long amount, long balanceAfter, (WGBankLedgerKind Kind, string Note)? label = null)
    {
        if (amount == 0)
            return;

        var (kind, note) = label ?? CurrentReason()
            ?? (amount > 0 ? WGBankLedgerKind.Deposit : WGBankLedgerKind.Withdrawal, string.Empty);
        var write = new WGBankLedgerWrite(user, slot, DateTime.UtcNow, kind, amount, balanceAfter, note);
        _queue.Add(write);
        _dump.Personal(write);

        if (_recent.TryGetValue((user, slot), out var recent))
        {
            recent.Insert(0, Row(write));
            if (recent.Count > Shown)
                recent.RemoveRange(Shown, recent.Count - Shown);
        }
    }

    /// <summary>Writes everything queued in one batch, without waiting for it.</summary>
    public void Flush()
    {
        if (_queue.Count == 0)
            return;

        var rows = _queue.ToList();
        _queue.Clear();
        _ = WriteAsync(rows);
    }

    /// <summary>Writes everything queued and waits for it, for tests and shutdown paths that need it stored.</summary>
    public Task FlushAsync()
    {
        var rows = _queue.ToList();
        _queue.Clear();
        return rows.Count == 0 ? Task.CompletedTask : WriteAsync(rows);
    }

    private async Task WriteAsync(List<WGBankLedgerWrite> rows)
    {
        try
        {
            await _db.AddBankLedgerAsync(rows, Kept);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to write {rows.Count} bank ledger rows: {e}");
        }
    }

    private void OnRequest(WGBankLedgerRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (_nextRequest.TryGetValue(session.UserId, out var next) && _timing.RealTime < next)
            return;

        _nextRequest[session.UserId] = _timing.RealTime + RequestCooldown;
        _ = SendLedger(session);
    }

    /// <summary>The played character's newest rows, loading them from the database the first time.</summary>
    public async Task<List<WGBankLedgerRow>?> GetRecent(ICommonSession session)
    {
        if (_companies.PlayedSlot(session) is not { } slot)
            return null;

        var key = (session.UserId.UserId, slot);
        if (_recent.TryGetValue(key, out var rows))
            return rows;

        List<WolfgateBankLedger> stored;
        try
        {
            stored = await _db.GetBankLedgerAsync(key.UserId, slot, Shown);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to read the bank ledger of {session.Name}: {e}");
            return null;
        }

        // Rows still waiting to be written are newer than anything stored.
        rows = _queue.Where(w => w.UserId == key.UserId && w.Slot == slot)
            .Reverse()
            .Select(Row)
            .Concat(stored.Select(s => new WGBankLedgerRow(s.Time, (WGBankLedgerKind) s.Kind, s.Amount, s.BalanceAfter, s.Note)))
            .Take(Shown)
            .ToList();
        _recent[key] = rows;
        return rows;
    }

    private async Task SendLedger(ICommonSession session)
    {
        if (await GetRecent(session) is not { } rows || session.Status == SessionStatus.Disconnected)
            return;

        RaiseNetworkEvent(new WGBankLedgerEvent(rows.ToList(), _companies.LedgerFor(session)), session.Channel);
    }

    private static WGBankLedgerRow Row(WGBankLedgerWrite write)
    {
        return new WGBankLedgerRow(write.Time, write.Kind, write.Amount, write.BalanceAfter, write.Note);
    }

    /// <summary>Ends a <see cref="Reason"/> when disposed.</summary>
    public readonly struct ReasonScope(WGBankLedgerSystem ledger) : IDisposable
    {
        public void Dispose()
        {
            ledger._reasons.TryPop(out _);
        }
    }
}
