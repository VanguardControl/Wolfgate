using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceSkrell.Chronicle;

/// <summary>
/// Someone who keeps a chronicle: a book that comes back every round with what they wrote in it. Only their own client
/// knows which book is theirs.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGChronicleKeeperComponent : Component
{
    /// <summary>Their book, as last given to them.</summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid? Book;

    /// <inheritdoc/>
    public override bool SendOnlyToOwner => true;
}
