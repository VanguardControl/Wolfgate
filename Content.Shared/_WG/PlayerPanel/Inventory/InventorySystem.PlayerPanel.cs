using System.Diagnostics.CodeAnalysis;

namespace Content.Shared.Inventory;

/// <summary>What staff ask from the Player Panel, which works from anywhere and by nobody's hands.</summary>
public abstract partial class InventorySystem
{
    /// <summary>Set while staff ask: nobody has to reach the wearer then.</summary>
    private bool _wgFromAnywhere;

    /// <summary>
    /// Whether something fits a slot of somebody by the game's own rules. The thing stands in for whoever puts it on, so
    /// neither cuffs, a stun nor death of the wearer matter.
    /// </summary>
    public bool WGStaffCanEquip(EntityUid target, EntityUid item, string slot, [NotNullWhen(false)] out string? reason)
    {
        _wgFromAnywhere = true;
        try
        {
            return CanEquip(item, target, item, slot, out reason);
        }
        finally
        {
            _wgFromAnywhere = false;
        }
    }

    /// <summary>Whether what is in a slot of somebody comes off, by the game's own rules for being stripped.</summary>
    public bool WGStaffCanUnequip(EntityUid target, EntityUid item, string slot, [NotNullWhen(false)] out string? reason)
    {
        _wgFromAnywhere = true;
        try
        {
            return CanUnequip(item, target, slot, out reason);
        }
        finally
        {
            _wgFromAnywhere = false;
        }
    }
}
