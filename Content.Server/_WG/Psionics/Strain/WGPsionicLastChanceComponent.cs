using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Psionics.Strain;

/// <summary>What a burnt-out Esper is being given a chance to do.</summary>
public enum WGPsionicLastChance : byte
{
    None,
    /// <summary>One more Barrier, round somebody who has just gone down.</summary>
    Shield,
    /// <summary>Their life for somebody who has just died.</summary>
    Life,
}

/// <summary>
/// The one roll of a burnout has been made. It stays until the burnout is over, so nothing the Esper or anybody else does
/// can have it made again. While <see cref="Kind"/> is set there is an opening, and a button for it.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPsionicLastChanceComponent : Component
{
    [DataField]
    public WGPsionicLastChance Kind;

    /// <summary>Whom it is for. It can't be spent on anybody else.</summary>
    [DataField]
    public EntityUid? Target;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;

    [DataField]
    public EntityUid? Action;
}
