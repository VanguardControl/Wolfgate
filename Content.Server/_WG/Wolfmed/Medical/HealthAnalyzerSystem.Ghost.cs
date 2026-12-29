using Content.Server.Medical.Components;
using Content.Shared.MedicalScanner;

namespace Content.Server.Medical;

public sealed partial class HealthAnalyzerSystem
{
    /// <summary>Far enough for any map: a ghost's scan ends only when the patient leaves the map or is gone.</summary>
    private const float GhostScanRange = 100000f;

    /// <summary>
    /// Opens the analyzer's window for a ghost, on the ghost itself, with the same live report a held analyzer gives.
    /// Nothing is shown or told to the patient.
    /// </summary>
    public void GhostScan(EntityUid ghost, EntityUid patient)
    {
        ScanFrom(ghost, patient, GhostScanRange);
    }

    /// <summary>
    /// Opens the analyzer's window for somebody holding none, on themselves, with the same live report. It goes still once
    /// the patient is out of range. Nothing is shown or told to the patient.
    /// </summary>
    public void ScanFrom(EntityUid eyes, EntityUid patient, float range)
    {
        // Unvalidated: the client checks what it receives as well, and a ghost can't interact, so every report was dropped.
        if (!_uiSystem.HasUi(eyes, HealthAnalyzerUiKey.Key))
            _uiSystem.SetUi(eyes, HealthAnalyzerUiKey.Key, new InterfaceData("HealthAnalyzerBoundUserInterface", requireInputValidation: false));

        var analyzer = EnsureComp<HealthAnalyzerComponent>(eyes);
        analyzer.MaxScanRange = range;
        analyzer.Silent = true;
        _uiSystem.OpenUi(eyes, HealthAnalyzerUiKey.Key, eyes);
        BeginAnalyzingEntity((eyes, analyzer), patient);
    }

    /// <summary>Ends what <see cref="ScanFrom"/> began, and closes its window.</summary>
    public void EndScanFrom(EntityUid eyes)
    {
        _uiSystem.CloseUi(eyes, HealthAnalyzerUiKey.Key);
        RemComp<HealthAnalyzerComponent>(eyes);
    }
}
