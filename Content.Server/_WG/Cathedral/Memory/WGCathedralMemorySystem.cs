using System.Linq;
using Content.Server._WG.Cathedral.Chapels;
using Content.Server._WG.Cathedral.Crypts;
using Content.Server._WG.Cathedral.Faces;
using Content.Server._WG.Cathedral.Nave;
using Content.Server._WG.Cathedral.Strange;
using Content.Server._WG.Cathedral.World;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared._WG.Cathedral.World;
using Content.Shared.GameTicking;

namespace Content.Server._WG.Cathedral.Memory;

/// <summary>Saves how the Shard stood at round end and reads it back when its gate is placed.</summary>
public sealed partial class WGCathedralMemorySystem : EntitySystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private WGCathedralChapelSystem _chapels = default!;
    [Dependency] private WGCathedralFacesSystem _faces = default!;
    [Dependency] private WGCathedralPewSystem _pews = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;
    [Dependency] private WGLastRecorderSystem _recorder = default!;
    [Dependency] private WGMeasuredShipSystem _measured = default!;

    /// <summary>What it has of the last round; null if there is nothing, or it hasn't been read yet.</summary>
    [ViewVariables]
    public WGCathedralMemory? Last { get; private set; }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Last = null);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevel);
        SubscribeLocalEvent<WGCathedralWorldComponent, MapInitEvent>(OnGate);
    }

    private void OnRunLevel(GameRunLevelChangedEvent args)
    {
        // A round it was never made in leaves what there was before.
        if (args.New == GameRunLevel.PostRound && Now() is { } now)
            Save(_ticker.RoundId, now);
    }

    private void OnGate(Entity<WGCathedralWorldComponent> ent, ref MapInitEvent args)
    {
        if (Last == null)
            Load(_ticker.RoundId);
    }

    /// <summary>What there is to remember of the Shard as it stands; null if there is none.</summary>
    public WGCathedralMemory? Now()
    {
        if (!_chapels.TryGet(out _, out var chapels))
            return null;

        // Nobody having been there leaves what was said before.
        var memory = new WGCathedralMemory { Said = _recorder.Newest ?? Last?.Said };
        memory.Broken.AddRange(chapels.Chapels.Where(chapel => chapel.State == WGChapelState.Broken).Select(chapel => chapel.Kind));
        memory.Turned.AddRange(chapels.Chapels.Where(chapel => chapel.State == WGChapelState.Turned).Select(chapel => chapel.Kind));
        memory.Faces.AddRange(_faces.Worst());
        memory.Ships.AddRange((Last?.Ships ?? new()).Concat(_measured.LeftBehind()).TakeLast(WGCathedralMemory.ShipsKept));
        if (_pews.TryGet(out var nave))
        {
            memory.Pews = nave.Value.Comp.Count;
            memory.Precentor = _pews.PrecentorName(nave.Value);
        }

        if (_world.TryGetWorld(out var world))
            memory.Feast.AddRange(world.Value.Comp.Before.Concat(world.Value.Comp.Kept).TakeLast(WGCathedralMemory.Feasts));
        return memory;
    }

    /// <summary>Has it remember something else of the last round, or nothing.</summary>
    public void Remember(WGCathedralMemory? memory)
    {
        Last = memory;
        if (_world.TryGetWorld(out var world))
            _world.KeptBefore(world.Value, memory?.Feast ?? new List<string>());
    }

    /// <summary>Forgets every round there has been, and whoever it knows by sight in this one.</summary>
    public async void Clear()
    {
        Remember(null);
        _faces.Forget();
        try
        {
            await _db.ClearCathedralMarksAsync();
        }
        catch (Exception e)
        {
            Log.Error($"What the Shard remembers couldn't be cleared: {e}");
        }
    }

    /// <summary>Takes a character's last words out of what is kept of earlier rounds.</summary>
    public async void ForgetWords(string name)
    {
        try
        {
            await _db.RemoveCathedralMarksAsync(WGCathedralMemory.SaidKind, name + WGCathedralMemory.Colon);
        }
        catch (Exception e)
        {
            Log.Error($"What {name} said couldn't be cleared: {e}");
        }
    }

    private async void Save(int round, WGCathedralMemory memory)
    {
        try
        {
            await _db.SaveCathedralMarksAsync(round, memory.Write());
        }
        catch (Exception e)
        {
            Log.Error($"What the Shard remembers of round {round} couldn't be saved: {e}");
        }
    }

    private async void Load(int round)
    {
        try
        {
            var marks = await _db.GetCathedralMarksAsync(round, DateTime.UtcNow - WGCathedralMemory.Lasts);
            if (marks.Count == 0 || round != _ticker.RoundId || Last != null)
                return;

            Remember(WGCathedralMemory.Read(marks));
            Log.Info($"The Shard remembers the last round: {string.Join(", ", marks.Select(mark => $"{mark.Kind} {mark.Value}"))}.");
        }
        catch (Exception e)
        {
            Log.Error($"What the Shard remembers couldn't be read: {e}");
        }
    }
}
