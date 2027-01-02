namespace Content.Shared._WG.Augments;

/// <summary>A body whose augments have no power for a while: the ones that stay fitted refuse to work.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGAugmentsOffComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>
/// Raised on a limb as what is fitted in it loses its power for <paramref name="Time"/>, and on the body for what that gave the
/// body itself. The limb is told of the power coming back as it is of being switched on, by <c>BodyPartComponentsModifyEvent</c>.
/// </summary>
[ByRefEvent]
public readonly record struct WGAugmentPowerLostEvent(EntityUid Body, TimeSpan Time);
