using Content.Shared.Inventory;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.PlayerPanel.Inventory;

/// <summary>The Inventory tab's ids, as its two halves share them.</summary>
public static class WGCarriedIds
{
    public const string Section = "Inventory";

    public const string Move = "Move";
    public const string ForceOff = "ForceOff";
    public const string Take = "Take";
    public const string Give = "Give";
    public const string Delete = "Delete";
    public const string Strip = "Strip";
    public const string Dress = "Dress";
    public const string SaveOutfit = "SaveOutfit";
    public const string WearOutfit = "WearOutfit";
    public const string Charge = "Charge";
}

/// <summary>The kinds of places a thing can be in, or be put.</summary>
[Serializable, NetSerializable]
public enum WGCarriedKind : byte
{
    /// <summary>An inventory slot.</summary>
    Slot,
    Hand,

    /// <summary>In another thing, such as a bag or a PDA.</summary>
    Inside,

    /// <summary>An implant in the body.</summary>
    Implant,

    // A cyborg's.
    Module,
    Cell,
    Brain,

    /// <summary>On the floor around them.</summary>
    Floor,
}

/// <summary>A place to put something.</summary>
/// <param name="Id">The slot or hand; empty for a place there is only one of.</param>
/// <param name="Holder">The thing it goes into, for <see cref="WGCarriedKind.Inside"/>.</param>
[Serializable, NetSerializable]
public sealed record WGCarriedPlace(WGCarriedKind Kind, string Id = "", NetEntity Holder = default);

/// <summary>A thing somebody carries, or that lies beside them.</summary>
/// <param name="Name">Only where it isn't the prototype's own name, which the client has.</param>
/// <param name="Amount">How many are in the stack; 1 for what doesn't stack.</param>
/// <param name="Inside">How many things are directly in it.</param>
/// <param name="Holds">Whether things can be put in it.</param>
/// <param name="Held">Why it can't be taken away, in words; null when it can.</param>
/// <param name="Never">It can't be forced off either.</param>
[Serializable, NetSerializable]
public sealed record WGCarriedItem(NetEntity Uid, string? Name, string Prototype, int Amount, int Inside, bool Holds, string? Held, bool Never);

/// <summary>A slot, a hand or a part of a cyborg, with what is in it.</summary>
/// <param name="Texture">The picture of the empty slot, in the interface theme.</param>
/// <param name="Cell">Where it stands on the figure, as in the strip window.</param>
/// <param name="Fits">What clothing goes there.</param>
[Serializable, NetSerializable]
public sealed record WGCarriedSpot(WGCarriedPlace Place, string Name, string Texture, Vector2i Cell, SlotFlags Fits, WGCarriedItem? Item);

/// <summary>What is in a thing the viewer has opened.</summary>
/// <param name="Total">How many there are; the list has as many as were asked for.</param>
[Serializable, NetSerializable]
public sealed record WGCarriedBranch(NetEntity Holder, List<WGCarriedItem> Items, int Total);

/// <summary>Something the search found.</summary>
/// <param name="Path">The things it is in, from the outside in, or the slot it is in.</param>
[Serializable, NetSerializable]
public sealed record WGCarriedHit(WGCarriedItem Item, string Path);

/// <summary>The outfit staff saved for the shift.</summary>
[Serializable, NetSerializable]
public sealed record WGCarriedOutfit(string By, TimeSpan At, int Pieces);

/// <summary>
/// The Inventory tab: what they wear and hold, and of everything else only what the viewer has opened or searched for.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGCarriedData : WGPlayerPanelData
{
    public List<WGCarriedSpot> Spots = new();
    public List<WGCarriedItem> Implants = new();
    public List<WGCarriedBranch> Open = new();

    /// <summary>What lies around them; null while the viewer hasn't opened it.</summary>
    public WGCarriedBranch? Floor;

    /// <summary>The search the hits are for; empty without one.</summary>
    public string Search = string.Empty;
    public List<WGCarriedHit> Hits = new();
    public int HitsTotal;

    public bool Cyborg;
    public int MaxModules;

    /// <summary>How full a cyborg's power cell is, in percent; null without one.</summary>
    public int? Charge;

    public WGCarriedOutfit? Outfit;
}

/// <summary>A thing the viewer has opened, and how many rows of it they want.</summary>
[Serializable, NetSerializable]
public sealed record WGCarriedOpened(NetEntity Holder, int Rows);

/// <summary>What the viewer has opened and searches for.</summary>
[Serializable, NetSerializable]
public sealed class WGCarriedLook : WGPlayerPanelArgs
{
    /// <summary>Rows sent of an opened thing, and how many more each time the viewer asks.</summary>
    public const int RowStep = 40;

    /// <summary>The most rows of one thing, and the most things open at once.</summary>
    public const int MaxRows = 1000;
    public const int MaxOpen = 60;

    /// <summary>The most hits of a search.</summary>
    public const int MaxHits = 50;
    public const int MaxSearch = 60;

    public List<WGCarriedOpened> Open = new();

    /// <summary>How many things on the floor to list; 0 while that is closed.</summary>
    public int Floor;

    public string Search = string.Empty;
}

/// <summary>Which thing to put where.</summary>
[Serializable, NetSerializable]
public sealed class WGCarriedMoveArgs(NetEntity item, WGCarriedPlace to) : WGPlayerPanelArgs
{
    public readonly NetEntity Item = item;
    public readonly WGCarriedPlace To = to;
}

/// <summary>Which thing an action is about.</summary>
[Serializable, NetSerializable]
public sealed class WGCarriedItemArgs(NetEntity item) : WGPlayerPanelArgs
{
    public readonly NetEntity Item = item;
}

/// <summary>A new thing, by its prototype, and where it goes.</summary>
[Serializable, NetSerializable]
public sealed class WGCarriedGiveArgs(string prototype, WGCarriedPlace to) : WGPlayerPanelArgs
{
    public readonly string Prototype = prototype;
    public readonly WGCarriedPlace To = to;
}
