using System.Linq;
using Content.Shared._WG.ActionLayouts;
using Content.Shared.Actions;
using Robust.Client.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.ActionLayouts;

/// <summary>
/// Holds the local player's saved action bar orders. The server sends them once; after that this copy changes first
/// and a changed order is sent once the player has stopped rearranging for <see cref="SendDelay"/>.
/// </summary>
public sealed partial class WGActionLayoutClientSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;

    /// <summary>How long after the last change an order is sent.</summary>
    public static readonly TimeSpan SendDelay = TimeSpan.FromSeconds(2);

    /// <summary>The orders as the player last left them.</summary>
    private readonly Dictionary<string, List<string>> _layouts = new();

    /// <summary>The orders as the server has them.</summary>
    private readonly Dictionary<string, List<string>> _saved = new();

    /// <summary>The key whose order waits to be sent. It names the body the change was made on, not the current one.</summary>
    private string? _waiting;
    private TimeSpan _sendAt;

    /// <summary>Whether the server has sent the player's orders. Until then nothing is recorded.</summary>
    public bool Loaded { get; private set; }

    /// <summary>Raised when the player's orders have arrived.</summary>
    public event Action? OrdersLoaded;

    /// <summary>Raised when the state of the current body's <see cref="WGActionLayoutComponent"/> was applied again.</summary>
    public event Action? KeyUpdated;

    /// <summary>
    /// The layout key of the body the player controls: its own, else the shared one. Null without a body that can have
    /// actions.
    /// </summary>
    public string? CurrentKey
    {
        get
        {
            if (!HasComp<ActionsComponent>(_player.LocalEntity))
                return null;

            var key = CompOrNull<WGActionLayoutComponent>(_player.LocalEntity)?.Key;
            return string.IsNullOrEmpty(key) ? WGActionLayoutRules.DefaultKey : key;
        }
    }

    public override void Initialize()
    {
        base.Initialize();
        UpdatesOutsidePrediction = true; // Or nothing would be sent with prediction off.
        SubscribeNetworkEvent<WGActionLayoutStateEvent>(OnState);
        SubscribeLocalEvent<WGActionLayoutComponent, AfterAutoHandleStateEvent>(OnKeyState);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_waiting != null && _timing.RealTime >= _sendAt)
            Flush();
    }

    /// <summary>The player's order for a key, or null when they have none.</summary>
    public IReadOnlyList<string>? Get(string key)
    {
        return _layouts.GetValueOrDefault(key);
    }

    /// <summary>Takes a new order for a key and sends it after <see cref="SendDelay"/> without further changes.</summary>
    public void Record(string key, List<string> order)
    {
        if (!Loaded || _layouts.TryGetValue(key, out var current) && current.SequenceEqual(order))
            return;

        // One order waits at a time, so a change on another body sends the last body's first.
        if (_waiting != key)
            Flush();

        _layouts[key] = order;
        _waiting = key;
        _sendAt = _timing.RealTime + SendDelay;
    }

    /// <summary>Forgets the player's order for a key, here and on the server.</summary>
    public void Reset(string key)
    {
        if (!Loaded)
            return;

        if (_waiting == key)
            _waiting = null;

        _layouts.Remove(key);
        if (_saved.Remove(key))
            RaiseNetworkEvent(new WGActionLayoutSaveEvent { Key = key });
    }

    /// <summary>Sends the waiting order now, unless the server already has it.</summary>
    public void Flush()
    {
        if (_waiting is not { } key)
            return;

        _waiting = null;
        if (!_layouts.TryGetValue(key, out var order) || order.SequenceEqual(_saved.GetValueOrDefault(key) ?? new List<string>()))
            return;

        // The server takes an empty order, from a player who cleared the bar, as forgetting the saved one.
        if (order.Count == 0)
            _saved.Remove(key);
        else
            _saved[key] = order;

        RaiseNetworkEvent(new WGActionLayoutSaveEvent { Key = key, Actions = new List<string>(order) });
    }

    private void OnState(WGActionLayoutStateEvent ev)
    {
        _waiting = null;
        _layouts.Clear();
        _saved.Clear();
        foreach (var (key, order) in ev.Layouts)
        {
            _layouts[key] = order;
            _saved[key] = order;
        }

        Loaded = true;
        OrdersLoaded?.Invoke();
    }

    private void OnKeyState(Entity<WGActionLayoutComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (ent.Owner == _player.LocalEntity)
            KeyUpdated?.Invoke();
    }
}
