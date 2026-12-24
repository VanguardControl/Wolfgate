using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cyborgs;

/// <summary>One item shown in the cyborg's on-HUD module tray.</summary>
[Serializable, NetSerializable]
public sealed class WGBorgHudItemState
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

    public WGBorgHudItemState()
    {
    }

    public WGBorgHudItemState(NetEntity module,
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

/// <summary>Server to client: the complete state the cyborg HUD needs to draw the tray and module slots.</summary>
[Serializable, NetSerializable]
public sealed class WGBorgHudStateEvent : EntityEventArgs
{
    public NetEntity Borg;
    public List<WGBorgHudItemState> Tray = new();
    public List<string> SlotPrototypes = new();
    public List<string> SlotNames = new();
    public List<bool> SlotAvailable = new();
    public List<int> SlotStackCounts = new();
    public List<bool> SlotRefillable = new();
    public int SlotCount = 3;
    public int ActiveSlot = -1;
    public string ModelIcon = "standard";
    public bool Visible;
}

/// <summary>Client to server: send the HUD state for my currently attached cyborg.</summary>
[Serializable, NetSerializable]
public sealed class WGBorgHudRequestEvent : EntityEventArgs;

/// <summary>Client to server: load a tray entry into a module slot.</summary>
[Serializable, NetSerializable]
public sealed class WGBorgHudSelectEvent : EntityEventArgs
{
    public NetEntity Module;
    public int Index;
    public bool Droppable;

    public WGBorgHudSelectEvent(NetEntity module, int index, bool droppable)
    {
        Module = module;
        Index = index;
        Droppable = droppable;
    }
}

/// <summary>Client to server: make a module slot the active hand.</summary>
[Serializable, NetSerializable]
public sealed class WGBorgHudSlotEvent : EntityEventArgs
{
    public int Slot;

    public WGBorgHudSlotEvent(int slot)
    {
        Slot = slot;
    }
}

/// <summary>Client to server: store the item in the active module slot back in its module.</summary>
[Serializable, NetSerializable]
public sealed class WGBorgHudStoreEvent : EntityEventArgs;

/// <summary>Client to server: open the built-in modular interface PDA.</summary>
[Serializable, NetSerializable]
public sealed class WGBorgHudPdaEvent : EntityEventArgs;
