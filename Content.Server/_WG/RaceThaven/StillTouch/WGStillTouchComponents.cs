using Content.Shared.Alert;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceThaven.StillTouch;

/// <summary>Quiets the pain of someone who agrees to be held still, at the cost of the Thaven's own stamina.</summary>
[RegisterComponent, Access(typeof(WGStillTouchSystem))]
public sealed partial class WGStillTouchComponent : Component
{
    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGThavenStillTouchOffer";

    /// <summary>How long the patient has to answer.</summary>
    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(20);

    [DataField]
    public float Range = 1.5f;

    [DataField]
    public TimeSpan HoldTime = TimeSpan.FromSeconds(8);

    /// <summary>What it takes out of the Thaven.</summary>
    [DataField]
    public float Stamina = 30f;

    /// <summary>The pain held back at first, as much as a warcry does. It wears away to nothing over <see cref="Duration"/>.</summary>
    [DataField]
    public float Relief = 60f;

    [DataField]
    public TimeSpan Duration = TimeSpan.FromMinutes(2);

    /// <summary>How long before the same player can be calmed again, by any Thaven.</summary>
    [DataField]
    public TimeSpan Wait = TimeSpan.FromMinutes(10);
}

/// <summary>A patient whose pain a still touch holds back, or did not long ago. It goes when they can be calmed again.</summary>
[RegisterComponent, Access(typeof(WGStillTouchSystem))]
public sealed partial class WGStillTouchedComponent : Component
{
    [ViewVariables]
    public float Relief;

    [ViewVariables]
    public TimeSpan Duration;

    [ViewVariables]
    public TimeSpan Until;

    [ViewVariables]
    public TimeSpan Again;

    [ViewVariables]
    public bool Faded;

    [ViewVariables]
    public TimeSpan NextUpdate;
}
