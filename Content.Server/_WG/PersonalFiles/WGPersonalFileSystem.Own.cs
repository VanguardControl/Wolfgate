using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.PersonalFiles;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.PersonalFiles;

// What a player reads and writes about their own characters. Nothing is sent before it is asked for.
public sealed partial class WGPersonalFileSystem
{
    [Dependency] private UserDbDataManager _userDb = default!;

    /// <summary>How many times a player may ask for a file or save one in ten seconds.</summary>
    private const int RequestsInWindow = 10;

    private readonly WGRateWindow<NetUserId> _requests = new(RequestsInWindow, TimeSpan.FromSeconds(10));

    /// <summary>A file that waits for its character to be saved.</summary>
    private sealed record Waiting(string Name, WGPersonalFileData File);

    /// <summary>
    /// Files on their way to the database. A new character has no row until its first save is done, so its file stays here until
    /// <see cref="CharacterWrite"/> says that it is.
    /// </summary>
    private readonly Dictionary<(NetUserId User, int Slot), Waiting> _waiting = new();

    /// <summary>How many saves or deletions of the character in a slot are under way.</summary>
    private readonly Dictionary<(NetUserId User, int Slot), int> _characterWrites = new();

    /// <summary>Each player's last piece of database work on their files.</summary>
    private readonly Dictionary<NetUserId, Task> _turns = new();

    private void InitializeOwn()
    {
        SubscribeNetworkEvent<WGPersonalFileRequestEvent>(OnRequest);
        SubscribeNetworkEvent<WGPersonalFileSaveEvent>(OnSave);
        SubscribeNetworkEvent<WGPersonalFileDecideEvent>(OnDecide);
        _userDb.AddOnPlayerDisconnect(OnDisconnected);
    }

    /// <summary>
    /// Held by the preferences while they write a character to the database. A file for that slot waits until this is disposed. A
    /// character being deleted takes a file still waiting with it.
    /// </summary>
    public IDisposable CharacterWrite(NetUserId user, int slot, bool deleted = false)
    {
        var key = (user, slot);
        _characterWrites[key] = _characterWrites.GetValueOrDefault(key) + 1;
        if (deleted)
        {
            _waiting.Remove(key);

            // The round goes on with what it has of them, and a new character in the slot gets a file of its own.
            foreach (var file in _files.Values.Where(file => file.User == user && file.Slot == slot))
            {
                file.Slot = null;
                file.ProfileId = null;
            }
        }

        return new CharacterWriteScope(this, key);
    }

    private sealed class CharacterWriteScope(WGPersonalFileSystem files, (NetUserId User, int Slot) key) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            var left = files._characterWrites.GetValueOrDefault(key) - 1;
            if (left > 0)
            {
                files._characterWrites[key] = left;
                return;
            }

            files._characterWrites.Remove(key);
            if (files._waiting.ContainsKey(key))
                _ = files.WriteWaiting(key);
        }
    }

    private async void OnRequest(WGPersonalFileRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        var answer = await OwnFile(session, ev.Slot);
        if (session.Status != SessionStatus.Disconnected)
            RaiseNetworkEvent(answer, session.Channel);
    }

    /// <summary>
    /// The file of one of a player's own characters, as only they are sent it: every part, and the entries kept or to decide on.
    /// Those of the round still running are left out, since they would tell its player what somebody just wrote.
    /// </summary>
    public async Task<WGPersonalFileEvent> OwnFile(ICommonSession session, int slot)
    {
        var user = session.UserId;
        if (Refusal(session, slot) is { } refusal)
            return new WGPersonalFileEvent(slot, refusal, null, false, new());

        WGStoredPersonalFile? stored;
        try
        {
            stored = await InTurn(user, () => _db.GetPersonalFileAsync(user.UserId, slot));
        }
        catch (Exception e)
        {
            Log.Error($"Failed to read the personal file of {session.Name}, slot {slot}: {e}");
            return new WGPersonalFileEvent(slot, WGPersonalFileResult.Failed, null, false, new());
        }

        var now = DateTime.UtcNow;
        var running = RunningRound();
        var entries = new List<WGFileEntryView>();
        foreach (var row in stored?.Entries ?? new())
        {
            var state = WGPersonalFileRules.StateAt((WGFileEntryState) row.State, row.Time, now);
            if (row.Forged || row.RoundId == running || state is not (WGFileEntryState.Undecided or WGFileEntryState.Kept))
                continue;

            entries.Add(new WGFileEntryView(row.Id, (WGFileEntryKind) row.Kind, row.Side, row.Text, row.AuthorName, row.AuthorTitle,
                Dated(row.Side, row.Time), state));
        }

        var file = _waiting.GetValueOrDefault((user, slot))?.File ?? WGPersonalFileRows.FromRow(stored?.File);
        return new WGPersonalFileEvent(slot, WGPersonalFileResult.Done, file, stored?.Locked ?? false, entries);
    }

    private void OnSave(WGPersonalFileSaveEvent ev, EntitySessionEventArgs args)
    {
        if (SaveOwn(args.SenderSession, ev.Slot, ev.Name, ev.File) is { } refusal)
            RaiseNetworkEvent(new WGPersonalFileSavedEvent(ev.Slot, refusal), args.SenderSession.Channel);
    }

    /// <summary>
    /// Takes what a player wrote for one of their own characters. It goes to the database as soon as the character itself is there,
    /// and the player is told then. Returns why not, if it is refused outright.
    /// </summary>
    public WGPersonalFileResult? SaveOwn(ICommonSession session, int slot, string? name, WGPersonalFileData? file)
    {
        if (file == null || name == null)
            return WGPersonalFileResult.NotFound;

        if (Refusal(session, slot) is { } refusal)
            return refusal;

        var key = (session.UserId, slot);
        _waiting[key] = new Waiting(name, WGPersonalFileRules.Clean(file, _proto, _cfg.GetCVar(WGPersonalFileCVars.MaxLength)));

        // Messages can overtake each other. Without this name in the slot, the character it belongs to is still on its way.
        if (!_characterWrites.ContainsKey(key)
            && _preferences.TryGetCachedPreferences(session.UserId, out var preferences)
            && preferences.Characters.TryGetValue(slot, out var character)
            && character.Name == name)
            _ = WriteWaiting(key);

        return null;
    }

    private async void OnDecide(WGPersonalFileDecideEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        WGPersonalFileResult result;
        try
        {
            result = _requests.TryTake(session.UserId, _timing.RealTime)
                ? await DecideAsync(session.UserId, ev.Entry, ev.Keep)
                : WGPersonalFileResult.TooFast;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to decide on entry {ev.Entry} for {session.Name}: {e}");
            result = WGPersonalFileResult.Failed;
        }

        if (session.Status != SessionStatus.Disconnected)
            RaiseNetworkEvent(new WGPersonalFileDecidedEvent(ev.Entry, ev.Keep, result), session.Channel);
    }

    /// <summary>Why a player can't read or write the file in a slot, or null if they can.</summary>
    private WGPersonalFileResult? Refusal(ICommonSession session, int slot)
    {
        if (!_enabled)
            return WGPersonalFileResult.Off;

        if (!ServerPreferencesManager.ShouldStorePrefs(session.Channel.AuthType))
            return WGPersonalFileResult.NotStored;

        if (slot < 0 || slot >= _cfg.GetCVar(CCVars.GameMaxCharacterSlots))
            return WGPersonalFileResult.NotFound;

        return _requests.TryTake(session.UserId, _timing.RealTime) ? null : WGPersonalFileResult.TooFast;
    }

    /// <summary>
    /// Writes the newest file waiting for a slot. If no character is saved there yet it goes on waiting, as long as its player is
    /// here.
    /// </summary>
    private async Task WriteWaiting((NetUserId User, int Slot) key)
    {
        var (user, slot) = key;
        var result = WGPersonalFileResult.Failed;
        try
        {
            result = await InTurn(user, async () =>
            {
                if (!_waiting.TryGetValue(key, out var waiting))
                    return WGPersonalFileResult.Done;

                var stored = await _db.GetPersonalFileAsync(user.UserId, slot);
                if (stored == null)
                    return WGPersonalFileResult.NotFound;

                var before = WGPersonalFileRows.FromRow(stored.File);
                var saved = await _db.SavePersonalFileAsync(user.UserId, WGPersonalFileRows.ToRow(stored.ProfileId, waiting.File));
                if (saved == WGPersonalFileResult.Done && !before.Matches(waiting.File))
                    LogChanges(user, stored, before, waiting.File);

                // One sent meanwhile stays, and has a turn of its own coming.
                if (saved != WGPersonalFileResult.NotFound && _waiting.GetValueOrDefault(key) == waiting)
                    _waiting.Remove(key);

                return saved;
            });
        }
        catch (Exception e)
        {
            Log.Error($"Failed to save the personal file of {user}, slot {slot}: {e}");
        }

        var here = _players.TryGetSessionById(user, out var session) && session.Status != SessionStatus.Disconnected;
        if (!here)
            _waiting.Remove(key);
        else if (result != WGPersonalFileResult.NotFound)
            RaiseNetworkEvent(new WGPersonalFileSavedEvent(slot, result), session!.Channel);
    }

    /// <summary>A last try for the files of a player who left, whose character may be saved under another name than it was sent with.</summary>
    private void OnDisconnected(ICommonSession session)
    {
        foreach (var key in _waiting.Keys.Where(key => key.User == session.UserId && !_characterWrites.ContainsKey(key)).ToArray())
        {
            _ = WriteWaiting(key);
        }
    }

    /// <summary>Logs each text that changed as it is now. The older logs are the only record of what stood there before.</summary>
    private void LogChanges(NetUserId user, WGStoredPersonalFile stored, WGPersonalFileData before, WGPersonalFileData after)
    {
        var changes = new List<string>();
        foreach (var kind in WGPersonalFileRules.Kinds)
        {
            Note(kind.ToString(), before.Texts.GetValueOrDefault(kind), after.Texts.GetValueOrDefault(kind));
        }

        foreach (var prompt in before.Answers.Keys.Union(after.Answers.Keys))
        {
            Note(prompt.Id, before.Answers.GetValueOrDefault(prompt), after.Answers.GetValueOrDefault(prompt));
        }

        foreach (var fact in WGPersonalFileRules.Facts)
        {
            Note(fact.ToString(), Stated(before, fact), Stated(after, fact));
        }

        Note("Sides", string.Join(", ", before.Sides.Select(side => side.Id).Order()), string.Join(", ", after.Sides.Select(side => side.Id).Order()));
        if (changes.Count > 0)
        {
            var text = string.Join("\n", changes);
            _adminLog.Add(LogType.WGPersonalFile, LogImpact.Low, $"{Account(user):player} changed the file of {stored.Name}, slot {stored.Slot}: {text}");
        }

        return;

        void Note(string what, string? old, string? now)
        {
            if ((old ?? string.Empty) != (now ?? string.Empty))
                changes.Add($"{what}: \"{now}\"");
        }

        static string Stated(WGPersonalFileData file, WGFileFact fact)
        {
            return file.Facts.TryGetValue(fact, out var line) ? $"{line.Statement} {line.Words}" : string.Empty;
        }
    }

    /// <summary>Runs database work on a player's files after their earlier work, whether that succeeded or not.</summary>
    private async Task<T> InTurn<T>(NetUserId user, Func<Task<T>> work)
    {
        var mine = After(_turns.GetValueOrDefault(user), work);
        _turns[user] = mine;
        try
        {
            return await mine;
        }
        finally
        {
            if (_turns.GetValueOrDefault(user) == mine)
                _turns.Remove(user);
        }
    }

    private static async Task<T> After<T>(Task? earlier, Func<Task<T>> work)
    {
        if (earlier != null)
        {
            try
            {
                await earlier;
            }
            catch
            {
                // Whoever started it deals with it.
            }
        }

        return await work();
    }
}
