namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    /// <summary>Drops a core's reference to an eye that is being deleted.</summary>
    public void WGForgetEye(Entity<StationAiCoreComponent> core)
    {
        core.Comp.RemoteEntity = null;
        Dirty(core);
    }

    /// <summary>The core an AI sits in, even while it has no eye; <see cref="TryGetCore"/> only finds one that has.</summary>
    public bool WGTryGetCore(EntityUid ai, out Entity<StationAiCoreComponent?> core)
    {
        core = (EntityUid.Invalid, null);
        if (!_containers.TryGetContainingContainer((ai, null, null), out var container)
            || container.ID != StationAiCoreComponent.Container
            || !TryComp(container.Owner, out StationAiCoreComponent? comp))
            return false;

        core = (container.Owner, comp);
        return true;
    }

    /// <summary>Makes the next eye of a core without one the roaming kind, not a hologram.</summary>
    public void WGRoamNext(Entity<StationAiCoreComponent> core)
    {
        core.Comp.Remote = true;
        Dirty(core);
    }

    /// <summary>Gives a core without an eye a new one at the core. False if it has one.</summary>
    public bool WGRestoreEye(Entity<StationAiCoreComponent> core)
    {
        if (!SetupEye(core))
            return false;

        AttachEye(core);
        return true;
    }
}
