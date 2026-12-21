using System.Numerics;

namespace Content.Server._WG.Binoculars;

/// <summary>Temporarily widens the wielder's camera and visibility range.</summary>
[RegisterComponent]
public sealed partial class WGBinocularZoomComponent : Component
{
    [DataField]
    public Vector2 Zoom = new(1.5f, 1.5f);

    public EntityUid? User;
    public Vector2 PreviousMaxZoom;
    public Vector2 PreviousZoom;
    public Vector2 AppliedMaxZoom;
}
