using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Psionics.Persistence;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;

namespace Content.Server._WG.Psionics.Academy;

/// <summary>
/// The register between rounds: read once when the server starts, then written as files change. A side server writes nothing,
/// and reads it again as people come aboard, for what the main server has put on it since.
/// </summary>
public sealed partial class WGEsperRegisterSystem
{
    private static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(30);

    private readonly HashSet<int> _unsaved = new();

    /// <summary>Files taken off the register that are still in the database.</summary>
    private readonly HashSet<int> _gone = new();

    /// <summary>The body each character came aboard in this round.</summary>
    private readonly Dictionary<int, EntityUid> _present = new();

    /// <summary>Whoever has come aboard and hasn't been looked up yet. Nobody who only came back to a body is among them.</summary>
    private readonly HashSet<int> _arrived = new();

    private Task _writes = Task.CompletedTask;
    private TimeSpan _nextSave;

    /// <summary>Whether the register has been read. Nothing goes on it before, so a number is never given out twice.</summary>
    public bool Ready { get; private set; }

    /// <summary>Whether a character is aboard this round.</summary>
    public bool Aboard(int id)
    {
        return _present.TryGetValue(id, out var body) && !TerminatingOrDeleted(body);
    }

    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _nextSave)
            return;

        _nextSave = _timing.CurTime + SaveInterval;
        SaveAll();
    }

    /// <summary>Reads every file, then greets whoever has come aboard.</summary>
    private async void ReadAll()
    {
        try
        {
            var rows = await _db.GetEsperFilesAsync();
            _files.Clear();
            foreach (var row in rows)
            {
                _files[row.ProfileId] = WGEsperFile.From(row);
            }

            Ready = true;
            Greet();
        }
        catch (Exception e)
        {
            Log.Error($"Reading the Espers' register threw: {e}");
        }
    }

    private void OnLoaded(ref WGPsionicCharacterLoadedEvent args)
    {
        _present[args.ProfileId] = args.Mob;
        if (args.Arrived)
            _arrived.Add(args.ProfileId);

        if (_side.IsSide)
            ReadAll();
        else if (Ready)
            Greet();
    }

    private void Greet()
    {
        foreach (var id in _arrived.ToList())
        {
            if (Aboard(id))
                Arrive(_present[id], id);
        }

        _arrived.Clear();
    }

    /// <summary>Somebody on the register has come aboard: their file learns their name, and they have their card.</summary>
    private void Arrive(EntityUid mob, int id)
    {
        if (Find(id) is not { } file)
            return;

        if (Describe(file, mob))
            Changed(file);

        var ev = new WGEsperArrivedEvent(mob, file);
        RaiseLocalEvent(ref ev);
    }

    private void OnRunLevel(GameRunLevelChangedEvent args)
    {
        if (args.New == GameRunLevel.PostRound)
            SaveAll();
    }

    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        SaveAll();
        _present.Clear();
        _arrived.Clear();
        _waiting.Clear();
        _blackouts.Clear();
        _charged.Clear();
        _rogue.Clear();
        _nextSave = TimeSpan.Zero;
    }

    /// <summary>Queues a write of every file that has changed, after the last one.</summary>
    public Task SaveAll()
    {
        if (_side.IsSide || !_cfg.GetCVar(WGPsionicPersistenceCVars.Persistence) || _unsaved.Count == 0 && _gone.Count == 0)
            return _writes;

        var rows = _unsaved.Where(_files.ContainsKey).Select(id => _files[id].Row()).ToList();
        var gone = _gone.ToList();
        _unsaved.Clear();
        _gone.Clear();
        return _writes = Write(_writes, rows, gone);
    }

    private async Task Write(Task previous, List<WolfgateEsperFile> rows, List<int> gone)
    {
        await previous;
        foreach (var id in gone)
        {
            await Write(id, null);
        }

        foreach (var row in rows)
        {
            await Write(row.ProfileId, row);
        }
    }

    /// <summary>Writes one file, or takes it out of the database. One that fails doesn't keep the others from being written.</summary>
    private async Task Write(int id, WolfgateEsperFile? row)
    {
        try
        {
            if (row == null)
                await _db.DeleteEsperFileAsync(id);
            // The character was deleted, and their file with them.
            else if (!await _db.SaveEsperFileAsync(row))
                _files.Remove(id);
        }
        catch (Exception e)
        {
            Log.Error($"Writing file {id} of the Espers' register threw: {e}");
        }
    }
}

/// <summary>Broadcast when somebody who is on the register has come aboard.</summary>
[ByRefEvent]
public readonly record struct WGEsperArrivedEvent(EntityUid Mob, WGEsperFile File);
