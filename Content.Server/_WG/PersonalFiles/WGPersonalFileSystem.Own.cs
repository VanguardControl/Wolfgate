using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.PersonalFiles;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.Preferences;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.PersonalFiles;

// What a player reads and writes about their own characters. Nothing is sent before it is asked for.
public sealed partial class WGPersonalFileSystem
{
    [Dependency] private UserDbDataManager _userDb = default!;

    /// <summary>How many times a player may ask for a file or decide on an entry in ten seconds.</summary>
    private const int RequestsInWindow = 10;

    private readonly WGRateWindow<NetUserId> _requests = new(RequestsInWindow, TimeSpan.FromSeconds(10));

    /// <summary>How many times a player may save a file in a minute. The log holds what each save changed.</summary>
    private const int SavesInWindow = 5;

    private readonly WGRateWindow<NetUserId> _saves = new(SavesInWindow, TimeSpan.FromMinutes(1));

    /// <summary>A file that waits for its character to be saved.</summary>
    /// <param name="Request">The client's number for it.</param>
    /// <param name="Use">Whose slot it was sent for, see <see cref="SlotUse"/>.</param>
    internal sealed record Waiting(string Name, WGPersonalFileData File, int Request, int Use);

    /// <summary>
    /// Files on their way to the database. A new character has no row until its first save is done, so its file stays here until
    /// <see cref="CharacterWrite"/> says that it is.
    /// </summary>
    private readonly Dictionary<(NetUserId User, int Slot), Waiting> _waiting = new();

    /// <summary>How many saves or deletions of the character in a slot are under way.</summary>
    private readonly Dictionary<(NetUserId User, int Slot), int> _characterWrites = new();

    /// <summary>
    /// A number for each slot that gets another one when its character is deleted. Whatever belongs to a character keeps the one it
    /// began with, so work that is still under way finds out that the slot is somebody else's by now.
    /// </summary>
    private readonly Dictionary<(NetUserId User, int Slot), int> _slotUses = new();
    private int _lastSlotUse;

    /// <summary>The slots whose character is being deleted. The database may still have them.</summary>
    private readonly HashSet<(NetUserId User, int Slot)> _deleting = new();

    /// <summary>Each player's last piece of database work on their files.</summary>
    private readonly Dictionary<NetUserId, Task> _turns = new();

    private void InitializeOwn()
    {
        SubscribeNetworkEvent<WGPersonalFileRequestEvent>(OnRequest);
        SubscribeNetworkEvent<WGPersonalFileSaveEvent>(OnSave);
        SubscribeNetworkEvent<WGPersonalFileDecideEvent>(OnDecide);
        _userDb.AddOnPlayerDisconnect(OnDisconnected);
    }

    /// <summary>The number of the character who has a slot now, or is about to.</summary>
    private int SlotUse(NetUserId user, int slot)
    {
        return _slotUses.GetValueOrDefault((user, slot));
    }

    /// <summary>
    /// Held by the preferences while they write a character to the database, or delete it. A file for that slot waits until this is
    /// disposed.
    /// </summary>
    public CharacterWriteScope CharacterWrite(NetUserId user, int slot, bool deletes = false)
    {
        var key = (user, slot);
        _characterWrites[key] = _characterWrites.GetValueOrDefault(key) + 1;
        return new CharacterWriteScope(this, key, deletes);
    }

    /// <summary>A save or deletion of a character that is under way. From the start of a deletion the slot is the next character's.</summary>
    public sealed class CharacterWriteScope : IDisposable
    {
        private readonly WGPersonalFileSystem _system;
        private readonly (NetUserId User, int Slot) _key;
        private readonly int _useBefore;
        private readonly int _useAfter;
        private readonly bool _deletes;
        private bool _deleted;
        private bool _disposed;

        internal CharacterWriteScope(WGPersonalFileSystem system, (NetUserId User, int Slot) key, bool deletes)
        {
            _system = system;
            _key = key;
            _deletes = deletes;
            _useBefore = system.SlotUse(key.User, key.Slot);
            if (!deletes)
                return;

            system._deleting.Add(key);
            _useAfter = ++system._lastSlotUse;
            system._slotUses[key] = _useAfter;
        }

        /// <summary>
        /// The character is gone from the database, and a file that still waited goes with it. The round goes on with what it has of
        /// them, and the next character in the slot gets a file of its own.
        /// </summary>
        public void Deleted()
        {
            _deleted = true;
            if (_system._waiting.TryGetValue(_key, out var waiting) && waiting.Use == _useBefore)
                _system._waiting.Remove(_key);

            foreach (var file in _system._files.Values.Where(file => file.User == _key.User && file.Slot == _key.Slot && file.Use == _useBefore))
            {
                file.Slot = null;
                file.ProfileId = null;
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            if (_deletes)
            {
                _system._deleting.Remove(_key);

                // The character is still there after all. A file sent meanwhile was for the next one, so nothing would ever write it.
                if (!_deleted)
                {
                    _system._slotUses[_key] = _useBefore;
                    if (_system._waiting.TryGetValue(_key, out var waiting) && waiting.Use == _useAfter)
                    {
                        _system._waiting.Remove(_key);
                        _system.TellSaved(_key, WGPersonalFileResult.Failed, waiting.Request);
                    }
                }
            }

            var left = _system._characterWrites.GetValueOrDefault(_key) - 1;
            if (left > 0)
            {
                _system._characterWrites[_key] = left;
                return;
            }

            _system._characterWrites.Remove(_key);
            if (_system._waiting.ContainsKey(_key))
                _ = _system.WriteWaiting(_key);
        }
    }

    /// <summary>The file that waits for the character who has a slot now, or null. Not one of the character being deleted.</summary>
    private Waiting? WaitingFor(NetUserId user, int slot)
    {
        return _waiting.TryGetValue((user, slot), out var waiting) && waiting.Use == SlotUse(user, slot) ? waiting : null;
    }

    /// <summary>What is saved for the character in a slot, or null without one. Not one who is being deleted.</summary>
    private Task<WGStoredPersonalFile?> ReadStored(NetUserId user, int slot)
    {
        return _deleting.Contains((user, slot)) ? Task.FromResult<WGStoredPersonalFile?>(null) : _db.GetPersonalFileAsync(user.UserId, slot);
    }

    private async void OnRequest(WGPersonalFileRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        var answer = await OwnFile(session, ev.Slot);
        answer.Request = ev.Request;
        if (session.Status != SessionStatus.Disconnected)
            RaiseNetworkEvent(answer, session.Channel);
    }

    /// <summary>
    /// The file of one of a player's own characters, as only they are sent it: every part, and the entries kept or to decide on.
    /// Those of the round still running are left out, since there is nothing to decide yet; the register has them.
    /// </summary>
    public async Task<WGPersonalFileEvent> OwnFile(ICommonSession session, int slot)
    {
        var user = session.UserId;
        if (Refusal(session, slot, _requests) is { } refusal)
            return new WGPersonalFileEvent(slot, refusal, null, false, new(), new(), new());

        WGStoredPersonalFile? stored;
        try
        {
            stored = await InTurn(user, () => ReadStored(user, slot));
        }
        catch (Exception e)
        {
            Log.Error($"Failed to read the personal file of {session.Name}, slot {slot}: {e}");
            return new WGPersonalFileEvent(slot, WGPersonalFileResult.Failed, null, false, new(), new(), new());
        }

        var running = RunningRound();
        var entries = new List<WGFileEntryView>();
        foreach (var row in stored?.Entries ?? new())
        {
            if (row.Forged || row.RoundId == running)
                continue;

            var side = WGPersonalFileRows.Side(row.Side);
            entries.Add(new WGFileEntryView(row.Id, (WGFileEntryKind) row.Kind, side, row.Text, row.AuthorName, row.AuthorTitle,
                Dated(side, row.Time), (WGFileEntryState) row.State));
        }

        var file = WaitingFor(user, slot)?.File ?? WGPersonalFileRows.FromRow(stored?.File);
        return new WGPersonalFileEvent(slot, WGPersonalFileResult.Done, file, stored?.Locked ?? false, entries,
            WGPersonalFileRows.FiledWith(stored?.File), Spoken());
    }

    private void OnSave(WGPersonalFileSaveEvent ev, EntitySessionEventArgs args)
    {
        if (SaveOwn(args.SenderSession, ev.Slot, ev.Name, ev.File, ev.Request) is { } refusal)
            RaiseNetworkEvent(new WGPersonalFileSavedEvent(ev.Slot, refusal, ev.Request), args.SenderSession.Channel);
    }

    /// <summary>
    /// Takes what a player wrote for one of their own characters. It goes to the database as soon as the character itself is there,
    /// and the player is told then. Returns why not, if it is refused outright.
    /// </summary>
    public WGPersonalFileResult? SaveOwn(ICommonSession session, int slot, string? name, WGPersonalFileData? file, int request = 0)
    {
        if (file == null || name == null)
            return WGPersonalFileResult.NotFound;

        if (Refusal(session, slot, _saves) is { } refusal)
            return refusal;

        var key = (session.UserId, slot);
        _waiting[key] = new Waiting(name, WGPersonalFileRules.Clean(file, _proto, _cfg.GetCVar(WGPersonalFileCVars.MaxLength)), request, SlotUse(session.UserId, slot));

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
    private WGPersonalFileResult? Refusal(ICommonSession session, int slot, WGRateWindow<NetUserId> window)
    {
        if (!_enabled)
            return WGPersonalFileResult.Off;

        if (!ServerPreferencesManager.ShouldStorePrefs(session.Channel.AuthType))
            return WGPersonalFileResult.NotStored;

        if (slot < 0 || slot >= _cfg.GetCVar(CCVars.GameMaxCharacterSlots))
            return WGPersonalFileResult.NotFound;

        return window.TryTake(session.UserId, _timing.RealTime) ? null : WGPersonalFileResult.TooFast;
    }

    /// <summary>
    /// Writes the newest file waiting for a slot. If no character is saved there yet it goes on waiting, as long as its player is
    /// here.
    /// </summary>
    private async Task WriteWaiting((NetUserId User, int Slot) key)
    {
        var (user, slot) = key;
        var result = WGPersonalFileResult.Failed;
        Waiting? taken = null;
        try
        {
            result = await InTurn(user, async () =>
            {
                // An earlier turn may have written it already.
                if (!_waiting.TryGetValue(key, out var waiting))
                    return WGPersonalFileResult.NotFound;

                taken = waiting;
                var stored = await ReadStored(user, slot);
                if (stored == null || waiting.Use != SlotUse(user, slot))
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
        else if (taken != null && result != WGPersonalFileResult.NotFound)
            TellSaved(key, result, taken.Request);
    }

    /// <summary>Tells a player who is still here what became of a file they sent.</summary>
    private void TellSaved((NetUserId User, int Slot) key, WGPersonalFileResult result, int request)
    {
        if (_players.TryGetSessionById(key.User, out var session) && session.Status != SessionStatus.Disconnected)
            RaiseNetworkEvent(new WGPersonalFileSavedEvent(key.Slot, result, request), session.Channel);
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
        var changes = WGPersonalFileChanges.Describe(before, after, _proto);
        if (changes.Count == 0)
            return;

        var text = string.Join("\n", changes);
        _adminLog.Add(LogType.WGPersonalFile, LogImpact.Low, $"{Account(user):player} changed the file of {stored.Name}, {WGFileNames.Slot(stored.Slot)}: {text}");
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
