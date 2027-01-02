using System.Numerics;
using Robust.Shared.Map;

namespace Content.Server._WG.Cathedral.Hounds;

/// <summary>What one hound is about.</summary>
public enum WGHoundMood : byte
{
    /// <summary>On the road with its pack, or on its way back there.</summary>
    Line,

    /// <summary>Behind a gate of the Kennel, looking at whoever comes by.</summary>
    Pen,

    /// <summary>Out of its pen, with nobody to call it back.</summary>
    Loose,

    /// <summary>With somebody of its own.</summary>
    With,
}

/// <summary>One of the Kennel's hounds: a pet that the Coda took, with the name it had.</summary>
[RegisterComponent, Access(typeof(WGCathedralHoundSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGHoundComponent : Component
{
    /// <summary>The name on its collar.</summary>
    [ViewVariables]
    public string Name = string.Empty;

    [ViewVariables]
    public WGHoundMood Mood;

    /// <summary>The pack it walks with, or -1; and the gate it is behind, from 0.</summary>
    [ViewVariables]
    public int Pack = -1, Pen = -1;

    /// <summary>It was somebody's until this round, and stays with whoever first calls it.</summary>
    [ViewVariables]
    public bool Taken;

    /// <summary>Who it is with.</summary>
    [ViewVariables]
    public EntityUid? Of;

    /// <summary>It was given by the Kennel, and leads whoever it is with to those who are down.</summary>
    [ViewVariables]
    public bool Leads;

    /// <summary>Who said its name, and until when it sits and looks at them.</summary>
    [ViewVariables]
    public EntityUid? Hears;

    [ViewVariables]
    public TimeSpan Sits;

    /// <summary>Who has called it by its name already. It only works once.</summary>
    [ViewVariables]
    public readonly HashSet<EntityUid> Called = new();

    /// <summary>It stands where it is and looks at somebody.</summary>
    [ViewVariables]
    public bool Stares;

    public TimeSpan NextLead;
}

/// <summary>One of the beds in the Kennel, with the name of the hound that sleeps there burnt into the rim.</summary>
[RegisterComponent, Access(typeof(WGCathedralHoundSystem))]
public sealed partial class WGHoundBedComponent : Component
{
    [ViewVariables]
    public string Name = string.Empty;
}

/// <summary>The collars of everything the Kennel has had in it. That of an animal the Coda took this round is on top.</summary>
[RegisterComponent]
public sealed partial class WGCollarsComponent : Component;

/// <summary>A gate that meat can be held through. The hounds of a chapel that has fed from strangers' hands are theirs.</summary>
[RegisterComponent]
public sealed partial class WGHoundGateComponent : Component;

/// <summary>The cat on the Kennel's wall. It is never where it was once nobody looks.</summary>
[RegisterComponent, Access(typeof(WGCathedralHoundSystem))]
public sealed partial class WGKennelCatComponent : Component
{
    /// <summary>Where on the wall it sits.</summary>
    [ViewVariables]
    public readonly List<EntityCoordinates> Spots = new();
}

/// <summary>A pack following somebody's blood.</summary>
public sealed class WGHoundTrail
{
    public EntityUid Of;

    /// <summary>The point of it they make for, and when it was bled.</summary>
    public Vector2 At;
    public TimeSpan Bled;

    /// <summary>When they are there at the latest, or have looked about them for long enough.</summary>
    public TimeSpan Due;

    /// <summary>There is nothing more to smell from here.</summary>
    public bool Cold;

    /// <summary>They have come to whoever it is of, and looked at them.</summary>
    public bool Met;
}

/// <summary>One pack of four and what it is on to.</summary>
public sealed class WGHoundPack
{
    public int Number;
    public WGHoundTrail? Trail;

    /// <summary>The newest blood of each visitor that they have been to.</summary>
    public readonly Dictionary<EntityUid, TimeSpan> Smelt = new();

    /// <summary>When one of them is called by its name again.</summary>
    public TimeSpan NextCall;
}

/// <summary>On the Shard's ground: the packs on its roads, and the blood that lies on it.</summary>
[RegisterComponent, Access(typeof(WGCathedralHoundSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralHoundsComponent : Component
{
    [ViewVariables]
    public readonly List<WGHoundPack> Packs = new();

    /// <summary>Where each visitor has bled, from the world's own middle, oldest first.</summary>
    [ViewVariables]
    public readonly Dictionary<EntityUid, List<(Vector2 At, TimeSpan When)>> Blood = new();

    /// <summary>Names nobody has been given yet, next last; and those of animals taken this round that no hound has.</summary>
    public readonly List<string> Names = new(), Taken = new();

    /// <summary>Those that lie on the empty beds as it is sung.</summary>
    public readonly List<EntityUid> Waiting = new();

    /// <summary>The packs are on the roads.</summary>
    public bool LetOut;

    /// <summary>Pieces of meat they have had from strangers since the Choir last had the chapel.</summary>
    [ViewVariables]
    public int Fed;
}
