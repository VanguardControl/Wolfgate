using Robust.Shared.Serialization;

namespace Content.Shared._WG.Cathedral.World;

/// <summary>One of the bells before the Shard rises: whoever is told hears it and sees the lights dip.</summary>
[Serializable, NetSerializable]
public sealed class WGCathedralTollEvent : EntityEventArgs;
