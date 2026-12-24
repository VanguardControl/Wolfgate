using Content.Shared._WG.RaceOni.OpenHands;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.MeleeCombat;

/// <summary>A mode that throws takes both hands. With anything in them, the blow is an ordinary one.</summary>
public sealed partial class WGMeleeCombatSystem
{
    [Dependency] private WGOpenHandsSystem _openHands = default!;

    /// <summary>Whether a body's bare hands wind up a heavy blow now, where others shove.</summary>
    public bool FistsWindUp(EntityUid uid)
    {
        return HasComp<WGMeleeCombatantComponent>(uid) && CurrentMode(uid, uid).BareHanded;
    }

    /// <summary>The first of a weapon's modes that doesn't throw.</summary>
    private WGMeleeModePrototype OrdinaryMode(IReadOnlyList<ProtoId<WGMeleeModePrototype>> modes)
    {
        foreach (var id in modes)
        {
            if (_proto.TryIndex(id, out var mode) && mode.ThrowDistance <= 0f)
                return mode;
        }

        return NoMode;
    }
}
