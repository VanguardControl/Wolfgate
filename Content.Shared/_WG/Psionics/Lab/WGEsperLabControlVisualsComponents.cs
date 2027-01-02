namespace Content.Shared._WG.Psionics.Lab;

/// <summary>The lab console's screen, keys and stick. The client plays the wake-up when someone opens it.</summary>
[RegisterComponent]
public sealed partial class WGEsperLabControlVisualsComponent : Component
{
    /// <summary>The screen shown now, so the wake-up only plays on the change.</summary>
    public WGEsperConsoleScreen? Shown;
}

/// <summary>An interference generator's aura, which the client draws for Espers only.</summary>
[RegisterComponent]
public sealed partial class WGEsperInterferenceVisualsComponent : Component;
