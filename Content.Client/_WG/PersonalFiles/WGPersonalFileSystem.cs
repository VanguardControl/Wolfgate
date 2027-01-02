using System.Threading.Tasks;
using Content.Shared._WG.PersonalFiles;
using Robust.Client;

namespace Content.Client._WG.PersonalFiles;

/// <summary>Asks for the files of the player's own characters and saves them. The server sends one only when it is asked for.</summary>
public sealed partial class WGPersonalFileSystem : EntitySystem
{
    [Dependency] private IBaseClient _client = default!;

    /// <summary>Whoever waits for a slot's file, with the number of the request.</summary>
    private readonly Dictionary<int, (int Request, TaskCompletionSource<WGPersonalFileEvent?> Answer)> _asked = new();
    private int _lastRequest;

    /// <summary>Files sent to be saved, until the server says whether they were.</summary>
    private readonly Dictionary<int, (int Request, WGPersonalFileData File)> _saving = new();

    /// <summary>Files the server didn't save, to be tried again.</summary>
    private readonly Dictionary<int, WGPersonalFileData> _unsaved = new();

    /// <summary>How often each slot's character was deleted, so that a copy finds out that the one it was for is gone.</summary>
    private readonly Dictionary<int, int> _deletions = new();

    /// <summary>A file was saved, or wasn't.</summary>
    public event Action<WGPersonalFileSavedEvent>? Saved;

    /// <summary>An entry was kept or dropped, or wasn't.</summary>
    public event Action<WGPersonalFileDecidedEvent>? Decided;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGPersonalFileEvent>(OnFile);
        SubscribeNetworkEvent<WGPersonalFileSavedEvent>(OnSaved);
        SubscribeNetworkEvent<WGPersonalFileDecidedEvent>(ev => Decided?.Invoke(ev));
        _client.RunLevelChanged += OnRunLevelChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _client.RunLevelChanged -= OnRunLevelChanged;
        ForgetAll();
    }

    /// <summary>
    /// The file of the character in a slot with its entries. Null if the connection ends or the character is deleted before the answer is
    /// here.
    /// </summary>
    public Task<WGPersonalFileEvent?> Ask(int slot)
    {
        if (_asked.TryGetValue(slot, out var waiting))
            return waiting.Answer.Task;

        var asked = new TaskCompletionSource<WGPersonalFileEvent?>();
        _asked[slot] = (++_lastRequest, asked);
        RaiseNetworkEvent(new WGPersonalFileRequestEvent(slot, _lastRequest));
        return asked.Task;
    }

    /// <summary>
    /// Sends a file to be saved. Call it after the character is sent; the server waits for a new character to be saved first and
    /// answers with <see cref="Saved"/>.
    /// </summary>
    public void Save(int slot, string name, WGPersonalFileData file)
    {
        _saving[slot] = (++_lastRequest, file);
        _unsaved.Remove(slot);
        RaiseNetworkEvent(new WGPersonalFileSaveEvent(slot, name, file, _lastRequest));
    }

    /// <summary>
    /// Gives a new character the file of the one it was copied from, unless they are deleted before it is here. False if it couldn't be
    /// read.
    /// </summary>
    public async Task<bool> Copy(int from, int to, string name)
    {
        var deletions = _deletions.GetValueOrDefault(to);
        if (await Ask(from) is not { } answer || _deletions.GetValueOrDefault(to) != deletions)
            return true;

        if (answer.File is not { } file)
            return answer.Result is WGPersonalFileResult.Off or WGPersonalFileResult.NotStored;

        if (!file.Matches(new WGPersonalFileData()))
            Save(to, name, file);

        return true;
    }

    /// <summary>Forgets a slot whose character was deleted. An answer about them that is still on its way comes to nothing.</summary>
    public void Forget(int slot)
    {
        _deletions[slot] = _deletions.GetValueOrDefault(slot) + 1;
        if (_asked.Remove(slot, out var asked))
            asked.Answer.TrySetResult(null);

        _saving.Remove(slot);
        _unsaved.Remove(slot);
    }

    /// <summary>Hands over the file of a slot that the server didn't save, if there is one.</summary>
    public WGPersonalFileData? TakeUnsaved(int slot)
    {
        return _unsaved.Remove(slot, out var file) ? file : null;
    }

    /// <summary>Keeps or drops an entry. The server answers with <see cref="Decided"/>.</summary>
    public void Decide(int entry, bool keep)
    {
        RaiseNetworkEvent(new WGPersonalFileDecideEvent(entry, keep));
    }

    private void OnFile(WGPersonalFileEvent ev)
    {
        if (!_asked.TryGetValue(ev.Slot, out var asked) || asked.Request != ev.Request)
            return;

        _asked.Remove(ev.Slot);

        // The answer can have overtaken a file that was only just sent.
        if (ev.File != null && _saving.TryGetValue(ev.Slot, out var sent))
            ev = new WGPersonalFileEvent(ev.Slot, ev.Result, sent.File.Clone(), ev.Locked, ev.Entries, ev.OldSides, ev.Spoken) { Request = ev.Request };

        asked.Answer.TrySetResult(ev);
    }

    private void OnSaved(WGPersonalFileSavedEvent ev)
    {
        // A newer file for the slot is on its way and has an answer of its own coming.
        if (!_saving.TryGetValue(ev.Slot, out var sent) || sent.Request != ev.Request)
            return;

        _saving.Remove(ev.Slot);
        if (ev.Result is not (WGPersonalFileResult.Done or WGPersonalFileResult.Locked))
            _unsaved[ev.Slot] = sent.File;

        Saved?.Invoke(ev);
    }

    private void OnRunLevelChanged(object? sender, RunLevelChangedEventArgs args)
    {
        if (args.NewLevel < ClientRunLevel.Connected)
            ForgetAll();
    }

    private void ForgetAll()
    {
        var asked = new List<(int Request, TaskCompletionSource<WGPersonalFileEvent?> Answer)>(_asked.Values);
        _asked.Clear();
        _saving.Clear();
        _unsaved.Clear();
        foreach (var waiting in asked)
        {
            waiting.Answer.TrySetResult(null);
        }
    }
}
