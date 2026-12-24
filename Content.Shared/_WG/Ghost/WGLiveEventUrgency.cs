using Robust.Shared.Serialization;

namespace Content.Shared._WG.GhostEvents;

/// <summary>How pressing a live event is.</summary>
[Serializable, NetSerializable]
public enum WGLiveEventUrgency : byte
{
    Quiet,
    Notable,
    Urgent,
}
