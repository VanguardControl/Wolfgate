using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Shared._WG.Dials;
using Content.Shared.Database;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Reflection;

namespace Content.Server._WG.Dials;

/// <summary>Raised when a dial was turned, also when the changes kept in the database are put back at the start.</summary>
[ByRefEvent]
public readonly record struct WGDialTurnedEvent(WGDial Dial);

/// <summary>What became of a request to turn dials: nothing if there are refusals, by dial.</summary>
public sealed record WGDialResult(IReadOnlyDictionary<string, string> Refusals, IReadOnlyList<WolfgateDialChange> Changes)
{
    public bool Ok => Refusals.Count == 0;
}

/// <summary>
/// Finds every setting marked as a dial and turns them for staff. Only what staff changed is kept, in the database and for
/// each server by itself, so an update brings new defaults without undoing anybody's work. Every change is written down
/// with who made it and what it was before.
/// </summary>
public sealed partial class WGDialSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IReflectionManager _reflection = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private ServerDbEntryManager _entry = default!;

    private const BindingFlags Members = BindingFlags.Public | BindingFlags.Instance;
    private static readonly TimeSpan AskAgain = TimeSpan.FromSeconds(10);

    private readonly SortedDictionary<string, WGDial> _dials = new(StringComparer.Ordinal);

    /// <summary>One request at a time, so each sees what the one before it left.</summary>
    private readonly SemaphoreSlim _one = new(1, 1);

    private readonly CancellationTokenSource _stopped = new();
    private int _server;

    /// <summary>Whether the changes kept in the database are in force. Until then none can be made.</summary>
    public bool Loaded { get; private set; }

    /// <summary>Every dial, by id.</summary>
    public IReadOnlyDictionary<string, WGDial> Dials => _dials;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        FindCVars();
        FindPrototypes();
        _ = Start();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _stopped.Cancel();
    }

    private void FindCVars()
    {
        foreach (var type in _reflection.FindTypesWithAttribute<CVarDefsAttribute>())
        {
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (field.GetCustomAttribute<WGDialAttribute>() is not { } about || field.GetValue(null) is not CVarDef def)
                    continue;

                if (WGDial.Holds(_cfg.GetCVarType(def.Name)))
                    Add(new WGCVarDial(_cfg, def, about));
                else
                    Log.Error($"{def.Name} can't be a dial: it holds a {_cfg.GetCVarType(def.Name).Name}.");
            }
        }
    }

    private void FindPrototypes()
    {
        foreach (var type in _proto.EnumeratePrototypeKinds())
        {
            var members = type.GetMembers(Members)
                .Select(member => (Member: member, About: member.GetCustomAttribute<WGDialAttribute>()))
                .Where(found => found.About != null)
                .ToList();
            if (members.Count == 0 || !_proto.TryGetKindFrom(type, out var kind))
                continue;

            foreach (var (member, about) in members)
            {
                var holds = member is FieldInfo field ? field.FieldType : ((PropertyInfo) member).PropertyType;
                if (!WGDial.Holds(holds))
                {
                    Log.Error($"{type.Name}.{member.Name} can't be a dial: it holds a {holds.Name}.");
                    continue;
                }

                foreach (var prototype in _proto.EnumeratePrototypes(type))
                {
                    Add(new WGPrototypeDial(Loc, kind, prototype, member, holds, about!));
                }
            }
        }
    }

    private void Add(WGDial dial) => _dials[dial.Id] = dial;

    /// <summary>A reload makes the prototypes anew, so their dials start over from what the files say now.</summary>
    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        var settings = _dials.Values.OfType<WGPrototypeDial>()
            .Where(dial => dial.Setting != null)
            .ToDictionary(dial => dial.Id, dial => dial.Setting!);
        foreach (var id in _dials.Values.OfType<WGPrototypeDial>().Select(dial => dial.Id).ToList())
        {
            _dials.Remove(id);
        }

        FindPrototypes();
        foreach (var (id, setting) in settings)
        {
            PutBack(id, setting);
        }
    }

    private async Task Start()
    {
        while (!_stopped.IsCancellationRequested)
        {
            try
            {
                _server = (await _entry.ServerEntity).Id;
                await Load();
                return;
            }
            catch (Exception e)
            {
                Log.Error($"Could not read what staff changed, so every setting is at its default. Trying again in {AskAgain.TotalSeconds:0} seconds: {e}");
            }

            await Task.Delay(AskAgain);
        }
    }

    /// <summary>Puts the changes kept in the database in force.</summary>
    public async Task Load()
    {
        var kept = await _db.GetDialsAsync(_server, _stopped.Token);
        if (_stopped.IsCancellationRequested)
            return;

        foreach (var row in kept)
        {
            PutBack(row.Dial, new WGDialSetting(row.Value, row.ChangedBy, row.ChangedAt));
        }

        Loaded = true;
        Log.Info($"{_dials.Count} dials, {kept.Count} of them changed by staff.");
    }

    /// <summary>
    /// A change to something this build no longer has, or no longer allows, stays in the database and does nothing: an
    /// older build may be put back.
    /// </summary>
    private void PutBack(string id, WGDialSetting setting)
    {
        if (!_dials.TryGetValue(id, out var dial))
        {
            Log.Warning($"There is no dial {id} any more. {setting.By} had set it to \"{setting.Value}\".");
            return;
        }

        if (!dial.TryParse(setting.Value, out _, out var refusal))
        {
            Log.Warning($"{id} stays at its default: {setting.By} had set it to \"{setting.Value}\". {refusal}");
            return;
        }

        Turn(dial, setting);
    }

    private void Turn(WGDial dial, WGDialSetting? setting)
    {
        dial.Setting = setting;
        try
        {
            dial.Turn(setting?.Value ?? dial.Default);
            var ev = new WGDialTurnedEvent(dial);
            RaiseLocalEvent(ref ev);
        }
        catch (Exception e)
        {
            // Whoever listens to one setting must not keep the others from being set.
            Log.Error($"Something went wrong when {dial.Id} was set to \"{setting?.Value ?? dial.Default}\": {e}");
        }
    }

    /// <summary>
    /// Turns dials for somebody, all of them or, if one can't be what was asked, none. A value of null means back to the
    /// default. A dial that is that already is left out. Call it on the main thread.
    /// </summary>
    public async Task<WGDialResult> Change(IReadOnlyList<(string Dial, string? Value)> wanted, string by, string note = "")
    {
        await _one.WaitAsync(_stopped.Token);
        try
        {
            var refusals = new Dictionary<string, string>();
            var changes = new List<WolfgateDialChange>();
            foreach (var (id, value) in wanted)
            {
                if (!Loaded)
                    refusals[id] = Loc.GetString("wg-dial-refused-loading");
                else if (!_dials.TryGetValue(id, out var dial))
                    refusals[id] = Loc.GetString("wg-dial-refused-unknown", ("dial", id));
                else if (value != null && !dial.TryParse(value, out _, out var refusal))
                    refusals[id] = refusal;
                else if (changes.Any(change => change.Dial == id))
                    refusals[id] = Loc.GetString("wg-dial-refused-twice");
                else if (Clean(dial, value) is var clean && clean != dial.Setting?.Value)
                    changes.Add(new WolfgateDialChange
                    {
                        ServerId = _server,
                        Dial = id,
                        OldValue = dial.Setting?.Value,
                        NewValue = clean,
                        ChangedBy = Cut(by, 128),
                        ChangedAt = DateTime.UtcNow,
                        Note = Cut(note, 300),
                    });
            }

            if (refusals.Count > 0)
                return new WGDialResult(refusals, Array.Empty<WolfgateDialChange>());

            if (changes.Count == 0)
                return new WGDialResult(refusals, changes);

            // Kept first and turned after, so nothing is in force that the next start wouldn't know of.
            await _db.SetDialsAsync(changes, _stopped.Token);
            foreach (var change in changes)
            {
                // A reload of the prototypes in the meantime may have taken the dial away.
                if (_dials.TryGetValue(change.Dial, out var dial))
                    Turn(dial, change.NewValue == null ? null : new WGDialSetting(change.NewValue, change.ChangedBy, change.ChangedAt));

                _adminLog.Add(LogType.AdminCommands, LogImpact.High,
                    $"{by} set the dial {change.Dial} to {change.NewValue ?? "its default"} (was {change.OldValue ?? "its default"})");
            }

            return new WGDialResult(refusals, changes);
        }
        finally
        {
            _one.Release();
        }
    }

    /// <summary>Sets a dial back to what it was before a change. Null if there is no such change.</summary>
    public async Task<WGDialResult?> Undo(int change, string by)
    {
        if (await _db.GetDialChangeAsync(_server, change, _stopped.Token) is not { } made)
            return null;

        return await Change(new[] { (made.Dial, made.OldValue) }, by, Loc.GetString("wg-dial-undo-note", ("id", change)));
    }

    /// <summary>Changes made on this server, the newest first.</summary>
    /// <param name="dial">Only those of one dial.</param>
    /// <param name="before">Only those older than this one, for the next page.</param>
    public Task<List<WolfgateDialChange>> History(string? dial, int? before, int limit)
    {
        return _db.GetDialChangesAsync(_server, dial, before, limit, _stopped.Token);
    }

    /// <summary>The way a value is written down, so that 1.0 and 1 are the same.</summary>
    private static string? Clean(WGDial dial, string? value)
    {
        return value != null && dial.TryParse(value, out var parsed, out _) ? WGDial.Text(parsed) : null;
    }

    private static string Cut(string text, int most) => text.Length <= most ? text : text[..most];
}
