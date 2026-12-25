using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Physics.Dynamics;

namespace Content.Client._WG.Engine;

/// <summary>
/// Uses a type, a method and a field only Lupine has, to show the official engine check fail.
/// </summary>
public static class LupineOnlyReference
{
    public static bool Uses(MapLoaderSystem loader, FixtureProxy proxy, EntityUid map)
    {
        proxy.ForceRequeue = loader.IsStaging(map);
        return proxy.ForceRequeue;
    }

    public static string Source(StagedGridLoad load) => load.Source;
}