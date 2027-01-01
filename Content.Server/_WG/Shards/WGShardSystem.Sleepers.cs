using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.Shards;

/// <summary>
/// Whose body is in which zone. Somebody who leaves the server stays where they are, asleep, and goes to disk with the
/// zone. When they come back the zone wakes and they are in their body again, after a restart as well.
/// </summary>
/// <remarks>
/// A body can be in the files of two zones, when somebody went from one to the other and the server died before both were
/// saved. The newer file counts; out of the other zone the body is taken when that is loaded, with all it carries.
/// </remarks>
public sealed partial class WGShardSystem
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private UserDbDataManager _userDb = default!;

    /// <summary>The zone each player's body was last saved in.</summary>
    private readonly Dictionary<NetUserId, WGShard> _sleepers = new();

    /// <summary>Players who are back and wait for their zone, and whether it has been asked for.</summary>
    private readonly Dictionary<NetUserId, bool> _returning = new();

    /// <summary>Spawns that wait until the list of zones is read.</summary>
    private readonly Dictionary<NetUserId, Action> _early = new();

    private void InitializeSleepers()
    {
        _players.PlayerStatusChanged += OnPlayerStatus;
        SubscribeLocalEvent<PlayerBeforeSpawnEvent>(OnBeforeSpawn);
    }

    /// <summary>The zone a player's body is in, if it was on disk there last. The zone may be awake.</summary>
    public bool TryGetSleeper(NetUserId user, [NotNullWhen(true)] out WGShard? shard) => _sleepers.TryGetValue(user, out shard);

    /// <summary>
    /// Has a player put back into the body that sleeps in a zone, waking the zone if need be. False if there is no such
    /// body. It happens by itself for whoever connects.
    /// </summary>
    public bool Return(ICommonSession player)
    {
        if (!_enabled || HasBody(player.UserId) || !_sleepers.ContainsKey(player.UserId) && FindSleeper(player.UserId) == null)
            return false;

        _returning.TryAdd(player.UserId, false);
        return true;
    }

    private void OnPlayerStatus(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.InGame)
            Return(args.Session);
        else if (args.NewStatus == SessionStatus.Disconnected)
        {
            _returning.Remove(args.Session.UserId);
            _early.Remove(args.Session.UserId);
        }
    }

    /// <summary>Nobody gets a second body while their own sleeps in a zone.</summary>
    private void OnBeforeSpawn(PlayerBeforeSpawnEvent args)
    {
        if (!args.Handled && Return(args.Player))
            args.Handled = true;
    }

    /// <summary>
    /// Puts a spawn off until the list of zones is read, as nobody knows before whether the player has a body in one. It is
    /// done as it is then, unless they have. False if there is nothing to wait for.
    /// </summary>
    public bool HoldSpawn(ICommonSession player, Action spawn)
    {
        if (!_enabled || Listed)
            return false;

        _early[player.UserId] = spawn;
        return true;
    }

    /// <summary>Once the list is read: back into their bodies with those who have one, and a new one for the others.</summary>
    private void LetIn()
    {
        foreach (var player in _players.Sessions)
        {
            if (player.Status == SessionStatus.InGame)
                Return(player);
        }

        var early = _early.ToList();
        _early.Clear();
        foreach (var (user, spawn) in early)
        {
            if (!_returning.ContainsKey(user) && !HasBody(user))
                spawn();
        }
    }

    /// <summary>Whether a player's mind is in anything but a ghost.</summary>
    private bool HasBody(NetUserId user)
    {
        return _minds.TryGetMind(user, out _, out var mind)
               && mind.OwnedEntity is { } body
               && !TerminatingOrDeleted(body)
               && !HasComp<GhostComponent>(body);
    }

    /// <summary>Whether the player a mind belongs to is on the server.</summary>
    private bool IsConnected(EntityUid? mind, [NotNullWhen(true)] out NetUserId? user)
    {
        user = CompOrNull<MindComponent>(mind)?.UserId;
        return user != null && _players.TryGetSessionById(user.Value, out var session) && session.Status != SessionStatus.Disconnected;
    }

    /// <summary>Writes on the bodies in a zone whose they are, and says who is in it.</summary>
    private HashSet<Guid> NoteSleepers(HashSet<EntityUid> things)
    {
        var users = new HashSet<Guid>();
        foreach (var uid in things)
        {
            if (CompOrNull<MindContainerComponent>(uid)?.Mind is { } mindId && TryComp<MindComponent>(mindId, out var mind) && mind.UserId is { } user)
                EnsureComp<WGShardSleeperComponent>(uid).User = user.UserId;
            else if (!TryComp<WGShardSleeperComponent>(uid, out var left))
                continue;
            else if (HasBody(new NetUserId(left.User)))
            {
                // They have given it up and live on in another.
                RemComp(uid, left);
                continue;
            }

            users.Add(Comp<WGShardSleeperComponent>(uid).User);
        }

        return users;
    }

    /// <summary>Brings the list of sleepers in line with the file of a zone that counts now.</summary>
    /// <param name="saved">Whether it was written just now, so that nobody can have been saved elsewhere since.</param>
    private void ListSleepers(WGShard shard, bool saved)
    {
        var here = SleepersIn(shard) ?? new HashSet<Guid>();
        foreach (var user in _sleepers.Where(pair => pair.Value == shard).Select(pair => pair.Key).Union(here.Select(id => new NetUserId(id))).ToList())
        {
            // Its file may have got older, so that somebody's newest is another zone's now.
            var at = saved && here.Contains(user.UserId)
                ? shard
                : _shards.Values.Where(other => SleepersIn(other)?.Contains(user.UserId) == true).MaxBy(other => other.File, StringComparer.Ordinal);
            if (at != null)
                _sleepers[user] = at;
            else
                _sleepers.Remove(user);
        }
    }

    /// <summary>Whose bodies are in the file of a zone that counts.</summary>
    private static HashSet<Guid>? SleepersIn(WGShard shard) => shard.File is { } file ? shard.People.GetValueOrDefault(file) : null;

    /// <summary>
    /// Goes over the people a zone was loaded with. Whoever is somewhere else by now is taken out, and whoever is on the
    /// server or was in this round gets their body back.
    /// </summary>
    private void TakeInSleepers(WGShard shard, EntityUid map)
    {
        var bodies = new List<(EntityUid Body, NetUserId User)>();
        var query = AllEntityQuery<WGShardSleeperComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var sleeper, out var xform))
        {
            if (xform.MapUid == map)
                bodies.Add((uid, new NetUserId(sleeper.User)));
        }

        foreach (var (body, user) in bodies)
        {
            if (HasBody(user) || _sleepers.TryGetValue(user, out var other) && other != shard)
            {
                // The dead don't walk off with anything, so theirs is no copy.
                if (_mobs.IsDead(body))
                {
                    RemComp<WGShardSleeperComponent>(body);
                    continue;
                }

                Log.Info($"{ToPrettyString(body)} in {shard} is an old copy: its player went elsewhere after this file was written. Taken out.");
                Del(body);
                continue;
            }

            _sleepers[user] = shard;
            if (!_minds.TryGetMind(user, out var mindId, out var mind) || IsConnected(mindId, out _))
                continue;

            // Still away. The mind waits in the body, as it does in every body whose player has left.
            _minds.TransferTo(mindId.Value, body, ghostCheckOverride: true, createGhost: false, mind: mind);
        }
    }

    /// <summary>
    /// Takes the minds out of the bodies that are about to be deleted because they are on disk. Without this their players
    /// would become ghosts.
    /// </summary>
    private void SendToSleep(EntityUid map)
    {
        var asleep = new List<EntityUid>();
        var query = AllEntityQuery<WGShardSleeperComponent, MindContainerComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var mind, out var xform))
        {
            if (xform.MapUid == map && mind.Mind is { } mindId && !IsConnected(mindId, out _))
                asleep.Add(mindId);
        }

        foreach (var mindId in asleep)
        {
            _minds.UnVisit(mindId);
            _minds.TransferTo(mindId, null, createGhost: false);
        }
    }

    /// <summary>Wakes the zones of those who are back, and puts them into their bodies.</summary>
    private void LetReturn()
    {
        if (_returning.Count == 0 || _ticker is { DummyTicker: false, RunLevel: not GameRunLevel.InRound })
            return;

        foreach (var (user, asked) in _returning.ToList())
        {
            if (!_players.TryGetSessionById(user, out var player) || HasBody(user))
            {
                _returning.Remove(user);
                continue;
            }

            if (!_userDb.IsLoadComplete(player))
                continue;

            if (FindSleeper(user) is { } body)
            {
                _returning.Remove(user);
                PutBack(player, body);
                continue;
            }

            if (!_sleepers.TryGetValue(user, out var shard))
            {
                _returning.Remove(user);
                continue;
            }

            var attempt = new WGShardReturnAttemptEvent(shard);
            RaiseLocalEvent(ref attempt);
            if (attempt.NotYet)
                continue;

            switch (shard.State)
            {
                case WGShardState.Awake:
                    Log.Info($"The body {player} left in {shard} is no longer there.");
                    _sleepers.Remove(user);
                    break;
                case WGShardState.Stored when asked && shard is { Busy: false, Fault: { } fault }:
                    Log.Error($"{player} can't get back into {shard}: {fault}");
                    _returning.Remove(user);
                    break;
                case WGShardState.Stored when !asked:
                    _returning[user] = true;
                    Wake(shard);
                    break;
                case WGShardState.Leaving:
                    Wake(shard);
                    break;
            }
        }
    }

    /// <summary>The body a player left somewhere where time runs, or null.</summary>
    private EntityUid? FindSleeper(NetUserId user)
    {
        var query = EntityQueryEnumerator<WGShardSleeperComponent, TransformComponent>();
        while (query.MoveNext(out var body, out var sleeper, out var xform))
        {
            if (sleeper.User == user.UserId && xform.MapUid != null && !TerminatingOrDeleted(body))
                return body;
        }

        return null;
    }

    private void PutBack(ICommonSession player, EntityUid body)
    {
        if (!_minds.TryGetMind(player.UserId, out var mindId, out _))
            mindId = _minds.CreateMind(player.UserId, Name(body));

        _minds.TransferTo(mindId.Value, body, ghostCheckOverride: true, createGhost: false);
        _ticker.PlayerJoinGame(player, silent: true);
        Log.Info($"{player} is back in {ToPrettyString(body)}.");
        var ev = new WGShardSleeperWokeEvent(player.UserId, body);
        RaiseLocalEvent(body, ref ev, true);
    }
}