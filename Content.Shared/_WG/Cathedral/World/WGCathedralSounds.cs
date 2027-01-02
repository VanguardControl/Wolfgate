namespace Content.Shared._WG.Cathedral.World;

/// <summary>Long sounds the server plays to everybody at once. Clients read them beforehand: at its first note one would stall the picture.</summary>
public static class WGCathedralSounds
{
    /// <summary>As the Shard comes and as it goes, for the whole sector.</summary>
    public const string Arrives = "/Audio/_WG/Cathedral/Shard/arrives.ogg", Leaves = "/Audio/_WG/Cathedral/Shard/sinks.ogg";

    /// <summary>Its last breath, for whoever is on it.</summary>
    public const string Knell = "/Audio/_WG/Cathedral/Shard/knell.ogg";
}
