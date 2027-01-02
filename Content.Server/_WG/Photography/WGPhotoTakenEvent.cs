using Robust.Shared.Map;

namespace Content.Server._WG.Photography;

/// <summary>Raised broadcast when a camera makes a photograph. At is the middle of the square shown and Tiles its width.</summary>
[ByRefEvent]
public readonly record struct WGPhotoTakenEvent(EntityUid Camera, EntityUid User, MapCoordinates At, int Tiles, EntityUid Photo);
