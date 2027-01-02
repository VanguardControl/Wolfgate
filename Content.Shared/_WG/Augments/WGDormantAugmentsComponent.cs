using Robust.Shared.GameStates;

namespace Content.Shared._WG.Augments;

/// <summary>
/// A body whose augments are dormant: its limbs and organs work as plain ones, and nothing fitted in them gives anything.
/// Sent to its owner only, so nobody else learns of it.
/// </summary>
[RegisterComponent, NetworkedComponent, UnsavedComponent]
public sealed partial class WGDormantAugmentsComponent : Component
{
    public override bool SendOnlyToOwner => true;
}

/// <summary>Raised on a body once its augments have gone dormant, or have all woken.</summary>
[ByRefEvent]
public readonly record struct WGAugmentsDormantEvent(bool Dormant);
