namespace Content.Shared._WG.Cathedral.World;

/// <summary>What is heard of the Shard by somebody who is round it and not on it. Near is how clearly, 0 to 1.</summary>
public readonly record struct WGShardAfar(float Near, bool Breathes, bool Sings, bool Rings, bool Alarm);
