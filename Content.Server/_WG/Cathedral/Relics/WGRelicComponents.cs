using Content.Shared._WG.Cathedral.Land;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Relics;

/// <summary>What one of the Shard's relics is.</summary>
public enum WGRelicKind : byte
{
    /// <summary>The Bell's Tongue: struck, it opens doors, and stops whoever belongs to the Shard.</summary>
    Tongue,

    /// <summary>The Houndmaster's Whistle: beasts leave whoever blew it be.</summary>
    Whistle,

    /// <summary>The Shipwright's Nail: the hull it is driven into mends.</summary>
    Nail,

    /// <summary>A Reed of the Throat: it speaks on any radio channel.</summary>
    Reed,

    /// <summary>The Unburnt Shroud: the dead under it neither rot nor rise.</summary>
    Shroud,

    /// <summary>The Gaoler's Ring: no lock near it holds.</summary>
    Ring,

    /// <summary>The Precentor's Hand: the Shard's people do as it says.</summary>
    Hand,

    /// <summary>The Page Torn Out: whoever's name is on it doesn't go on the Wall.</summary>
    Page,
}

/// <summary>One of the Shard's relics. It chimes with the bell, gives its carrier Drift, draws the Shard to it, and goes home if left there.</summary>
[RegisterComponent, Access(typeof(WGRelicSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGRelicComponent : Component
{
    [DataField(required: true)]
    public WGRelicKind Kind;

    /// <summary>The chapel it belongs to; null for one of the church's.</summary>
    [DataField]
    public WGCathedralChapelKind? Chapel;

    /// <summary>How many of the round's dead it counts for where the Shard looks for a place to rise.</summary>
    [DataField]
    public float Pull = 2f;

    /// <summary>What is heard when it is used.</summary>
    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>Where it lies when nobody has it.</summary>
    [ViewVariables]
    public EntityCoordinates? Home;

    /// <summary>Somebody has taken it from there.</summary>
    [ViewVariables]
    public bool Taken;
}

/// <summary>On the Nail while it is in a hull: how the hull was round it, and when it next mends.</summary>
[RegisterComponent, Access(typeof(WGRelicSystem))]
public sealed partial class WGDrivenNailComponent : Component
{
    [ViewVariables]
    public readonly Dictionary<Vector2i, (Tile Tile, List<EntProtoId> Walls)> Hull = new();

    [ViewVariables]
    public TimeSpan Next;

    /// <summary>How many more things it puts right.</summary>
    [ViewVariables]
    public int Left;
}

/// <summary>On somebody the Unburnt Shroud lies over.</summary>
[RegisterComponent, Access(typeof(WGRelicSystem))]
public sealed partial class WGShroudedComponent : Component
{
    /// <summary>The shroud as it lies there, for all to see.</summary>
    [ViewVariables]
    public EntityUid? Laid;

    /// <summary>It is the shroud, and nothing else, that keeps them from turning.</summary>
    [ViewVariables]
    public bool Kept;
}

/// <summary>On a door whose lock doesn't hold because the Gaoler's Ring is near it.</summary>
[RegisterComponent, Access(typeof(WGRelicSystem))]
public sealed partial class WGUnlockedByRingComponent : Component;

/// <summary>On somebody who has blown the Houndmaster's Whistle: who leaves them be, and until when.</summary>
[RegisterComponent, Access(typeof(WGRelicSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGWhistledComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;

    [ViewVariables]
    public readonly HashSet<EntityUid> Beasts = new();
}
