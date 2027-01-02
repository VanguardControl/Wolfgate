using System.Numerics;
using Content.Shared.Instruments;
using Robust.Shared.Audio.Midi;
using Robust.Shared.Map;

namespace Content.Server._WG.Cathedral.Music;

/// <summary>On one of the Shard's people who has stopped to listen to somebody play. They hear nothing else but guns.</summary>
[RegisterComponent, Access(typeof(WGCathedralMusicSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGListeningComponent : Component
{
    /// <summary>Whoever plays, or what plays by itself.</summary>
    [ViewVariables]
    public EntityUid To;

    /// <summary>Where they stand to listen, and since when.</summary>
    [ViewVariables]
    public EntityCoordinates Place;

    [ViewVariables]
    public TimeSpan Since;

    /// <summary>They have come to where they stand.</summary>
    [ViewVariables]
    public bool There;
}

/// <summary>On a visitor who plays an instrument on the Shard's roads.</summary>
[RegisterComponent, Access(typeof(WGCathedralMusicSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGMusicianComponent : Component
{
    [ViewVariables]
    public EntityUid Instrument;

    /// <summary>The keys that are held down now.</summary>
    [ViewVariables]
    public readonly HashSet<int> Keys = new();

    /// <summary>When the last note was struck, and when the last one was struck or let go.</summary>
    [ViewVariables]
    public TimeSpan Fell, Last;

    /// <summary>They are still playing.</summary>
    [ViewVariables]
    public bool Plays;

    /// <summary>They stopped in the middle of a breath. Those who listened stand there until the bell, or until this if there is none.</summary>
    [ViewVariables]
    public TimeSpan? Waits;

    /// <summary>What they play is being kept, to be played again across the world.</summary>
    [ViewVariables]
    public WGEcho? Kept;
}

/// <summary>On the Shard's ground: who has heard whose tune since it last rose, and what will be played again.</summary>
[RegisterComponent, Access(typeof(WGCathedralMusicSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralMusicComponent : Component
{
    [ViewVariables]
    public readonly HashSet<(EntityUid Listener, EntityUid Player)> Knows = new();

    [ViewVariables]
    public readonly List<WGEcho> Echoes = new();
}

/// <summary>One stretch of somebody's playing: where across the world it is played again, by what, and what.</summary>
public sealed class WGEcho
{
    /// <summary>From the middle of the world.</summary>
    public required Vector2 At;
    public required EntityUid Instrument;
    public readonly Queue<(TimeSpan When, RobustMidiEvent[] Notes)> Notes = new();

    /// <summary>Whoever played it goes on playing.</summary>
    public bool Open = true;
    public bool Playing;
    public TimeSpan Ends;
}
