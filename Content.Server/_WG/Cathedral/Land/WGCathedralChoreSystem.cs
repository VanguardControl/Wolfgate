using System.Diagnostics;
using Content.Shared.GameTicking;

namespace Content.Server._WG.Cathedral.Land;

/// <summary>
/// Does what there is much of on the Shard, such as making its people, a little each tick and in the order it was asked
/// for. All of it in one tick would stop the whole round for a third of a second.
/// </summary>
public sealed partial class WGCathedralChoreSystem : EntitySystem
{
    /// <summary>Milliseconds of a tick after which the rest waits for the next one. One is always done.</summary>
    private const double Budget = 3;

    private readonly Queue<(Entity<WGCathedralLandComponent> Ground, Action<Entity<WGCathedralLandComponent>> Chore)> _chores = new();

    /// <summary>Whether all that was asked for is done.</summary>
    public bool Idle => _chores.Count == 0;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _chores.Clear());
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var began = Stopwatch.GetTimestamp();
        while (Next() && Stopwatch.GetElapsedTime(began).TotalMilliseconds < Budget)
        {
        }
    }

    /// <summary>Has something done on the Shard's ground as soon as there is time for it.</summary>
    public void Add(Entity<WGCathedralLandComponent> ground, Action<Entity<WGCathedralLandComponent>> chore)
    {
        _chores.Enqueue((ground, chore));
    }

    /// <summary>Does the next of them. False if there is none.</summary>
    private bool Next()
    {
        if (!_chores.TryDequeue(out var next))
            return false;

        if (TerminatingOrDeleted(next.Ground))
            return true;

        try
        {
            next.Chore(next.Ground);
        }
        catch (Exception e)
        {
            // The others don't wait for it.
            Log.Error($"Something on {ToPrettyString(next.Ground)} could not be done: {e}");
        }

        return true;
    }
}
