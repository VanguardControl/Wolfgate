using Robust.Shared.Map;

namespace Content.Server._WG.AiCockpit;

/// <summary>On an AI that steers its view at the helm: where the view was before.</summary>
[RegisterComponent]
public sealed partial class WGAiFreeEyeComponent : Component
{
    [ViewVariables]
    public EntityUid Eye;

    /// <summary>On the ship. Not set if the view was off it already.</summary>
    [ViewVariables]
    public EntityCoordinates Place;
}
