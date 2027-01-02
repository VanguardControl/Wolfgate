using System.Numerics;
using Content.Client._WG.Psionics.Wheel;
using Content.Shared._WG.Psionics;

namespace Content.Client._WG.Psionics.Mind;

/// <summary>Where one power sits in the mind. With no <paramref name="Id"/> it is one that is still to come.</summary>
/// <param name="Shell">0 is the body's own, 1 to 4 a depth, 5 the outermost. A mode sits half a shell outside its power.</param>
/// <param name="Angle">Degrees clockwise from the top.</param>
/// <param name="Arch">On the arch overhead, underneath: what an Esper does inside other minds.</param>
public readonly record struct WGMindSeat(string? Id, float Shell, float Angle, bool Arch = false);

/// <summary>
/// The shape of the mind in game pixels: shells round the body, one for each depth, with every power in the same
/// direction as on the wheel. No interface types, so it can be tested alone.
/// </summary>
public static class WGMindLayout
{
    public const float Outermost = 5f;

    /// <summary>The core along the bottom, in this order, with going still straight below the body.</summary>
    private static readonly string[] Core =
    {
        WGPsionics.Overdraw, "WGPsionicSink", "WGPsionicLook", WGPsionics.BeStill, "WGPsionicResonance", "WGPsionicExchange", "WGPsionicPair",
    };

    private const float CoreStep = 24f;
    private const float Beside = 22f;
    private const float ModeStep = 15f;

    /// <summary>How far a power keeps from the edge of the chat, and from another power it is moved beside.</summary>
    private const float Margin = 14f;
    private const float Room = 34f;

    /// <summary>The first discipline climbs the right side with depth; the second is its reflection.</summary>
    private static readonly float[] Climb = { 107f, 91f, 63f, 35f };

    private static readonly (int Primary, int Secondary) Deepest = WGPsionicRanks.Depths(WGPsionicRanks.Max);

    /// <summary>Keystones take the outermost shell, on either side of the top.</summary>
    private static readonly float[] Crown = { 341f, 19f, 0f, 322f, 38f };

    /// <summary>Seats every power an Esper has, and the depths that ranks have yet to open.</summary>
    public static List<WGMindSeat> Arrange(
        IReadOnlyList<WGPsionicWheelPower> powers,
        string? primary,
        string? secondary,
        int primaryDepth,
        int secondaryDepth)
    {
        var seats = new List<WGMindSeat>();
        var known = new HashSet<string>();
        foreach (var power in powers)
        {
            known.Add(power.Id);
        }

        var core = new List<string>();
        foreach (var id in Core)
        {
            if (known.Contains(id))
                core.Add(id);
        }

        var ranks = new Dictionary<(bool First, int Depth), List<string>>();
        var modes = new List<WGPsionicWheelPower>();
        var arch = new List<string>();
        var crown = new List<string>();
        var rest = new List<string>();
        foreach (var power in powers)
        {
            if (power.Parent != null && known.Contains(power.Parent))
            {
                modes.Add(power);
                continue;
            }

            switch (power.Page)
            {
                case WGPsionicPage.Core:
                    if (!core.Contains(power.Id))
                        core.Add(power.Id);
                    break;
                case WGPsionicPage.Undercurrent:
                    arch.Add(power.Id);
                    break;
                case WGPsionicPage.Keystone:
                    crown.Add(power.Id);
                    break;
                default:
                    if (power.Discipline == null || power.Depth is < 1 or > 4 || power.Discipline != primary && power.Discipline != secondary)
                    {
                        rest.Add(power.Id);
                        break;
                    }

                    var key = (power.Discipline == primary, power.Depth);
                    if (!ranks.TryGetValue(key, out var shared))
                        ranks[key] = shared = new List<string>();
                    shared.Add(power.Id);
                    break;
            }
        }

        // Going still keeps the bottom whatever else there is.
        var still = core.IndexOf(WGPsionics.BeStill);
        var middle = still >= 0 ? still : (core.Count - 1) / 2f;
        var step = core.Count > 8 ? 168f / (core.Count - 1) : CoreStep;
        for (var i = 0; i < core.Count; i++)
        {
            seats.Add(new WGMindSeat(core[i], 0f, 180f + (i - middle) * step));
        }

        foreach (var ((first, depth), shared) in ranks)
        {
            for (var i = 0; i < shared.Count; i++)
            {
                seats.Add(new WGMindSeat(shared[i], depth, Side(first, depth, (i - (shared.Count - 1) / 2f) * Beside)));
            }
        }

        for (var depth = primaryDepth + 1; primary != null && depth <= Deepest.Primary; depth++)
        {
            if (!ranks.ContainsKey((true, depth)))
                seats.Add(new WGMindSeat(null, depth, Side(true, depth, 0f)));
        }

        for (var depth = secondaryDepth + 1; secondary != null && depth <= Deepest.Secondary; depth++)
        {
            if (!ranks.ContainsKey((false, depth)))
                seats.Add(new WGMindSeat(null, depth, Side(false, depth, 0f)));
        }

        for (var i = 0; i < crown.Count; i++)
        {
            seats.Add(new WGMindSeat(crown[i], Outermost, i < Crown.Length ? Crown[i] : 60f + i * 24f));
        }

        for (var i = 0; i < rest.Count; i++)
        {
            seats.Add(new WGMindSeat(rest[i], 2f, 180f + (i - (rest.Count - 1) / 2f) * CoreStep));
        }

        for (var i = 0; i < arch.Count; i++)
        {
            seats.Add(new WGMindSeat(arch[i], 0f, (i - (arch.Count - 1) / 2f) * Math.Min(26f, 170f / arch.Count), true));
        }

        foreach (var parent in new List<WGMindSeat>(seats))
        {
            if (parent.Id == null)
                continue;

            var mine = new List<string>();
            foreach (var mode in modes)
            {
                if (mode.Parent == parent.Id)
                    mine.Add(mode.Id);
            }

            for (var i = 0; i < mine.Count; i++)
            {
                seats.Add(new WGMindSeat(mine[i], parent.Shell + 0.62f, parent.Angle + (i - (mine.Count - 1) / 2f) * ModeStep * 2f
                    + (mine.Count == 1 ? ModeStep * (parent.Angle < 180f ? 1f : -1f) : 0f), parent.Arch));
            }
        }

        return seats;
    }

    /// <summary>
    /// Moves whatever would sit under a box, such as the chat, along its shell to the nearest place that is free.
    /// The box is measured from the body.
    /// </summary>
    public static void Clear(List<WGMindSeat> seats, Vector2 half, UIBox2 box)
    {
        if (box.Width <= 0f || box.Height <= 0f)
            return;

        var blocked = new UIBox2(box.Left - Margin, box.Top - Margin, box.Right + Margin, box.Bottom + Margin);
        var taken = new List<(bool Arch, Vector2 At)>();
        var moved = new List<int>();
        for (var i = 0; i < seats.Count; i++)
        {
            var at = Offset(seats[i], half);
            if (blocked.Contains(at))
                moved.Add(i);
            else
                taken.Add((seats[i].Arch, at));
        }

        foreach (var i in moved)
        {
            var seat = seats[i];
            // Once with room for a whole sign, and if there is none, wherever two don't quite touch.
            if (!Slide(ref seat, half, blocked, taken, Room) && !Slide(ref seat, half, blocked, taken, Room * 0.6f))
                continue;

            seats[i] = seat;
            taken.Add((seat.Arch, Offset(seat, half)));
        }
    }

    private static bool Slide(ref WGMindSeat seat, Vector2 half, UIBox2 blocked, List<(bool Arch, Vector2 At)> taken, float room)
    {
        for (var turn = 1; turn <= 90; turn++)
        {
            for (var side = -1; side <= 1; side += 2)
            {
                var there = seat with { Angle = seat.Angle + turn * 2f * side };
                var at = Offset(there, half);
                if (blocked.Contains(at) || there.Arch && at.Y > 0f)
                    continue;

                var free = true;
                foreach (var (arch, other) in taken)
                {
                    free &= arch != there.Arch || (other - at).LengthSquared() >= room * room;
                }

                if (!free)
                    continue;

                seat = there;
                return true;
            }
        }

        return false;
    }

    private static float Side(bool first, int depth, float turn)
    {
        var angle = Climb[depth - 1] + turn;
        return first ? angle : 360f - angle;
    }

    /// <summary>Half the width and height of a shell, given half the picture's.</summary>
    public static Vector2 Shell(float shell, Vector2 half)
    {
        var tall = Math.Max(70f, half.Y - 22f);
        var wide = Math.Min(half.X - 15f, tall * 1.62f);
        var low = Math.Max(46f, tall * 0.37f);
        var near = Math.Min(wide * 0.8f, Math.Max(62f, wide * 0.35f));
        var share = Math.Min(shell, Outermost) / Outermost;
        return new Vector2(near + (wide - near) * share, low + (tall - low) * share);
    }

    /// <summary>Where a seat is from the body, x to the right and y down.</summary>
    public static Vector2 Offset(WGMindSeat seat, Vector2 half)
    {
        var angle = (seat.Angle - 90f) / 180f * MathF.PI;
        var size = seat.Arch ? new Vector2(Math.Min(half.X - 30f, half.Y * 1.25f), half.Y - 40f) * (seat.Shell > 0f ? 0.8f : 1f) : Shell(seat.Shell, half);
        return new Vector2(MathF.Cos(angle) * size.X, MathF.Sin(angle) * size.Y);
    }

    /// <summary>How far below the body a rank's light is. The Esper stands on the one they have.</summary>
    public static float RankDrop(int rank, int current, float half)
    {
        return (rank - Math.Max(1, current)) * Math.Min(44f, (half - 20f) / 4.2f);
    }

    /// <summary>Where one of the colours burns round the body.</summary>
    public static Vector2 Flame(int index, int count, Vector2 half)
    {
        var angle = index / (float) count * MathF.Tau - MathF.PI / 2f;
        return new Vector2(MathF.Cos(angle) * Math.Min(half.X - 24f, 88f), MathF.Sin(angle) * Math.Min(half.Y - 60f, 62f));
    }
}
