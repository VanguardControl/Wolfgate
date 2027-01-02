using System.Linq;
using Content.Server._WG.Cathedral.World;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.Cathedral.World;

namespace Content.Server._WG.Cathedral.People;

/// <summary>Somebody else walks the lines of the dead once the world is under. While a crowd is on it, whole squads come back on each stroke.</summary>
public sealed partial class WGTimetableSystem
{
    /// <summary>How often one line gets somebody new.</summary>
    private static readonly TimeSpan FillsEvery = TimeSpan.FromSeconds(20);

    /// <summary>Beadles and hounds come first. Nobody takes the place of a visitor who has stayed.</summary>
    private void Fill(Entity<WGTimetableComponent> ground, TimeSpan now)
    {
        if (!_world.TryGetWorld(out var world))
            return;

        if (world.Value.Comp.Phase == WGCathedralPhase.Up)
            Relieve(ground, now);
        if (now < ground.Comp.NextFill || world.Value.Comp.Phase != WGCathedralPhase.Under)
            return;

        ground.Comp.NextFill = now + FillsEvery;
        var table = ground.Comp.Table!;
        for (var i = 0; i < table.Stays; i++)
        {
            var line = (table.Beadles + i) % table.Stays;
            if (!ground.Comp.Gone[line] || !IsOut(ground.Comp, table.SquadOf(line)))
                continue;

            (ground.Comp.Gone[line], ground.Comp.Bodies[line]) = (false, null);
            return;
        }
    }

    /// <summary>Has some of the squads that have fallen to the last walk their rounds again, each from wherever it would be by now.</summary>
    private void Relieve(Entity<WGTimetableComponent> ground, TimeSpan now)
    {
        var breath = WGCathedralBreath.Count(now);
        if (ground.Comp.Relieved == breath)
            return;

        ground.Comp.Relieved = breath;
        var left = WGCathedralCrowd.Squads(_world.Crowd());
        for (var squad = 0; squad < ground.Comp.Mustered && left > 0; squad++)
        {
            var first = ground.Comp.Table!.LineOf(squad);
            if (ground.Comp.Sent.Contains(squad) || !Enumerable.Range(first, WGCathedralTimetable.SquadSize).All(line => ground.Comp.Gone[line]))
                continue;

            Array.Fill(ground.Comp.Gone, false, first, WGCathedralTimetable.SquadSize);
            Array.Fill(ground.Comp.Bodies, null, first, WGCathedralTimetable.SquadSize);
            left--;
        }
    }

    /// <summary>Whether a squad has been mustered or a pack let out. Pilgrims, who have neither, always are.</summary>
    private static bool IsOut(WGTimetableComponent table, int squad)
    {
        return squad < 0 || (WGCathedralTimetable.IsPack(squad) ? table.Packs.Contains(squad - WGCathedralTimetable.Squads) : squad < table.Mustered);
    }
}
