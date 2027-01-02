using Content.Shared.Actions;
using Content.Shared.StatusIcon;
using Robust.Shared.Prototypes;
using Robust.Shared.Configuration;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Lattice;

/// <summary>Someone who answered the song: the Choir's own, at home past the Lattice. No Drift or garble touches them; only the Monolith's dread still does.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGChoirMemberComponent : Component
{
    /// <summary>The Choir's mark over their head, seen by ghosts, admins and other members.</summary>
    [DataField]
    public ProtoId<FactionIconPrototype> StatusIcon = "WGChoirFaction";

    /// <summary>When they fell, while they lie dead or too hurt to wake by themselves. Server only.</summary>
    [ViewVariables]
    public TimeSpan? FellAt;

    /// <summary>When the song next tries to raise them, while they lie there. Server only.</summary>
    [ViewVariables]
    public TimeSpan NextRise;

    /// <summary>Whether the body has stirred, the warning before it rises. Server only.</summary>
    [ViewVariables]
    public bool Stirred;

    /// <summary>Whether their player, out as a ghost, has been asked to come back since this fall. Server only.</summary>
    [ViewVariables]
    public bool Asked;

    /// <summary>What their player was last told about getting up, since this fall. Server only.</summary>
    [ViewVariables]
    public string? Told;

    /// <summary>Whether the body could be revived before joining healed it, put back when they leave. Server only.</summary>
    [ViewVariables]
    public bool? AllowRevivesBefore;
}

/// <summary>Someone deep in Drift who has been offered the song, until it fades.</summary>
[RegisterComponent]
public sealed partial class WGChoirOfferComponent : Component
{
    [ViewVariables]
    public TimeSpan Expires;

    [ViewVariables]
    public EntityUid? Action;
}

/// <summary>Raised on the player who uses the offer's action: they join the Choir.</summary>
public sealed partial class WGChoirAnswerEvent : InstantActionEvent;

/// <summary>Settings for joining the Choir.</summary>
[CVarDefs]
public sealed class WGChoirCVars
{
    /// <summary>Whether players deep in Drift are offered the Choir.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.lattice.choir", true, CVar.SERVERONLY);

    /// <summary>Fewest players with a body before anyone is offered it.</summary>
    public static readonly CVarDef<int> MinPlayers =
        CVarDef.Create("wg.lattice.choir_min_players", 15, CVar.SERVERONLY);

    /// <summary>Most Choir players at once, however many are playing.</summary>
    public static readonly CVarDef<int> MaxMembers =
        CVarDef.Create("wg.lattice.choir_max", 20, CVar.SERVERONLY);

    /// <summary>Least Drift before the song is offered.</summary>
    public static readonly CVarDef<float> MinDrift =
        CVarDef.Create("wg.lattice.choir_min_drift", 80f, CVar.SERVERONLY);
}
