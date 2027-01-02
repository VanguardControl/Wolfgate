using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.Sight;

/// <summary>Somebody has scratched a sign into the ground.</summary>
[Serializable, NetSerializable]
public sealed partial class WGScratchMarkDoAfterEvent : DoAfterEvent
{
    /// <summary>Which of the signs it is.</summary>
    public int Sign;

    public WGScratchMarkDoAfterEvent(int sign)
    {
        Sign = sign;
    }

    private WGScratchMarkDoAfterEvent()
    {
    }

    public override DoAfterEvent Clone() => this;
}

/// <summary>Somebody has scraped a sign away.</summary>
[Serializable, NetSerializable]
public sealed partial class WGScrapeMarkDoAfterEvent : SimpleDoAfterEvent;
