using System.Numerics;
using Content.Shared._WG.Psionics;

namespace Content.Client._WG.Psionics.Wheel;

/// <summary>The wheel's two pages.</summary>
public enum WGPsionicWheelPage : byte
{
    Powers,
    Undercurrent,
}

/// <summary>Which part of the honeycomb a cell is in.</summary>
public enum WGPsionicWheelRing : byte
{
    Centre,
    /// <summary>The six cells round the centre, counted clockwise from the top.</summary>
    Inner,
    /// <summary>The twelve cells round those, counted clockwise from the top.</summary>
    Outer,
}

/// <summary>What the layout has to know about one power.</summary>
public readonly record struct WGPsionicWheelPower(string Id, WGPsionicPage Page, string? Discipline, string? Parent, int Depth);

/// <summary>Where every power of one page sits. An empty inner cell is a slot not yet earned.</summary>
public sealed class WGPsionicWheelCells
{
    public string? Centre;
    public readonly string?[] Inner = new string?[WGPsionicWheelLayout.InnerCells];
    public readonly string?[] Outer = new string?[WGPsionicWheelLayout.OuterCells];

    /// <summary>Powers of this page the wheel had no cell left for. They remain available in the Esper window.</summary>
    public readonly List<string> Hidden = new();
}

/// <summary>How a power would be paid for right now.</summary>
public enum WGPsionicWheelPay : byte
{
    /// <summary>It costs nothing.</summary>
    Free,
    /// <summary>The psion carries enough.</summary>
    Held,
    /// <summary>Overdraw is armed and covers what is missing.</summary>
    Borrowed,
    /// <summary>It cannot be paid for.</summary>
    Short,
}

/// <summary>
/// Which power sits in which cell of the wheel, and where each cell is. No interface types in here, so it can be
/// tested alone.
/// </summary>
public static class WGPsionicWheelLayout
{
    public const int InnerCells = 6;
    public const int OuterCells = 12;

    public const int Top = 0;
    public const int UpperRight = 1;
    public const int LowerRight = 2;
    public const int Bottom = 3;
    public const int LowerLeft = 4;
    public const int UpperLeft = 5;

    /// <summary>What an armed overdraw is taken to cover; the server's own limit is not sent to clients.</summary>
    public const int AssumedOverdraw = 2;

    private const float Sqrt3 = 1.7320508f;

    /// <summary>The primary discipline climbs the right side by depth, from the bottom to the capstone on top.</summary>
    private static readonly int[] PrimarySlots = { Bottom, LowerRight, UpperRight, Top };

    /// <summary>The secondary discipline takes the left side.</summary>
    private static readonly int[] SecondarySlots = { UpperLeft, LowerLeft };

    /// <summary>Outer cells the rest of the core takes, in order: the arc under the wheel.</summary>
    private static readonly int[] CoreOuter = { 6, 5, 7, 4, 8, 3, 9 };

    /// <summary>Outer cells Keystones take, in order: either side of the crown.</summary>
    private static readonly int[] KeystoneOuter = { 11, 1, 10, 2, 9, 3, 8, 4 };

    /// <summary>The six inner cells as steps on the hex grid, clockwise from the top. Cells are flat-topped.</summary>
    private static readonly (int Q, int R)[] Steps = { (0, -1), (1, -1), (1, 0), (0, 1), (-1, 1), (-1, 0) };

    /// <summary>Lays out one page from the powers a psion has, given in wheel order.</summary>
    public static WGPsionicWheelCells Build(
        IReadOnlyList<WGPsionicWheelPower> powers,
        WGPsionicWheelPage page,
        string? primary,
        string? secondary)
    {
        var cells = new WGPsionicWheelCells();
        var byId = new Dictionary<string, WGPsionicWheelPower>();
        foreach (var power in powers)
        {
            byId[power.Id] = power;
        }

        var placed = new Dictionary<string, (WGPsionicWheelRing Ring, int Index)>();
        var modes = new List<WGPsionicWheelPower>();
        var core = new List<WGPsionicWheelPower>();
        var overflow = new List<(WGPsionicWheelPower Power, int Slot)>();
        var keystones = new List<WGPsionicWheelPower>();
        var rest = new List<WGPsionicWheelPower>();
        var next = 0;

        foreach (var power in powers)
        {
            if (PageOf(power, byId) != page)
                continue;

            if (power.Parent != null && byId.ContainsKey(power.Parent))
            {
                modes.Add(power);
                continue;
            }

            if (page == WGPsionicWheelPage.Undercurrent)
            {
                // The first is the centre, the next six the ring, in the order they come.
                if (cells.Centre == null)
                {
                    cells.Centre = power.Id;
                    placed[power.Id] = (WGPsionicWheelRing.Centre, 0);
                }
                else if (next < InnerCells)
                {
                    cells.Inner[next] = power.Id;
                    placed[power.Id] = (WGPsionicWheelRing.Inner, next++);
                }
                else
                {
                    rest.Add(power);
                }

                continue;
            }

            if (power.Id == WGPsionics.BeStill && cells.Centre == null)
            {
                cells.Centre = power.Id;
                placed[power.Id] = (WGPsionicWheelRing.Centre, 0);
                continue;
            }

            switch (power.Page)
            {
                case WGPsionicPage.Power:
                    var slot = Slot(power, primary, secondary);
                    if (slot >= 0 && cells.Inner[slot] == null)
                    {
                        cells.Inner[slot] = power.Id;
                        placed[power.Id] = (WGPsionicWheelRing.Inner, slot);
                    }
                    else
                    {
                        overflow.Add((power, slot));
                    }

                    break;
                case WGPsionicPage.Core:
                    core.Add(power);
                    break;
                case WGPsionicPage.Keystone:
                    keystones.Add(power);
                    break;
                default:
                    rest.Add(power);
                    break;
            }
        }

        foreach (var power in core)
        {
            PlaceOuter(cells, placed, power.Id, CoreOuter);
        }

        foreach (var (power, slot) in overflow)
        {
            PlaceOuter(cells, placed, power.Id, slot >= 0 ? Beside(WGPsionicWheelRing.Inner, slot) : null);
        }

        PlaceModes(cells, placed, modes);
        foreach (var power in keystones)
        {
            PlaceOuter(cells, placed, power.Id, KeystoneOuter);
        }

        foreach (var power in rest)
        {
            PlaceOuter(cells, placed, power.Id, null);
        }

        PlaceModes(cells, placed, modes);
        foreach (var power in modes)
        {
            PlaceOuter(cells, placed, power.Id, null);
        }

        // A full ring spills into the cells a second discipline hasn't filled.
        if (page == WGPsionicWheelPage.Powers)
        {
            foreach (var slot in SecondarySlots)
            {
                if (cells.Hidden.Count == 0)
                    break;

                if (cells.Inner[slot] != null)
                    continue;

                cells.Inner[slot] = cells.Hidden[0];
                cells.Hidden.RemoveAt(0);
            }
        }

        return cells;
    }

    /// <summary>Whether a psion has anything for the Undercurrent page.</summary>
    public static bool HasUndercurrent(IReadOnlyList<WGPsionicWheelPower> powers)
    {
        foreach (var power in powers)
        {
            if (power.Page == WGPsionicPage.Undercurrent)
                return true;
        }

        return false;
    }

    /// <summary>The page a power is shown on. A mode is on its power's page, whatever its own says.</summary>
    public static WGPsionicWheelPage PageOf(WGPsionicWheelPower power, IReadOnlyDictionary<string, WGPsionicWheelPower> byId)
    {
        for (var i = 0; i < 4 && power.Parent != null && byId.TryGetValue(power.Parent, out var parent); i++)
        {
            power = parent;
        }

        return power.Page == WGPsionicPage.Undercurrent ? WGPsionicWheelPage.Undercurrent : WGPsionicWheelPage.Powers;
    }

    /// <summary>The inner cell a discipline's power belongs in by its depth, or -1 if it has none.</summary>
    public static int Slot(WGPsionicWheelPower power, string? primary, string? secondary)
    {
        if (power.Discipline == null)
            return -1;

        if (power.Discipline == primary)
            return power.Depth >= 1 && power.Depth <= PrimarySlots.Length ? PrimarySlots[power.Depth - 1] : -1;

        if (power.Discipline == secondary)
            return power.Depth >= 1 && power.Depth <= SecondarySlots.Length ? SecondarySlots[power.Depth - 1] : -1;

        return -1;
    }

    /// <summary>
    /// What an inner cell is for: whether it is the primary discipline's and at which depth. False for a cell out of range.
    /// </summary>
    public static bool SlotMeaning(int slot, out bool primary, out int depth)
    {
        primary = true;
        depth = Array.IndexOf(PrimarySlots, slot) + 1;
        if (depth > 0)
            return true;

        primary = false;
        depth = Array.IndexOf(SecondarySlots, slot) + 1;
        return depth > 0;
    }

    /// <summary>The outer cells that touch a cell, best first: where its modes go.</summary>
    public static int[]? Beside(WGPsionicWheelRing ring, int index)
    {
        return ring switch
        {
            WGPsionicWheelRing.Inner => new[] { index * 2, (index * 2 + 1) % OuterCells, (index * 2 + OuterCells - 1) % OuterCells },
            WGPsionicWheelRing.Outer => new[]
            {
                (index + 1) % OuterCells, (index + OuterCells - 1) % OuterCells,
                (index + 2) % OuterCells, (index + OuterCells - 2) % OuterCells,
            },
            _ => null,
        };
    }

    private static void PlaceModes(
        WGPsionicWheelCells cells,
        Dictionary<string, (WGPsionicWheelRing Ring, int Index)> placed,
        List<WGPsionicWheelPower> modes)
    {
        // A mode can have a mode of its own, so go round until nothing more finds its parent.
        var moved = true;
        while (moved)
        {
            moved = false;
            for (var i = 0; i < modes.Count; i++)
            {
                var mode = modes[i];
                if (mode.Parent == null || !placed.TryGetValue(mode.Parent, out var parent))
                    continue;

                PlaceOuter(cells, placed, mode.Id, Beside(parent.Ring, parent.Index));
                modes.RemoveAt(i--);
                moved = true;
            }
        }
    }

    private static void PlaceOuter(
        WGPsionicWheelCells cells,
        Dictionary<string, (WGPsionicWheelRing Ring, int Index)> placed,
        string id,
        int[]? preferred)
    {
        if (placed.ContainsKey(id) || cells.Hidden.Contains(id))
            return;

        var index = -1;
        if (preferred != null)
        {
            foreach (var wanted in preferred)
            {
                if (cells.Outer[wanted] != null)
                    continue;

                index = wanted;
                break;
            }
        }

        if (index < 0)
            index = Array.IndexOf(cells.Outer, null);

        if (index < 0)
        {
            cells.Hidden.Add(id);
            return;
        }

        cells.Outer[index] = id;
        placed[id] = (WGPsionicWheelRing.Outer, index);
    }

    /// <summary>A cell's place on the hex grid.</summary>
    public static (int Q, int R) Axial(WGPsionicWheelRing ring, int index)
    {
        switch (ring)
        {
            case WGPsionicWheelRing.Centre:
                return (0, 0);
            case WGPsionicWheelRing.Inner:
                return Steps[index % InnerCells];
            default:
                var a = Steps[index / 2 % InnerCells];
                if (index % 2 == 0)
                    return (a.Q * 2, a.R * 2);

                var b = Steps[(index / 2 + 1) % InnerCells];
                return (a.Q + b.Q, a.R + b.R);
        }
    }

    /// <summary>The cell at a place on the hex grid, if the wheel has one there.</summary>
    public static bool TryCell((int Q, int R) axial, out WGPsionicWheelRing ring, out int index)
    {
        ring = WGPsionicWheelRing.Centre;
        index = 0;
        var distance = (Math.Abs(axial.Q) + Math.Abs(axial.R) + Math.Abs(axial.Q + axial.R)) / 2;
        if (distance == 0)
            return true;

        if (distance > 2)
            return false;

        ring = distance == 1 ? WGPsionicWheelRing.Inner : WGPsionicWheelRing.Outer;
        var count = distance == 1 ? InnerCells : OuterCells;
        for (index = 0; index < count; index++)
        {
            if (Axial(ring, index) == axial)
                return true;
        }

        return false;
    }

    /// <summary>A cell's centre from the wheel's, in cell radii (centre to corner). Y grows downward.</summary>
    public static Vector2 Centre((int Q, int R) axial)
    {
        return new Vector2(1.5f * axial.Q, Sqrt3 * (axial.R + axial.Q / 2f));
    }

    /// <summary>The place on the hex grid a point falls in, given in cell radii from the wheel's centre.</summary>
    public static (int Q, int R) Pick(Vector2 point)
    {
        var q = 2f / 3f * point.X;
        var r = -1f / 3f * point.X + Sqrt3 / 3f * point.Y;
        var s = -q - r;
        var roundQ = MathF.Round(q);
        var roundR = MathF.Round(r);
        var roundS = MathF.Round(s);
        var offQ = MathF.Abs(roundQ - q);
        var offR = MathF.Abs(roundR - r);
        var offS = MathF.Abs(roundS - s);
        if (offQ > offR && offQ > offS)
            roundQ = -roundR - roundS;
        else if (offR > offS)
            roundR = -roundQ - roundS;

        return ((int) roundQ, (int) roundR);
    }

    /// <summary>What a power would take from a psion now, and whether they can pay it.</summary>
    public static WGPsionicWheelPay Pay(
        int cost,
        bool spendsAll,
        int holds,
        int debt,
        bool overdrawArmed,
        int maxDebt,
        out int total,
        out int borrowed)
    {
        total = spendsAll ? Math.Max(cost, holds) : cost;
        borrowed = 0;
        if (total <= 0)
            return WGPsionicWheelPay.Free;

        var left = holds;
        var owed = debt;
        if (!WGPsionicHolds.TrySpend(ref left, ref owed, total, overdrawArmed, maxDebt, out borrowed))
            return WGPsionicWheelPay.Short;

        return borrowed > 0 ? WGPsionicWheelPay.Borrowed : WGPsionicWheelPay.Held;
    }
}
