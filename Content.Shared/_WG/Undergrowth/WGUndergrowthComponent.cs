using Robust.Shared.GameStates;

namespace Content.Shared._WG.Undergrowth;

/// <summary>On a plant that is only decoration. Clients grow it themselves and the server never spawns it.</summary>
[RegisterComponent]
public sealed partial class WGUndergrowthComponent : Component;

/// <summary>On a map that has undergrowth: where none grows, because something else was laid there or it is to be kept clear.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGUndergrowthBareComponent : Component
{
    /// <summary>Tiles to a side of a square.</summary>
    public const int Side = 8;

    /// <summary>One bit for each tile of a square, row by row.</summary>
    [DataField, AutoNetworkedField]
    public Dictionary<Vector2i, ulong> Bare = new();

    /// <summary>The bit of a tile, by where it lies in its square.</summary>
    public static ulong Bit(int x, int y) => 1ul << (y * Side + x);
}
