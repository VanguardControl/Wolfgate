using Content.Shared._WG.Psionics.Undercurrent;

namespace Content.Server._WG.Psionics.Undercurrent;

/// <summary>A psion's reach: the one person their Undercurrent powers act on.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGPsionicReachComponent : Component
{
    [DataField]
    public EntityUid Target;
}

/// <summary>
/// What the server remembers about someone the Undercurrent can reach: who they let in, who they shut out, when they
/// were last in a fight, and who put what on them.
/// </summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGUndercurrentGuardComponent : Component
{
    /// <summary>When they were last hurt or fired a weapon, if <see cref="Fought"/>.</summary>
    public TimeSpan LastFight;

    public bool Fought;

    /// <summary>Psions holding a reach on them.</summary>
    public HashSet<EntityUid> Reachers = new();

    /// <summary>Psions they have let in this round.</summary>
    public HashSet<EntityUid> LetIn = new();

    /// <summary>Psions shut out for the rest of the round.</summary>
    public HashSet<EntityUid> ShutOut = new();

    /// <summary>When each psion they shook off may reach for them again.</summary>
    public Dictionary<EntityUid, TimeSpan> ShakenUntil = new();

    /// <summary>Cards waiting for an answer, by psion.</summary>
    public Dictionary<EntityUid, WGUndercurrentAskEui> Asking = new();

    /// <summary>When each psion may put a card in front of them again.</summary>
    public Dictionary<EntityUid, TimeSpan> AskAgain = new();

    /// <summary>When each psion may next use each power on them.</summary>
    public Dictionary<(EntityUid, WGUndercurrentKind), TimeSpan> Next = new();

    public EntityUid? TintFrom;
    public EntityUid? FeelingFrom;
    public EntityUid? ThreadFrom;
    public EntityUid? UrgeFrom;
}
