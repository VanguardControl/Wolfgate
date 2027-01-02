using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Land;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.NpcSquads;
using Content.Shared._WG.Cathedral.Land;
using Robust.Shared.Map;

namespace Content.Server._WG.Cathedral.News;

/// <summary>What players of the Choir have the beadles do: one squad that goes with them, or all that are free sent somewhere.</summary>
public sealed partial class WGCathedralGarrisonSystem
{
    /// <summary>How long a squad goes with somebody, and how often it is told again where they are.</summary>
    private static readonly TimeSpan LedFor = TimeSpan.FromMinutes(5), LedAgain = TimeSpan.FromSeconds(3);

    /// <summary>How long they are left to find their own way to somebody who stands still, and tiles that aren't worth telling them of.</summary>
    private static readonly TimeSpan LedStill = TimeSpan.FromSeconds(20);
    private const float LedMoved = 2f;

    /// <summary>Tiles from whoever leads them within which they stand where they are: the middle of them, and every one.</summary>
    private const float Beside = 3.5f, Trails = 6f;

    /// <summary>Tiles behind whoever leads them past which one is brought up, and how far behind he then comes into view.</summary>
    private const float Lost = 26f, Rejoins = 17f;

    /// <summary>The number of the squad a beadle is of, if it has one that can be led.</summary>
    public int? SquadNumber(EntityUid beadle) => SquadOf(beadle)?.Index;

    /// <summary>Who leads a squad now.</summary>
    public EntityUid? Leader(int squad)
    {
        return TryGet(out _, out var garrison) && squad < garrison.Squads.Count ? garrison.Squads[squad].Leader : null;
    }

    /// <summary>How many beadles somebody has with them.</summary>
    public int Led(EntityUid leader)
    {
        if (!TryGet(out var ground, out var garrison))
            return 0;

        return garrison.Squads.Where(squad => squad.Leader == leader).Sum(squad => Living(ground, squad));
    }

    /// <summary>Has a squad go with somebody, or stand where they stand now.</summary>
    public void Lead(int squad, EntityUid leader, bool hold)
    {
        if (!TryGet(out var ground, out var garrison) || squad >= garrison.Squads.Count)
            return;

        var led = garrison.Squads[squad];
        var now = _timing.CurTime;
        if (led.Errand != null)
        {
            led.Errand = null;
            ground.Comp.Sent.Remove(led.Index);
        }

        led.Question = null;
        Leave(led);
        led.Leader = leader;
        led.Until = now + LedFor;
        led.Holds = hold ? At(leader) : null;
        led.NextLed = now;
        led.LedTo = null;
        Rouse(ground, led, Men(ground, led), now);
    }

    /// <summary>Lets a squad go back to its round.</summary>
    public void Dismiss(int squad)
    {
        if (TryGet(out _, out var garrison) && squad < garrison.Squads.Count)
            LetGo(garrison.Squads[squad]);
    }

    private void LetGo(WGBeadleSquad squad)
    {
        squad.Leader = null;
        squad.Holds = null;
        squad.Troubled = _timing.CurTime;
    }

    /// <summary>What a squad does that goes with somebody. False once it no longer does.</summary>
    private bool GoWith(Entity<WGTimetableComponent> ground, WGBeadleSquad squad, List<EntityUid> men, TimeSpan now)
    {
        if (squad.Leader is not { } leader)
            return false;

        if (now >= squad.Until || TerminatingOrDeleted(leader) || !_mobs.IsAlive(leader) || !_world.IsChoir(leader) || Transform(leader).MapUid != ground.Owner)
        {
            LetGo(squad);
            return false;
        }

        if (now < squad.NextLed || !TryComp<WGSquadComponent>(squad.Order, out var order) || men.Any(man => _senses.InContact(man)))
            return true;

        squad.NextLed = now + LedAgain;
        var to = squad.Holds ?? At(leader);
        if (squad.Holds == null)
            CatchUp(ground, men, to);
        if ((Middle(men) - to).Length() <= Beside && men.All(man => (At(man) - to).Length() <= Trails))
            return true;

        // Whoever is told again looks for their way from the beginning.
        if (squad.LedTo is { } told && (told - to).Length() < LedMoved && now < squad.LedSince + LedStill)
            return true;

        (squad.LedTo, squad.LedSince) = (to, now);
        _squads.Command((squad.Order.Value, order), WGSquadOrder.Move, _squads.Footing(ground, to, Middle(men)), new List<EntityCoordinates>(), together: true);
        return true;
    }

    /// <summary>
    /// Brings up everybody who has been left behind and whom nobody sees. The ground round them is put away once no
    /// player is near, and they would find no way over it.
    /// </summary>
    private void CatchUp(Entity<WGTimetableComponent> ground, List<EntityUid> men, Vector2 to)
    {
        foreach (var man in men)
        {
            var way = At(man) - to;
            if (way.Length() <= Lost || !_table.IsUnseen(ground, At(man)))
                continue;

            var place = _squads.Footing(ground, to + Vector2.Normalize(way) * Rejoins, At(man));
            var at = _transform.ToMapCoordinates(place).Position;
            if (_table.IsUnseen(ground, at) && !_squads.IsUnderShip(ground, at))
                _squads.Bring(man, place);
        }
    }

    /// <summary>Sends every squad that has nothing else to do somewhere, to look for whoever is there. How many went.</summary>
    public int SendAll(Vector2 to)
    {
        if (!TryGet(out var ground, out var garrison) || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return 0;

        var sent = 0;
        foreach (var squad in garrison.Squads.Where(squad => IsFree(ground, squad)).ToArray())
        {
            Send(ground, layer, squad, to, true, _timing.CurTime);
            if (squad.Errand != null)
                sent++;
        }

        return sent;
    }

    /// <summary>How many beadles are left, and how many there have been.</summary>
    public (int Living, int Mustered) Strength()
    {
        return TryGet(out var ground, out var garrison)
            ? (garrison.Squads.Sum(squad => Living(ground, squad)), garrison.Squads.Count * WGCathedralTimetable.SquadSize)
            : (0, 0);
    }

    /// <summary>The loudest places they know of, loudest first.</summary>
    public List<(Vector2 At, float Amount)> Heard(int most)
    {
        return TryGet(out _, out var garrison)
            ? garrison.Noise.Values.OrderByDescending(noise => noise.Amount).Take(most).Select(noise => (noise.At, noise.Amount)).ToList()
            : new List<(Vector2, float)>();
    }
}
