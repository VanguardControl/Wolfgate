namespace Content.Server._WG.Wolfden.Events;

/// <summary>Something that came with an event. It goes again after a while, unless somebody is near or has taken it.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGDenEventSystem))]
public sealed partial class WGDenEventThingComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;
}
