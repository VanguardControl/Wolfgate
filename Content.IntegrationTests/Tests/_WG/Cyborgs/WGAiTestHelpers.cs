#nullable enable
using System.Linq;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Cyborgs;

/// <summary>Shared set-up for the AI tests.</summary>
public static class WGAiTestHelpers
{
    /// <summary>Spawns an AI core, bolts it down and returns the AI in it.</summary>
    public static EntityUid SpawnAi(IEntityManager entMan, EntityCoordinates coords, string proto = "PlayerStationAiVessel")
    {
        var core = entMan.SpawnAttachedTo(proto, coords);
        var xform = entMan.GetComponent<TransformComponent>(core);
        if (!xform.Anchored)
            entMan.System<SharedTransformSystem>().AnchorEntity((core, xform));

        Assert.That(entMan.System<SharedStationAiSystem>().TryGetHeld(new Entity<StationAiCoreComponent?>(core, null), out var brain),
            "The core spawned empty.");
        return brain;
    }

    /// <summary>The right-click entry on an entity with which an AI's player leaves the core, or null if this user gets none.</summary>
    public static Verb? LeaveVerb(IEntityManager entMan, EntityUid target, EntityUid user)
    {
        return entMan.System<SharedVerbSystem>().GetLocalVerbs(target, user, typeof(InteractionVerb))
            .FirstOrDefault(verb => verb.Text == Loc.GetString("wg-ai-core-leave-title"));
    }

    /// <summary>Nobody looks through something that is deleted.</summary>
    public static void AssertNoDeadTargets(IEntityManager entMan)
    {
        var eyes = entMan.AllEntityQueryEnumerator<EyeComponent>();
        while (eyes.MoveNext(out var uid, out var eye))
        {
            Assert.That(eye.Target == null || entMan.EntityExists(eye.Target), Is.True, $"{entMan.ToPrettyString(uid)} looks through the deleted {eye.Target}.");
        }
    }
}
