namespace Content.Shared._WG.Psionics.Progression;

/// <summary>
/// The relic's puzzle: a honeycomb of cells, some of them humming. Touching a cell turns it and every cell beside it.
/// The relic is set right when none of them hums. Cells are counted row by row; a set of cells is a bit mask.
/// </summary>
public static class WGPsionicRelicPuzzle
{
    /// <summary>The largest honeycomb a mask can hold: 37 cells.</summary>
    public const int MaxRadius = 3;

    private static readonly Vector2i[] Beside =
    {
        new(1, 0), new(1, -1), new(0, -1), new(-1, 0), new(-1, 1), new(0, 1),
    };

    /// <summary>The cells of a honeycomb this many rings wide, in axial coordinates, row by row.</summary>
    public static List<Vector2i> Cells(int radius)
    {
        radius = Math.Clamp(radius, 0, MaxRadius);
        var cells = new List<Vector2i>();
        for (var r = -radius; r <= radius; r++)
        {
            for (var q = -radius; q <= radius; q++)
            {
                if (Math.Abs(q + r) <= radius)
                    cells.Add(new Vector2i(q, r));
            }
        }

        return cells;
    }

    /// <summary>How many cells a honeycomb this many rings wide has.</summary>
    public static int Count(int radius)
    {
        radius = Math.Clamp(radius, 0, MaxRadius);
        return 3 * radius * (radius + 1) + 1;
    }

    /// <summary>What is humming after one cell is touched: it turns, and so does every cell beside it.</summary>
    public static ulong Press(ulong humming, int index, int radius)
    {
        var cells = Cells(radius);
        if (index < 0 || index >= cells.Count)
            return humming;

        humming ^= 1UL << index;
        foreach (var step in Beside)
        {
            var beside = cells.IndexOf(cells[index] + step);
            if (beside >= 0)
                humming ^= 1UL << beside;
        }

        return humming;
    }

    /// <summary>
    /// A relic to be set right: silence, with this many different cells touched at random. It can always be undone
    /// by touching the same cells again, in any order, and it is never handed over already silent.
    /// </summary>
    public static ulong Scramble(int radius, int touches, System.Random random)
    {
        var count = Count(radius);
        touches = Math.Clamp(touches, 1, count);
        for (var attempt = 0; attempt < 16; attempt++)
        {
            var order = new List<int>();
            for (var i = 0; i < count; i++)
            {
                order.Add(i);
            }

            var humming = 0UL;
            for (var i = 0; i < touches; i++)
            {
                var pick = random.Next(order.Count);
                humming = Press(humming, order[pick], radius);
                order.RemoveAt(pick);
            }

            if (humming != 0UL)
                return humming;
        }

        return Press(0UL, 0, radius);
    }

    public static bool Hums(ulong humming, int index)
    {
        return (humming & (1UL << index)) != 0UL;
    }
}
