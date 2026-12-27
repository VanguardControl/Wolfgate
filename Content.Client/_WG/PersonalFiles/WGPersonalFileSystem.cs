using System.Threading.Tasks;
using Content.Shared._WG.PersonalFiles;
using Robust.Client;

namespace Content.Client._WG.PersonalFiles;

/// <summary>Asks for the files of the player's own characters and saves them. The server sends one only when it is asked for.</summary>
public sealed partial class WGPersonalFileSystem : EntitySystem
{
    [Dependency] private IBaseClient _client = default!;

    /// <summary>Whoever waits for a slot's file.</summary>
    private readonly Dictionary<int, TaskCompletionSource<WGPersonalFileEvent?>> _asked = new();

    /// <summary>A file was saved, or wasn't.</summary>
    public event Action<WGPersonalFileSavedEvent>? Saved;

    /// <summary>An entry was kept or dropped, or wasn't.</summary>
    public event Action<WGPersonalFileDecidedEvent>? Decided;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGPersonalFileEvent>(OnFile);
        SubscribeNetworkEvent<WGPersonalFileSavedEvent>(ev => Saved?.Invoke(ev));
        SubscribeNetworkEvent<WGPersonalFileDecidedEvent>(ev => Decided?.Invoke(ev));
        _client.RunLevelChanged += OnRunLevelChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _client.RunLevelChanged -= OnRunLevelChanged;
        Forget();
    }

    /// <summary>The file of the character in a slot with its entries. Null if the connection ends before the answer is here.</summary>
    public Task<WGPersonalFileEvent?> Ask(int slot)
    {
        if (_asked.TryGetValue(slot, out var waiting))
            return waiting.Task;

        var asked = new TaskCompletionSource<WGPersonalFileEvent?>();
        _asked[slot] = asked;
        RaiseNetworkEvent(new WGPersonalFileRequestEvent(slot));
        return asked.Task;
    }

    /// <summary>
    /// Sends a file to be saved. Call it after the character is sent; the server waits for a new character to be saved first and
    /// answers with <see cref="Saved"/>.
    /// </summary>
    public void Save(int slot, string name, WGPersonalFileData file)
    {
        RaiseNetworkEvent(new WGPersonalFileSaveEvent(slot, name, file));
    }

    /// <summary>Keeps or drops an entry. The server answers with <see cref="Decided"/>.</summary>
    public void Decide(int entry, bool keep)
    {
        RaiseNetworkEvent(new WGPersonalFileDecideEvent(entry, keep));
    }

    private void OnFile(WGPersonalFileEvent ev)
    {
        if (_asked.Remove(ev.Slot, out var asked))
            asked.TrySetResult(ev);
    }

    private void OnRunLevelChanged(object? sender, RunLevelChangedEventArgs args)
    {
        if (args.NewLevel < ClientRunLevel.Connected)
            Forget();
    }

    private void Forget()
    {
        var asked = new List<TaskCompletionSource<WGPersonalFileEvent?>>(_asked.Values);
        _asked.Clear();
        foreach (var waiting in asked)
        {
            waiting.TrySetResult(null);
        }
    }
}
