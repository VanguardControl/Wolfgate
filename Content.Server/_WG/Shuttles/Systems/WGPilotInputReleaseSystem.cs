using Content.Shared.Movement.Systems;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.Shuttles.Systems;

/// <summary>
/// Lets go of the helm keys of a pilot whose player disconnects or leaves the body. The helm stays open for that body,
/// so a key held at that moment kept the ship accelerating with nobody flying it.
/// </summary>
public sealed partial class WGPilotInputReleaseSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PilotComponent, PlayerDetachedEvent>(OnPlayerDetached);
    }

    private void OnPlayerDetached(Entity<PilotComponent> ent, ref PlayerDetachedEvent args)
    {
        ent.Comp.HeldButtons = ShuttleButtons.None;
    }
}