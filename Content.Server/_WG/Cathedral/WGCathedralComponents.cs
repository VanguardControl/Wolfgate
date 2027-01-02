using Content.Server._WG.Cathedral.Rooms;
using Content.Shared.FixedPoint;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral;

/// <summary>The Cathedral's grid: the toll, the hymn and the bell keep their state here.</summary>
[RegisterComponent]
public sealed partial class WGCathedralGridComponent : Component
{
    /// <summary>Until when the Toll's doors open from outside.</summary>
    [ViewVariables]
    public TimeSpan TollPaidUntil;

    /// <summary>The hymn has stopped for good and the congregation has stood.</summary>
    [ViewVariables]
    public bool Silenced;

    /// <summary>How far the Cathedral has woken with the Lattice's end.</summary>
    [ViewVariables]
    public WGCathedralVigil Vigil;

    /// <summary>Primary anchors lost on this map that the Cathedral has answered.</summary>
    [ViewVariables]
    public int AnchorsMourned;
}

/// <summary>How far the Cathedral has woken as the Lattice dies.</summary>
public enum WGCathedralVigil : byte
{
    Quiet,
    Watchful,
    Open,
    Lantern,
}

/// <summary>A statue that stands watch: a knight or gargoyle that wakes as one of the Remade.</summary>
[RegisterComponent]
public sealed partial class WGCathedralWatcherComponent : Component
{
    [DataField]
    public List<EntProtoId> Rises = new();

    /// <summary>Knights wake first when a Keystone is lifted; gargoyles wake first when an anchor falls.</summary>
    [DataField]
    public bool Knight;
}

/// <summary>A sealed sarcophagus: someone comes near and it opens, and what was inside climbs out.</summary>
[RegisterComponent]
public sealed partial class WGCathedralSleeperComponent : Component
{
    [DataField]
    public List<EntProtoId> Rises = new();

    [DataField]
    public float Range = 2.5f;

    /// <summary>How likely it is that there is anybody in it, 0 to 1.</summary>
    [DataField]
    public float Share = 1f;

    /// <summary>What it becomes once open.</summary>
    [DataField]
    public EntProtoId? Opened;
}

/// <summary>A door that opens only from its inside, or for the Toll's doors, from outside once the toll is paid.</summary>
[RegisterComponent]
public sealed partial class WGOneWayDoorComponent : Component
{
    /// <summary>Which way the inside lies from the door.</summary>
    [DataField]
    public Vector2i Inside;

    /// <summary>A Toll door, which opens from outside while the toll is paid.</summary>
    [DataField]
    public bool Toll;

    /// <summary>Since when it has stood open with nobody in it.</summary>
    [ViewVariables]
    public TimeSpan? Since;
}

/// <summary>A bier: the dead whom the toll was paid with lie on them in the Charnel House.</summary>
[RegisterComponent]
public sealed partial class WGCathedralBierComponent : Component;

/// <summary>The Toll's bier. A body left on it pays; a living volunteer standing on it holds the doors open.</summary>
[RegisterComponent]
public sealed partial class WGCathedralTollBierComponent : Component
{
    [DataField]
    public TimeSpan PaidFor = TimeSpan.FromSeconds(180);

    /// <summary>Drift a volunteer takes each second on the bier.</summary>
    [DataField]
    public float VolunteerDrift = 2f;
}

/// <summary>A singing pipe; the Throat is the great one, and the hymn can't stop while it stands.</summary>
[RegisterComponent]
public sealed partial class WGCathedralPipeComponent : Component
{
    [DataField]
    public bool Throat;
}

/// <summary>The great bell: rung, it tolls for everyone in the Coda.</summary>
[RegisterComponent]
public sealed partial class WGCathedralBellComponent : Component
{
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(60);

    [DataField]
    public float Drift = 5f;

    [ViewVariables]
    public TimeSpan Next;
}

/// <summary>A confessional booth: speak beside it and it answers in a dead player's words.</summary>
[RegisterComponent]
public sealed partial class WGCathedralConfessionalComponent : Component
{
    [ViewVariables]
    public TimeSpan Next;
}

/// <summary>A panel of the Wall of Names, which opens the Wall's window.</summary>
[RegisterComponent]
public sealed partial class WGCathedralNamePanelComponent : Component;

/// <summary>A skull in the Ossuary that names someone who died in the Coda this round.</summary>
[RegisterComponent]
public sealed partial class WGCathedralOssuarySkullComponent : Component
{
    [DataField]
    public int Index;
}

/// <summary>The Scriptorium's lectern, whose book writes the round's dead.</summary>
[RegisterComponent]
public sealed partial class WGCathedralLecternComponent : Component;

/// <summary>A Reliquary case, where the gear of those who die in the Coda ends up. What lies in it can be seen and not had while it is shut.</summary>
[RegisterComponent, Access(typeof(WGReliquarySystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class WGCathedralReliquaryComponent : Component
{
    /// <summary>The damage that breaks its glass.</summary>
    [DataField]
    public float Glass = 12f;

    [ViewVariables]
    public float Damage;

    /// <summary>It was unlocked, or its glass is broken, and stays so until the world has been under.</summary>
    [ViewVariables]
    public bool Open, Broken;

    /// <summary>What is left of the glass.</summary>
    [ViewVariables]
    public EntityUid? Shard;
}

/// <summary>The high altar, which holds the Keystone and grows a new one long after the last was taken.</summary>
[RegisterComponent]
public sealed partial class WGCathedralAltarComponent : Component
{
    [DataField]
    public EntProtoId Keystone = "WGCathedralKeystone";

    [DataField]
    public TimeSpan Regrow = TimeSpan.FromHours(1);

    /// <summary>How long it takes once the Lattice is unstrung, when Keystones are needed most.</summary>
    [DataField]
    public TimeSpan RegrowUnstrung = TimeSpan.FromMinutes(15);

    /// <summary>The Keystone it holds has been lifted and the watchers have woken for it.</summary>
    [ViewVariables]
    public bool Lifted;

    [ViewVariables]
    public EntityUid? Current;

    [ViewVariables]
    public TimeSpan? GoneSince;
}

/// <summary>The Keystone: raises a dead anchor from its station. After Tacet it is set down as a Lantern.</summary>
[RegisterComponent]
public sealed partial class WGKeystoneComponent : Component
{
    /// <summary>The sector has been told it was taken.</summary>
    [ViewVariables]
    public bool Announced;

    [ViewVariables]
    public TimeSpan NextLeviathan;
}

/// <summary>A Keystone set down after Tacet: a haven that holds a local well with no fuel, and keeps out the dark.</summary>
[RegisterComponent]
public sealed partial class WGCathedralLanternComponent : Component;
