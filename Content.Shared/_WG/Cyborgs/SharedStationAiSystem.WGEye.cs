namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    /// <summary>Drops a core's reference to an eye that is being deleted.</summary>
    public void WGForgetEye(Entity<StationAiCoreComponent> core)
    {
        core.Comp.RemoteEntity = null;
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
