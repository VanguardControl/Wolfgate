namespace Content.Server._WG.PumpFlow;

/// <summary>What a gas pump has moved lately, for its examine text. Added the first time it runs.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGPumpFlowSystem))]
public sealed partial class WGPumpFlowComponent : Component
{
    /// <summary>Gas moved, in moles a second, averaged over the last few seconds.</summary>
    [ViewVariables]
    public float Rate;

    /// <summary>The share of its recent cycles in which it took all the gas its intake pipe held, 0 to 1.</summary>
    [ViewVariables]
    public float Emptied;

    /// <summary>Why it moved nothing in its last cycle.</summary>
    [ViewVariables]
    public WGPumpIdle Idle;

    /// <summary>When it last ran. A pump that is off or unpowered doesn't.</summary>
    [ViewVariables]
    public TimeSpan LastRun;
}

/// <summary>Why a running pump moves nothing.</summary>
public enum WGPumpIdle : byte
{
    None,
    AtPressure,
    NoGas,
    Blocked,
}
