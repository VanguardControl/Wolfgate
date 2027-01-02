#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Pair;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.Shards;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Psionics;

/// <summary>Writes bodies down and reads them back, as a zone's file and the way to the other server do.</summary>
internal static class WGPsionicTrip
{
    /// <summary>Takes everybody from where they are to somewhere else, all at once, and gives back their new bodies in the same order.</summary>
    /// <param name="warned">
    /// They leave by themselves, for the other server: whatever looks after a body is told first. Otherwise they were only
    /// written down, and the server they were on is no more.
    /// </param>
    /// <param name="after">How long they are in no world at all.</param>
    public static async Task<List<EntityUid>> Take(TestPair pair, IReadOnlyList<(EntityUid Body, EntityCoordinates To)> travellers, bool warned,
        float after = 0f)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var shards = server.System<WGShardSystem>();
        var maps = server.System<SharedMapSystem>();
        var packing = new List<Task<byte[]>>();
        EntityUid hold = default;
        await server.WaitPost(() =>
        {
            hold = maps.CreateMap();
            maps.SetPaused(hold, true);
            foreach (var (body, _) in travellers)
            {
                if (warned)
                    Warn(entMan, body);
                packing.Add(shards.Pack(body));
                server.System<SharedTransformSystem>().SetCoordinates(body, new EntityCoordinates(hold, default));
            }
        });
        await WaitFor(pair, () => packing.All(task => task.IsCompleted), "They were never packed.");
        var packed = await Task.WhenAll(packing);

        await server.WaitPost(() => entMan.DeleteEntity(hold));
        if (after > 0f)
            await pair.RunSeconds(after);

        var made = new EntityUid?[travellers.Count];
        var over = 0;
        await server.WaitPost(() =>
        {
            for (var i = 0; i < travellers.Count; i++)
            {
                var index = i;
                shards.Unpack(packed[i], $"traveller {i}", _ => travellers[index].To, null, TimeSpan.FromMinutes(1), (_, uid) =>
                {
                    made[index] = uid;
                    over++;
                });
            }
        });
        await WaitFor(pair, () => over == travellers.Count, "They were never unpacked.");
        Assert.That(made, Has.None.Null, "Somebody never came out.");
        return made.Select(uid => uid!.Value).ToList();
    }

    /// <summary>Tells whatever looks after a body that it is about to leave play.</summary>
    public static void Warn(IEntityManager entMan, EntityUid body)
    {
        entMan.EventBus.RaiseLocalEvent(body, new CryosleepBeforeMindRemovedEvent(body, null), true);
    }

    public static async Task WaitFor(TestPair pair, Func<bool> condition, string message, int ticks = 6000)
    {
        for (var tick = 0; tick < ticks && !condition(); tick++)
        {
            await pair.RunTicksSync(1);
        }

        Assert.That(condition(), message);
    }
}
