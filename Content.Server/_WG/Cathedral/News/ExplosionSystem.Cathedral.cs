using Content.Server._WG.Cathedral.News;

namespace Content.Server.Explosion.EntitySystems;

public sealed partial class ExplosionSystem
{
    /// <summary>Knows on the Shard whose a blast is. Its damage names nobody.</summary>
    [Dependency] private WGLastBlowSystem _wgBlows = default!;
}
