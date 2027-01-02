using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.JobCards;

/// <summary>On an ID card: the job it was issued for. Changing the card's title or access at a console doesn't change it.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGJobCardComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public ProtoId<WGJobCardPrototype> Card;
}
