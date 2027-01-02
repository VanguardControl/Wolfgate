namespace Content.Server._WG.Wolfmed.Stasis;

/// <summary>
/// A body inside a <see cref="WolfmedBleedHoldContainerComponent"/>, or one part of a body that something else is holding
/// shut: every bleed of what carries it stands still. Apart from <see cref="WolfmedStasisHoldComponent"/>, which Avali
/// stasis and the stasis weave each lift on their own terms.
/// </summary>
[RegisterComponent]
public sealed partial class WolfmedBleedHeldComponent : Component;
