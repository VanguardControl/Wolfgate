using Content.Shared._FarHorizons.StarSystem.Helpers;
using Content.Shared._FarHorizons.StarSystem.Prototypes;
using Content.Shared._WG.Cathedral.World; // WOLFGATE(Cathedral)
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._FarHorizons.StarSystem;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class StarSystemMapComponent : Component
{
    [DataField, ViewVariables, AutoNetworkedField] public ProtoId<StarSystemPrototype>? System;
    [ViewVariables] public PlanetarySystem? StarSystem;

    // WOLFGATE(Cathedral): planets put on the map mid-round
    [ViewVariables, AutoNetworkedField] public List<WGExtraPlanet> WgExtraPlanets = new();
}
