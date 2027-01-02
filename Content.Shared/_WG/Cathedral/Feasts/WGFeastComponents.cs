using Robust.Shared.GameStates;

namespace Content.Shared._WG.Cathedral.Feasts;

/// <summary>On somebody who holds a hand over their mouth, until they speak or need it for something else.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGHushedComponent : Component;

/// <summary>A light of the Shard's own that a feast can put out or, in a window, give its colour. Each client does it.</summary>
[RegisterComponent]
public sealed partial class WGFeastLightComponent : Component
{
    /// <summary>It is a window's light, and takes the feast's colour.</summary>
    [DataField]
    public bool Window;

    /// <summary>On a client: the colour it was last given; null for its own.</summary>
    public Color? Shown;
}

/// <summary>Raised on one of the Shard's people as somebody looks at them: what there is to say of what they wear for the feast.</summary>
[ByRefEvent]
public record struct WGFeastLookEvent(EntityUid Looker, string? Text = null);
