namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    /// <summary>Holds back the plain "not responding" line for a moment, as a click is answered in better words.</summary>
    public void WGHoldNotResponding(EntityUid ai) => _lastDeviceNotRespondingPopup[ai] = _timing.CurTime;
}
