namespace Content.Shared._WG.Psionics.Clothing;

/// <summary>One of the fitted Esper suits. Foldable owns the replicated zip state.</summary>
[RegisterComponent]
public sealed partial class WGEsperWetsuitComponent : Component
{
    /// <summary>How much faster Focus comes back to an Esper wearing it: 0.05 is five percent.</summary>
    [DataField]
    public float FocusBonus;
}
