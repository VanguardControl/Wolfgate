using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.Guidebook.Signals;
using Content.Server.Database;
using Content.Server.Maps;
using Content.Shared._WG.ActionLayouts;
using Content.Shared._WG.Prototypes;
using Content.Shared.Actions;
using Robust.Shared.Asynchronous;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.ActionLayouts;

/// <summary>
/// Keeps each connected player's saved action bar orders: loaded from the database when they join, sent to their
/// client once, and written when their client sends a changed one. Bodies play no part here, so changing body can't
/// mix up or lose an order.
/// </summary>
public sealed partial class WGActionLayoutSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private ITaskManager _tasks = default!;
    [Dependency] private MapMigrationSystem _migrations = default!;
    [Dependency] private UserDbDataManager _userDb = default!;

    /// <summary>The most saves taken from a player per <see cref="SaveWindow"/>; the rest are dropped.</summary>
    public const int SavesPerWindow = 20;

    public static readonly TimeSpan SaveWindow = TimeSpan.FromSeconds(30);

    /// <summary>How long a server shutting down waits for the writes still running.</summary>
    private static readonly TimeSpan ShutdownWait = TimeSpan.FromSeconds(5);

    /// <summary>The orders of each connected player whose rows were read, by layout key.</summary>
    private readonly Dictionary<NetUserId, Dictionary<string, List<string>>> _layouts = new();

    /// <summary>The keys of each connected player whose last write failed. They are written once more when the player leaves.</summary>
    private readonly Dictionary<NetUserId, HashSet<string>> _unsaved = new();

    /// <summary>The writes still running.</summary>
    private readonly List<Task> _writes = new();

    private readonly WGGuideRateLimiter _limit = new(SavesPerWindow, SaveWindow);

    /// <summary>Every key an entity prototype sets, read when first needed.</summary>
    private HashSet<string>? _keys;

    /// <summary>Entity prototypes renamed in the map migration files, read when first needed.</summary>
    private Dictionary<string, string>? _renamed;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGActionLayoutSaveEvent>(OnSave);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        _userDb.AddOnLoadPlayer(LoadPlayer);
        _userDb.AddOnPlayerDisconnect(OnDisconnect);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        if (_writes.Count == 0)
            return;

        var writes = Task.WhenAll(_writes);
        _tasks.BlockWaitOnTask(Task.WhenAny(writes, Task.Delay(ShutdownWait)));
        if (!writes.IsCompleted)
            Log.Error($"{_writes.Count} action bar orders were still being saved at shutdown and may be lost.");
    }

    /// <summary>A player's saved order for a key, or null when they have none or their rows weren't read.</summary>
    public IReadOnlyList<string>? Get(NetUserId user, string key)
    {
        return _layouts.GetValueOrDefault(user)?.GetValueOrDefault(key);
    }

    /// <summary>Whether a player's rows were read, so that saves from them are taken.</summary>
    public bool IsLoaded(NetUserId user)
    {
        return _layouts.ContainsKey(user);
    }

    /// <summary>Whether this is the shared layout key or one that some entity prototype uses.</summary>
    public bool IsKey(string key)
    {
        return key == WGActionLayoutRules.DefaultKey || (_keys ??= FindKeys()).Contains(key);
    }

    /// <summary>Whether an ID names an entity prototype that is an action.</summary>
    public bool IsAction(string id)
    {
        return _proto.TryIndex<EntityPrototype>(id, out var proto)
            && (proto.HasComp<InstantActionComponent>(_factory)
                || proto.HasComp<EntityTargetActionComponent>(_factory)
                || proto.HasComp<WorldTargetActionComponent>(_factory)
                || proto.HasComp<EntityWorldTargetActionComponent>(_factory));
    }

    /// <summary>
    /// Saves an order for a player, or forgets the one they have when <paramref name="actions"/> is empty. False when
    /// the order isn't one a client may send; nothing changes then.
    /// </summary>
    public bool TrySave(NetUserId user, string? key, IReadOnlyList<string?>? actions)
    {
        if (!_layouts.TryGetValue(user, out var layouts)
            || key == null
            || actions == null
            || actions.Count > WGActionLayoutRules.MaxActions
            || !IsKey(key))
        {
            return false;
        }

        var order = new List<string>(actions.Count);
        foreach (var id in actions)
        {
            if (string.IsNullOrEmpty(id) || !IsAction(id))
                return false;

            order.Add(id);
        }

        if (order.Count == 0)
        {
            if (layouts.Remove(key) || IsUnsaved(user, key))
                Write(user, key, null);

            return true;
        }

        if (layouts.TryGetValue(key, out var saved) && saved.SequenceEqual(order) && !IsUnsaved(user, key))
            return true;

        layouts[key] = order;
        Write(user, key, order);
        return true;
    }

    private void OnSave(WGActionLayoutSaveEvent ev, EntitySessionEventArgs args)
    {
        TakeSave(args.SenderSession, ev);
    }

    /// <summary>Handles a save a player's client sent. False when it came too often or isn't one a client may send.</summary>
    public bool TakeSave(ICommonSession player, WGActionLayoutSaveEvent ev)
    {
        if (!IsLoaded(player.UserId))
            return false;

        if (!_limit.TryTake(player.UserId, _timing.RealTime))
        {
            Log.Debug($"Dropped an action bar order for {ev.Key} from {player.Name}: over {SavesPerWindow} in {SaveWindow.TotalSeconds} seconds.");
            return false;
        }

        if (TrySave(player.UserId, ev.Key, ev.Actions))
            return true;

        // An unmodified client never sends one of these.
        Log.Info($"{player.Name} sent an action bar order that can't be saved.");
        return false;
    }

    /// <summary>
    /// Reads a player's rows while they join and sends them the orders. A failed read only leaves them without saved orders: throwing here
    /// would disconnect them, and taking saves without having read the rows could overwrite good ones.
    /// </summary>
    private async Task LoadPlayer(ICommonSession player, CancellationToken cancel)
    {
        List<string> unreadable;
        try
        {
            var rows = await _db.GetActionLayoutsAsync(player.UserId.UserId, cancel);
            cancel.ThrowIfCancellationRequested();
            _layouts[player.UserId] = WGActionLayoutStore.Read(rows, WGLegacyPrototypeIds.ActionLayoutKeys,
                _renamed ??= _migrations.WGGetRenames(), IsKey, IsAction, out unreadable);
        }
        catch (Exception e) when (e is not OperationCanceledException || !cancel.IsCancellationRequested)
        {
            // A database timeout is a cancellation too, but not the player leaving.
            Log.Error($"Could not load the action bar orders of {player.Name}; they get the default order: {e}");
            return;
        }

        if (unreadable.Count > 0)
        {
            Log.Warning($"The action bar orders of {player.Name} for {string.Join(", ", unreadable)} could not be read; " +
                        "they get the default order there.");
        }

        // The game ticker starts this read when the player is in the game, so their client takes events by now.
        var layouts = new Dictionary<string, List<string>>(_layouts[player.UserId]);
        RaiseNetworkEvent(new WGActionLayoutStateEvent { Layouts = layouts }, player);
    }

    private bool IsUnsaved(NetUserId user, string key)
    {
        return _unsaved.TryGetValue(user, out var keys) && keys.Contains(key);
    }

    /// <summary>Starts writing one order, or deleting it when <paramref name="order"/> is null.</summary>
    private void Write(NetUserId user, string key, List<string>? order)
    {
        _ = Track(WriteAsync(user, key, order == null ? null : WGActionLayoutStore.Serialize(order)));

        async Task Track(Task write)
        {
            _writes.Add(write);
            await write;
            _writes.Remove(write);
        }
    }

    /// <summary>Writes or deletes one order and notes whether that worked. Never throws.</summary>
    private async Task WriteAsync(NetUserId user, string key, string? data)
    {
        try
        {
            if (data != null)
                await _db.SaveActionLayoutAsync(user.UserId, key, data);
            else
                await _db.DeleteActionLayoutsAsync(user.UserId, NamesOf(key));

            if (_unsaved.TryGetValue(user, out var keys))
                keys.Remove(key);
        }
        catch (Exception e)
        {
            Log.Error($"Could not save the action bar order of {user} for {key}: {e}");
            if (!_layouts.ContainsKey(user))
                return;

            if (!_unsaved.TryGetValue(user, out var keys))
                _unsaved[user] = keys = new HashSet<string>();

            keys.Add(key);
        }
    }

    /// <summary>A key and its old names. A reset deletes the rows of all of them, or the next load would bring one back.</summary>
    private string[] NamesOf(string key)
    {
        var renamed = WGLegacyPrototypeIds.ActionLayoutKeys;
        return renamed.Keys
            .Where(old => WGActionLayoutStore.Current(old, renamed, IsKey).Id == key)
            .Append(key)
            .Distinct()
            .ToArray();
    }

    private void OnDisconnect(ICommonSession player)
    {
        if (_layouts.Remove(player.UserId, out var layouts) && _unsaved.Remove(player.UserId, out var unsaved))
        {
            foreach (var key in unsaved)
            {
                Write(player.UserId, key, layouts.GetValueOrDefault(key));
            }
        }

        // Only windows that have ended are forgotten, so reconnecting doesn't refill the allowance.
        _limit.Prune(_timing.RealTime);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<EntityPrototype>())
            return;

        _keys = null;
        _renamed = null;
    }

    private HashSet<string> FindKeys()
    {
        var keys = new HashSet<string>();
        foreach (var proto in _proto.EnumeratePrototypes<EntityPrototype>())
        {
            if (!proto.TryComp<WGActionLayoutComponent>(out var layout, _factory) || layout.Key.Length == 0)
                continue;

            if (layout.Key.Length > WGActionLayoutRules.MaxKeyLength)
                Log.Error($"The action layout key of {proto.ID} is over {WGActionLayoutRules.MaxKeyLength} characters; its order can't be saved.");
            else
                keys.Add(layout.Key);
        }

        return keys;
    }
}
