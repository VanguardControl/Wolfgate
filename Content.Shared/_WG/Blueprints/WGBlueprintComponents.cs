using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Blueprints;

/// <summary>
/// The Artifact Blueprint Locator, on the R&amp;D console: lists patterns, starts hunts, decodes shards into Constructs and
/// takes Constructs. The hunt itself belongs to the console's research server.
/// </summary>
[RegisterComponent]
public sealed partial class WGBlueprintLocatorComponent : Component
{
    [DataField]
    public int MaxPatterns = WGBlueprintRules.MaxPatterns;

    /// <summary>Seconds to decode a shard, by tier.</summary>
    [DataField]
    public float[] DecodeTimes = { 10f, 25f, 45f };

    [DataField]
    public EntProtoId Construct = "WGBlueprintConstruct";
}

/// <summary>A pattern shard, recovered from a site; a research console decodes it into a Construct.</summary>
[RegisterComponent]
public sealed partial class WGBlueprintShardComponent : Component
{
    [DataField]
    public ProtoId<WGBlueprintPatternPrototype>? Pattern;

    /// <summary>The research server whose hunt placed it; null once that hunt ends.</summary>
    [ViewVariables]
    public EntityUid? Server;

    /// <summary>Who picked it up last, so the log names each new holder once.</summary>
    [ViewVariables]
    public EntityUid? Holder;
}

/// <summary>A decoded pattern; using it on a research console unlocks the pattern on that console's server.</summary>
[RegisterComponent]
public sealed partial class WGBlueprintConstructComponent : Component
{
    [DataField]
    public ProtoId<WGBlueprintPatternPrototype>? Pattern;
}

/// <summary>
/// Printed from a relic pattern. It lasts for the round it was printed in, so nothing that keeps items between rounds
/// takes it.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGRelicPrintComponent : Component;
