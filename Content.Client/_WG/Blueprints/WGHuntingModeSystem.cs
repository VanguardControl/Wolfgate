using Content.Shared._WG.Blueprints;
using Content.Shared.Research.Systems;

namespace Content.Client._WG.Blueprints;

/// <summary>Takes over from the server whether technology is hunted or bought with points.</summary>
public sealed partial class WGHuntingModeSystem : EntitySystem
{
    [Dependency] private SharedResearchSystem _research = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGHuntingModeEvent>(ev => _research.WGSetHunting(ev.Hunting));
    }
}
