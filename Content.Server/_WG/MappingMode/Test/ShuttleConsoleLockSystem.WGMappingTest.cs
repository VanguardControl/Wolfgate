using Content.Shared.Shuttles.Components;

namespace Content.Server.Shuttles.Systems;

/// <summary>Console locks on the ship of a mapping session's live test.</summary>
public sealed partial class ShuttleConsoleLockSystem
{
    /// <summary>
    /// Ties every console on a live test's ship to that ship, as buying it would, but leaves it unlocked so a tester
    /// can fly at once.
    /// </summary>
    public void WgTieTestShip(EntityUid ship)
    {
        var id = ship.ToString();

        // All, not just unpaused: the test's maps don't run yet.
        var query = AllEntityQuery<ShuttleConsoleLockComponent, TransformComponent>();
        while (query.MoveNext(out _, out var console, out var xform))
        {
            if (xform.GridUid == ship)
                console.ShuttleId = id;
        }

        SetGridLockState(ship, false, id);
    }
}
