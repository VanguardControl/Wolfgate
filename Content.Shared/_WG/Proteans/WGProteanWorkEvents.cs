using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Proteans;

/// <summary>A Protean pours part of itself into a breach, or draws a patch back in.</summary>
public sealed partial class WGProteanPlugActionEvent : WorldTargetActionEvent;

/// <summary>A Protean lays a hand on a door or an item to feel it out.</summary>
public sealed partial class WGProteanFeelActionEvent : EntityTargetActionEvent;

/// <summary>A Protean eats something: loose material or furniture.</summary>
public sealed partial class WGProteanEatActionEvent : EntityTargetActionEvent;

/// <summary>A Protean folds down into its seed.</summary>
public sealed partial class WGProteanFoldActionEvent : InstantActionEvent;

/// <summary>A folded Protean stands up.</summary>
public sealed partial class WGProteanUnfoldActionEvent : InstantActionEvent;

/// <summary>Completes plugging a breach; raised on the Protean.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanPlugDoAfterEvent : DoAfterEvent
{
    [DataField]
    public NetEntity Grid;

    [DataField]
    public Vector2i Tile;

    public WGProteanPlugDoAfterEvent(NetEntity grid, Vector2i tile)
    {
        Grid = grid;
        Tile = tile;
    }

    private WGProteanPlugDoAfterEvent()
    {
    }

    public override DoAfterEvent Clone() => this;
}

/// <summary>Completes a Protean drawing a patch back in; raised on the patch.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanTakeUpDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Completes feeling out a door or an item; raised on the Protean.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanFeelDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Completes a bite out of furniture; raised on the Protean and repeated until it is full or the thing is gone.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanChewDoAfterEvent : DoAfterEvent
{
    /// <summary>Bites taken so far.</summary>
    [DataField]
    public int Bites;

    public override DoAfterEvent Clone()
    {
        return new WGProteanChewDoAfterEvent { Bites = Bites };
    }
}

/// <summary>Completes folding down; raised on the Protean.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanFoldDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Completes standing up from a folded seed; raised on the Protean.</summary>
[Serializable, NetSerializable]
public sealed partial class WGProteanUnfoldDoAfterEvent : SimpleDoAfterEvent;
