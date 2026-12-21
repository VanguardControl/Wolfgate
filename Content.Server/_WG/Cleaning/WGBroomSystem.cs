using Content.Shared._WG.Cleaning;

namespace Content.Server._WG.Cleaning;

/// <summary>
/// Handles the push broom sweeping mechanics. The broom sweeps items when used for a melee attack.
/// </summary>
public sealed class WGBroomSystem : EntitySystem
{
    private const int BroomPushLimit = 20;

    public override void Initialize()
    {
        base.Initialize();
        // Broom functionality is currently limited to basic melee attacks
        // Future enhancement: add sweep mechanics when wielded
    }
}
