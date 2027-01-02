using System.Numerics;

namespace Content.Server._WG.Psionics.Lab;

/// <summary>
/// Where the control console and its machines stand in the test room, by tile from its middle. The room is 23 by 15
/// tiles with its walls, split at x 1 by an observation divider that has one opening, at (1, 0). The console is on the
/// Handler's side and everything it tests with is on the Esper's.
/// </summary>
public static class WGEsperLabRoomKit
{
    public static readonly (string Prototype, int X, int Y)[] Fixtures =
    {
        ("WGEsperLabControl", -1, 2),
        ("WGEsperLabBlastDoor", 1, 0),
        ("WGEsperInterference", 4, 6),
        ("WGEsperInterference", 8, 6),
        ("WGEsperLabLamp", 3, 6),
        ("WGEsperLabLamp", 9, 6),
        ("WGEsperLabLamp", 3, -6),
        ("WGEsperLabLamp", 9, -6),
        ("WGEsperTestPlate", 4, 2),
        ("WGEsperTestPlate", 8, 2),
        ("WGEsperTestPlate", 4, -2),
        ("WGEsperTestPlate", 8, -2),
        ("WGEsperLabCat", 6, -4),
        // Somebody backed into the corner furthest from the door. Somebody else was put right.
        ("WGEsperLabCellBurnt", 9, -4),
        ("WGEsperLabCellMended", 6, 0),
    };

    /// <summary>Where a pen lies on the console's desk, for whoever signs there.</summary>
    public static readonly Vector2 Pen = new(0.5f, 2.5f);

    /// <summary>Where the old deck still shows: the new ceramic was never finished here. Bottom left and top right.</summary>
    public static readonly (int Left, int Bottom, int Right, int Top) OldDeck = (-1, -5, 0, -4);

    /// <summary>What people left on the floor.</summary>
    public static readonly (string Decal, int X, int Y)[] Marks =
    {
        // Stand here, please.
        ("WGEsperLabTape", 6, 2),
        // The console's chair, and whoever would rather sit by the glass and watch.
        ("WGEsperLabScuffs", -1, 1),
        ("WGEsperLabMugRing", 0, 3),
        // Eighteen days, next to the bed.
        ("WGEsperLabTally", -9, 3),
        // The cat has no business in the old deck.
        ("WGEsperLabPaws", 0, -3),
        ("WGEsperLabGoldSeam", -4, 0),
    };
}
