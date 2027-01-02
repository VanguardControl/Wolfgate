using Content.Shared.MedicalScanner;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Psionics.Academy;

/// <summary>The health analyzer's line from the Espers' register. Hidden for everyone it has nothing to say about.</summary>
public sealed class WGEsperScanRow : BoxContainer
{
    /// <summary>The width the analyzer window caps its wrapped lines at.</summary>
    private const float WrapWidth = 300;

    private readonly RichTextLabel _line = new() { MaxWidth = WrapWidth };
    private string? _shown;

    public WGEsperScanRow()
    {
        Orientation = LayoutOrientation.Vertical;
        Visible = false;
        AddChild(_line);
    }

    public void Populate(HealthAnalyzerScannedUserMessage msg)
    {
        Visible = msg.Esper != null;
        if (msg.Esper == null || _shown == msg.Esper)
            return;

        _shown = msg.Esper;
        _line.SetMessage(msg.Esper);
    }
}
