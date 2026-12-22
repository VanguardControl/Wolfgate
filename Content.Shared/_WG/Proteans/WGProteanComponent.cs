using Content.Shared.Tag;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Proteans;

/// <summary>
/// Marks a Protean's body for <see cref="WGProteanSystem"/>: it can't be operated on, won't wear hardsuits and
/// describes its damage on examine. Nanomass lives on <see cref="WGNanomassComponent"/>.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGProteanComponent : Component
{
    /// <summary>Accent of a Protean whose player hasn't picked one.</summary>
    public static readonly Color DefaultAccent = Color.FromHex("#5AD1FF");

    /// <summary>The player's accent colour: the seed's light, and the seams of its plates.</summary>
    [DataField, AutoNetworkedField]
    public Color Accent = DefaultAccent;

    /// <summary>How its metal looks, on the body and on everything split off it.</summary>
    [DataField, AutoNetworkedField]
    public WGProteanBody Look;

    /// <summary>The seed's light is in the arm of the active hand until then.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan ReachUntil;

    /// <summary>How long the light stays in an arm after its hand is used.</summary>
    [DataField]
    public TimeSpan ReachTime = TimeSpan.FromSeconds(1);

    /// <summary>What the Protean looks like as a puddle.</summary>
    [DataField, AutoNetworkedField]
    public WGProteanPuddle Puddle;

    /// <summary>The body glitters until then.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan ShimmerUntil;

    /// <summary>How long a shimmer lasts.</summary>
    [DataField]
    public TimeSpan ShimmerTime = TimeSpan.FromSeconds(4);

    /// <summary>Clothing with this tag, and anything attached to such clothing, can't be put on the Protean.</summary>
    [DataField]
    public ProtoId<TagPrototype> HardsuitTag = "Hardsuit";

    /// <summary>Why a hardsuit piece won't go on; shown to whoever tried, the Protean or someone dressing it.</summary>
    [DataField]
    public LocId HardsuitRefuse = "wg-protean-hardsuit-refuse";

    /// <summary>Total damage from which examining shows <c>wg-protean-examine-hurt-light</c>.</summary>
    [DataField]
    public float HurtLight = 10f;

    /// <summary>Total damage from which examining shows <c>wg-protean-examine-hurt-medium</c>.</summary>
    [DataField]
    public float HurtMedium = 30f;

    /// <summary>Total damage from which examining shows <c>wg-protean-examine-hurt-heavy</c>.</summary>
    [DataField]
    public float HurtHeavy = 55f;

    /// <summary>Popup for whoever uses a surgical tool's verb on the Protean.</summary>
    [DataField]
    public LocId SurgeryRefuse = "wg-protean-surgery-refuse";
}
