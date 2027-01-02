using Content.Shared.DoAfter;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Relics;

/// <summary>The Unburnt Shroud has been laid over somebody.</summary>
[Serializable, NetSerializable]
public sealed partial class WGLayShroudDoAfterEvent : SimpleDoAfterEvent;

/// <summary>The Shipwright's Nail has been drawn out of a hull.</summary>
[Serializable, NetSerializable]
public sealed partial class WGDrawNailDoAfterEvent : SimpleDoAfterEvent;

/// <summary>The Shipwright's Nail has been driven in at a place.</summary>
[Serializable, NetSerializable]
public sealed partial class WGDriveNailDoAfterEvent : DoAfterEvent
{
    [DataField(required: true)]
    public NetCoordinates At;

    private WGDriveNailDoAfterEvent()
    {
    }

    public WGDriveNailDoAfterEvent(NetCoordinates at)
    {
        At = at;
    }

    /// <inheritdoc/>
    public override DoAfterEvent Clone() => this;
}
