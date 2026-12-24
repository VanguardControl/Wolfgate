using Robust.Shared.Serialization;

namespace Content.Shared.Silicons.Borgs;

[Serializable, NetSerializable]
public enum BorgUiKey : byte
{
    Key
}

[Serializable, NetSerializable]
public sealed class BorgBuiState : BoundUserInterfaceState
{
    public float ChargePercent;

    public bool HasBattery;

    // WOLFGATE(Cyborgs) START: SS13-style item tray, module slots and installed upgrades
    public bool WgSs13Mode;

    public List<BorgTrayItemState> Tray = new();

    public List<NetEntity> TraySlots = new();

    public List<string> TraySlotPrototypes = new();

    public List<string> TraySlotNames = new();

    public List<bool> TraySlotAvailable = new();

    public List<int> TraySlotStackCounts = new();

    public List<bool> TraySlotRefillable = new();

    public int TraySlotCount = 3;

    public int TrayActiveSlot = -1;

    public List<BorgUpgradeState> Upgrades = new();
    // WOLFGATE END

    public BorgBuiState(float chargePercent, bool hasBattery)
    {
        ChargePercent = chargePercent;
        HasBattery = hasBattery;
    }
}

[Serializable, NetSerializable]
public sealed class BorgEjectBrainBuiMessage : BoundUserInterfaceMessage
{

}

[Serializable, NetSerializable]
public sealed class BorgEjectBatteryBuiMessage : BoundUserInterfaceMessage
{

}

[Serializable, NetSerializable]
public sealed class BorgSetNameBuiMessage : BoundUserInterfaceMessage
{
    public string Name;

    public BorgSetNameBuiMessage(string name)
    {
        Name = name;
    }
}

[Serializable, NetSerializable]
public sealed class BorgRemoveModuleBuiMessage : BoundUserInterfaceMessage
{
    public NetEntity Module;

    public BorgRemoveModuleBuiMessage(NetEntity module)
    {
        Module = module;
    }
}

// WOLFGATE(Cyborgs) START: tray and upgrade UI
/// <summary>One piece of equipment in the cyborg's module tray.</summary>
[Serializable, NetSerializable]
public sealed class BorgTrayItemState
{
    public NetEntity Module;
    public NetEntity Item;
    public int Index;
    public bool Droppable;
    public bool Active;
    public bool Available = true;
    public int StackCount;
    public bool Refillable;
    public string Name = string.Empty;
    public string Prototype = string.Empty;

    public BorgTrayItemState()
    {
    }

    public BorgTrayItemState(NetEntity module,
        NetEntity item,
        int index,
        bool droppable,
        bool active,
        bool available,
        int stackCount,
        bool refillable,
        string name,
        string prototype)
    {
        Module = module;
        Item = item;
        Index = index;
        Droppable = droppable;
        Active = active;
        Available = available;
        StackCount = stackCount;
        Refillable = refillable;
        Name = name;
        Prototype = prototype;
    }
}

/// <summary>One upgrade installed in the cyborg's chassis.</summary>
[Serializable, NetSerializable]
public sealed class BorgUpgradeState
{
    public NetEntity Entity;
    public string Name = string.Empty;
    public bool Removable = true;
    public bool Active = true;

    public BorgUpgradeState()
    {
    }

    public BorgUpgradeState(NetEntity entity, string name, bool removable)
    {
        Entity = entity;
        Name = name;
        Removable = removable;
    }
}

/// <summary>Selects a piece of equipment from the tray as an active hand.</summary>
[Serializable, NetSerializable]
public sealed class BorgSelectTrayItemBuiMessage : BoundUserInterfaceMessage
{
    public NetEntity Module;
    public NetEntity Item;
    public int Index;
    public bool Droppable;

    public BorgSelectTrayItemBuiMessage(NetEntity module, int index, NetEntity item, bool droppable = false)
    {
        Module = module;
        Item = item;
        Index = index;
        Droppable = droppable;
    }

    public BorgSelectTrayItemBuiMessage(NetEntity module, int index, bool droppable = false) : this(module, index, default, droppable)
    {
    }

    public BorgSelectTrayItemBuiMessage(NetEntity item) : this(default, -1, item)
    {
    }
}

/// <summary>Clears one of the three module slots.</summary>
[Serializable, NetSerializable]
public sealed class BorgClearTraySlotBuiMessage : BoundUserInterfaceMessage
{
    public int Slot;

    public BorgClearTraySlotBuiMessage(int slot)
    {
        Slot = slot;
    }
}

/// <summary>Removes an installed upgrade from the chassis.</summary>
[Serializable, NetSerializable]
public sealed class BorgRemoveUpgradeBuiMessage : BoundUserInterfaceMessage
{
    public NetEntity Upgrade;

    public BorgRemoveUpgradeBuiMessage(NetEntity upgrade)
    {
        Upgrade = upgrade;
    }
}
// WOLFGATE END
