using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.Guidebook.Signals;
using Content.Server.Database;
using Content.Shared._WG.ActionLayouts;
using Content.Shared._WG.Prototypes;
using Content.Shared.Actions;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map.Events;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.ActionLayouts;

/// <summary>
/// Keeps each connected player's saved action bar orders: loaded from the database while they connect, sent to their
/// client once, and written when their client sends a changed one. Bodies play no part here, so changing body can't
/// mix up or lose an order.
/// </summary>
public sealed partial class WGActionLayoutSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private UserDbDataManager _userDb = default!;

    /// <summary>The most saves taken from a player per <see cref="SaveWindow"/>; the rest are dropped.</summary>
    public const int SavesPerWindow = 20;

    public static readonly TimeSpan SaveWindow = TimeSpan.FromSeconds(30);

    /// <summary>The orders of each connected player whose rows were read, by layout key.</summary>
    private readonly Dictionary<NetUserId, Dictionary<string, List<string>>> _layouts = new();

    private readonly WGGuideRateLimiter _limit = new(SavesPerWindow, SaveWindow);

    /// <summary>Every key an entity prototype sets, read when first needed.</summary>
    private HashSet<string>? _keys;

    /// <summary>Entity prototypes renamed in the map migration files, read when first needed.</summary>
    private IReadOnlyDictionary<string, string>? _renamed;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGActionLayoutSaveEvent>(OnSave);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        _players.PlayerStatusChanged += OnStatusChanged;
        _userDb.AddOnLoadPlayer(LoadPlayer);
        _userDb.AddOnPlayerDisconnect(OnDisconnect);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _players.PlayerStatusChanged -= OnStatusChanged;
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

    /// <summary>Whether some entity prototype uses this layout key.</summary>
    public bool IsKey(string key)
    {
        return (_keys ??= FindKeys()).Contains(key);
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
            if (layouts.Remove(key))
                _ = WriteAsync(user, key, null);

            return true;
        }

        if (layouts.TryGetValue(key, out var saved) && saved.SequenceEqual(order))
            return true;

        layouts[key] = order;
        _ = WriteAsync(user, key, WGActionLayoutStore.Serialize(order));
        return true;
    }

    private void OnSave(WGActionLayoutSaveEvent ev, EntitySessionEventArgs args)
    {
        TakeSave(args.SenderSession, ev);
    }

    /// <summary>Handles a save a player's client sent. False when it came too often or isn't one a client may send.</summary>
    public bool TakeSave(ICommonSession player, WGActionLayoutSaveEvent ev)
    {
        if (!IsLoaded(player.UserId) || !_limit.TryTake(player.UserId, _timing.RealTime))
            return false;

        if (TrySave(player.UserId, ev.Key, ev.Actions))
            return true;

        // An unmodified client never sends one of these.
        Log.Info($"{player.Name} sent an action bar order that can't be saved.");
        return false;
    }

    /// <summary>
    /// Reads a player's rows while they connect. A failed read only leaves them without saved orders: throwing here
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
                _renamed ??= FindRenamed(), IsKey, IsAction, out unreadable);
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

        Send(player);
    }

    /// <summary>Writes one order, or deletes it when <paramref name="data"/> is null. A failure is logged, not retried.</summary>
    private async Task WriteAsync(NetUserId user, string key, string? data)
    {
        try
        {
            if (data != null)
            {
                await _db.SaveActionLayoutAsync(user.UserId, key, data);
                return;
            }

            // Rows from before a rename go too, or the next load would bring one back.
            var keys = WGLegacyPrototypeIds.ActionLayoutKeys.Where(k => k.Value == key).Select(k => k.Key).Append(key);
            await _db.DeleteActionLayoutsAsync(user.UserId, keys.ToArray());
        }
        catch (Exception e)
        {
            Log.Error($"Could not save the action bar order of {user} for {key}: {e}");
        }
    }

    /// <summary>Sends a player their orders once both the rows are read and their client is in the game, whichever is last.</summary>
    private void Send(ICommonSession player)
    {
        if (player.Status == SessionStatus.InGame && _layouts.TryGetValue(player.UserId, out var layouts))
            RaiseNetworkEvent(new WGActionLayoutStateEvent { Layouts = new Dictionary<string, List<string>>(layouts) }, player);
    }

    private void OnStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.InGame)
            Send(args.Session);
    }

    private void OnDisconnect(ICommonSession player)
    {
        _layouts.Remove(player.UserId);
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

    /// <summary>The renames loading a map would apply.</summary>
    private Dictionary<string, string> FindRenamed()
    {
        var ev = new BeforeEntityReadEvent();
        RaiseLocalEvent(ev);
        return ev.RenamedPrototypes;
    }
}
