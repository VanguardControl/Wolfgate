using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.NpcSquads;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Robust.Shared.Audio;
using Robust.Shared.Map;

namespace Content.Server._WG.Cathedral.News;

/// <summary>Where it is loud, who goes there, and how they come in: on the bell, all of them at once.</summary>
public sealed partial class WGCathedralGarrisonSystem
{
    /// <summary>Tiles along one side of a square that noise is counted in.</summary>
    private const float Square = 32f;

    /// <summary>The least noise anybody is sent to, how much of it takes each squad, and what is left of it after a second.</summary>
    private const float Worth = 5f, EachSquad = 10f, Fades = 0.9f;

    /// <summary>What a runner's report counts for at the place they tell of.</summary>
    private const float Reported = 10f;

    /// <summary>Tiles short of the place at which they set the lantern down.</summary>
    private const float ShortBy = 11f;

    /// <summary>Tiles from a squad's round at which it hears a shot, and a quiet one.</summary>
    private const float HearsShots = 60f, HearsQuiet = 15f;

    /// <summary>Tiles from which the lantern is heard as it is set down.</summary>
    private const float HeardFrom = 26f;

    /// <summary>Tiles from the place within which a squad that was called goes straight in, and tiles between two that use one door.</summary>
    private const float CalledNear = 40f, Abreast = 4f;

    private static readonly TimeSpan ShareEvery = TimeSpan.FromSeconds(5), LooksFor = TimeSpan.FromSeconds(60), LongestMarch = TimeSpan.FromSeconds(45);

    /// <summary>What a squad that was called takes at the most to come, and how long it stands until all of it is there.</summary>
    private static readonly TimeSpan CalledWithin = TimeSpan.FromSeconds(4), Gathers = TimeSpan.FromSeconds(2);

    private static readonly SoundSpecifier Knock = new SoundPathSpecifier("/Audio/_WG/Cathedral/Shard/lantern.ogg", AudioParams.Default.WithMaxDistance(HeardFrom).WithVolume(2f));

    /// <summary>Counts a noise that a squad may hear, and again at half strength across the world a breath later. 1 is a shot, 15 a blast.</summary>
    public void Noise(EntityUid mob, float amount, bool quiet = false)
    {
        if (!TryGet(out var ground, out var garrison) || Transform(mob).MapUid != ground.Owner || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return;

        var now = _timing.CurTime;
        var at = At(mob);
        var made = new WGCathedralNoiseEvent(ground, at, quiet ? amount * 0.5f : amount);
        RaiseLocalEvent(ref made);
        var reach = quiet ? HearsQuiet : HearsShots;
        if (Heard(at))
            Count(garrison, at, amount);
        if (!quiet && _chapels.Kept(WGCathedralChapelKind.OrganLoft) && !_quiet.IsQuiet(mob))
            Repeats(layer.Centre * 2f - at, amount);

        bool Heard(Vector2 where) => garrison.Squads.Any(squad => Place(ground, layer, squad, now) is { } place && (place - where).Length() < reach);
    }

    /// <summary>Tells every squad of a noise at a place on the map.</summary>
    public void Noise(Vector2 at, float amount)
    {
        if (TryGet(out _, out var garrison))
            Count(garrison, at, amount);
    }

    /// <summary>Has a noise be heard a breath from now, half as loud, at the place across the world from where it was made.</summary>
    public void Repeats(Vector2 across, float amount)
    {
        if (TryGet(out _, out var garrison))
            garrison.Echoes.Add((_timing.CurTime + TimeSpan.FromSeconds(WGCathedralBreath.Length), across, amount * 0.5f));
    }

    private static void Count(WGCathedralGarrisonComponent garrison, Vector2 at, float amount)
    {
        var square = new Vector2i((int) MathF.Floor(at.X / Square), (int) MathF.Floor(at.Y / Square));
        garrison.Noise[square] = (garrison.Noise.GetValueOrDefault(square).Amount + amount, at);
    }

    /// <summary>Where a squad is, body or no body; null if nobody of it is left.</summary>
    private Vector2? Place(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, WGBeadleSquad squad, TimeSpan now)
    {
        var first = ground.Comp.Table!.LineOf(squad.Index);
        if (Enumerable.Range(first, WGCathedralTimetable.SquadSize).All(line => ground.Comp.Gone[line]))
            return null;

        var men = Men(ground, squad);
        if (men.Count > 0)
            return At(men[0]);

        return squad.Errand is { } errand
            ? errand.Stage == WGErrandStage.March ? errand.From : errand.To
            : _table.Where(ground, first, now).At + layer.Centre;
    }

    /// <summary>Lets noise die away, and shares the squads that have nothing else to do out over the loudest places.</summary>
    private void Listen(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, WGCathedralGarrisonComponent garrison, TimeSpan now)
    {
        for (var i = garrison.Echoes.Count - 1; i >= 0; i--)
        {
            var (when, at, amount) = garrison.Echoes[i];
            if (now < when)
                continue;

            garrison.Echoes.RemoveAt(i);
            Count(garrison, at, amount);
        }

        if (now < garrison.NextShare)
            return;

        garrison.NextShare = now + ShareEvery;
        var standing = garrison.Squads.Count(squad => Place(ground, layer, squad, now) != null);
        foreach (var (square, noise) in garrison.Noise.OrderByDescending(pair => pair.Value.Amount).ToArray())
        {
            var left = noise.Amount * MathF.Pow(Fades, (float) ShareEvery.TotalSeconds);
            if (left < 0.5f)
                garrison.Noise.Remove(square);
            else
                garrison.Noise[square] = noise with { Amount = left };

            if (noise.Amount < Worth)
                continue;

            var wanted = Math.Min((int) MathF.Ceiling(noise.Amount / EachSquad), Math.Max(1, standing / 2))
                         - garrison.Squads.Count(squad => squad.Errand is { } errand && (errand.To - noise.At).Length() < Square * 1.5f);
            foreach (var squad in Nearest(ground, layer, garrison.Squads.Where(squad => IsFree(ground, squad)), noise.At, wanted, now))
            {
                Send(ground, layer, squad, noise.At, false, now);
            }
        }
    }

    /// <summary>So many of some squads that have anybody left, the nearest to a place first.</summary>
    private WGBeadleSquad[] Nearest(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, IEnumerable<WGBeadleSquad> squads, Vector2 to, int count, TimeSpan now)
    {
        return squads.Select(squad => (Squad: squad, Place: Place(ground, layer, squad, now)))
            .Where(pair => pair.Place != null)
            .OrderBy(pair => (pair.Place!.Value - to).LengthSquared())
            .Select(pair => pair.Squad)
            .Take(Math.Max(0, count)).ToArray();
    }

    /// <summary>Calls squads to a place at once, in by a door if nobody looks there: those that are free, or on their way there. Returns how many come.</summary>
    public int Call(Vector2 to, Vector2 door, int count)
    {
        if (!TryGet(out var ground, out var garrison) || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return 0;

        var now = _timing.CurTime;
        var called = Nearest(ground, layer, garrison.Squads.Where(squad => IsFree(ground, squad) || IsComing(squad)), to, count, now);
        for (var i = 0; i < called.Length; i++)
        {
            // Three abreast, and the next three behind them.
            var beside = new Vector2((i % 3 + 1) / 2 * (i % 3 == 1 ? -Abreast : Abreast), i / 3 * Abreast);
            Send(ground, layer, called[i], to, true, now, door + beside);
        }

        return called.Length;

        bool IsComing(WGBeadleSquad squad)
        {
            return squad is { Question: null, Leader: null, Taking: null, Errand: { Stage: WGErrandStage.March, Door: null } errand }
                   && (errand.To - to).Length() < Square * 1.5f && Men(ground, squad).Count == 0;
        }
    }

    private bool IsFree(Entity<WGTimetableComponent> ground, WGBeadleSquad squad)
    {
        return squad is { Errand: null, Question: null, Leader: null, Taking: null } && !Men(ground, squad).Any(man => _senses.InContact(man));
    }

    /// <summary>The squad somebody can reach soonest, going at a pace, and where they would meet it; none further than so many tiles.</summary>
    public (int Squad, Vector2 At)? Soonest(Vector2 from, float pace, float within)
    {
        if (!TryGet(out var ground, out var garrison) || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return null;

        var now = _timing.CurTime;
        (int, Vector2)? best = null;
        var soonest = double.MaxValue;
        foreach (var squad in garrison.Squads)
        {
            if (Place(ground, layer, squad, now) is not { } here || (here - from).Length() > within)
                continue;

            // One that has left its round stands somewhere; the others are met on the way.
            var line = ground.Comp.Table!.LineOf(squad.Index);
            var stays = squad.Order != null || squad.Errand != null;
            for (var s = 0; s < within / pace * 2f && s < soonest; s++)
            {
                var place = stays ? here : _table.Where(ground, line, now + TimeSpan.FromSeconds(s)).At + layer.Centre;
                if ((place - from).Length() > s * pace)
                    continue;

                soonest = s;
                best = (squad.Index, place);
                break;
            }
        }

        return best;
    }

    /// <summary>Where a squad is now, for somebody on their way to it.</summary>
    public Vector2? Where(int squad)
    {
        return TryGet(out var ground, out var garrison) && squad < garrison.Squads.Count && TryComp<WGCathedralLayerComponent>(ground, out var layer)
            ? Place(ground, layer, garrison.Squads[squad], _timing.CurTime)
            : null;
    }

    /// <summary>Tells a squad of a visitor who was seen somewhere. It goes there, unless it is busy.</summary>
    public void Tell(int squad, Vector2 at)
    {
        if (!TryGet(out var ground, out var garrison) || squad >= garrison.Squads.Count || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return;

        Count(garrison, at, Reported);
        if (IsFree(ground, garrison.Squads[squad]))
            Send(ground, layer, garrison.Squads[squad], at, true, _timing.CurTime);
    }

    /// <summary>Somebody they believe says that a visitor went another way. Every squad that is after them goes and looks there.</summary>
    public void Mislead(EntityUid visitor, Vector2 to)
    {
        if (!TryGet(out var ground, out var garrison) || !TryComp<WGCathedralLayerComponent>(ground, out var layer))
            return;

        // Nobody looks past the edge of the world.
        var off = to - layer.Centre;
        if (off.Length() > layer.Radius - 4f)
            to = layer.Centre + Vector2.Normalize(off) * (layer.Radius - 4f);
        to = _transform.ToMapCoordinates(_squads.Footing(ground, to)).Position;
        foreach (var squad in garrison.Squads)
        {
            if (squad.Leader != null || squad.Taking != null || !Men(ground, squad).Any(man => _news.Suspicion(man, visitor) >= WGSuspicion.Hunted))
                continue;

            squad.Question = null;
            squad.Errand = null;
            Send(ground, layer, squad, to, true, _timing.CurTime);
        }
    }

    /// <summary>Whether a beadle has been told of somebody at a place, so that whoever is there is looked at twice.</summary>
    public bool WasTold(EntityUid beadle, Vector2 at)
    {
        return SquadOf(beadle)?.Errand is { Told: true } errand && (errand.To - at).Length() < 16f;
    }

    private void Send(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, WGBeadleSquad squad, Vector2 to, bool told, TimeSpan now, Vector2? door = null)
    {
        if (Place(ground, layer, squad, now) is not { } from)
            return;

        squad.Errand = new WGBeadleErrand { To = to, From = from, Told = told, Door = door };
        squad.Errand.Due = now + Time(squad.Errand);
        ground.Comp.Sent.Add(squad.Index);
        Log.Debug($"Squad {squad.Index} is sent from {from} to {to}.");
    }

    /// <summary>What a march takes, roads and all, up to where they stand and wait.</summary>
    private static TimeSpan Time(Vector2 from, Vector2 to)
    {
        return TimeSpan.FromSeconds(Math.Max(0f, (to - from).Length() - ShortBy - 6f) * 1.2f / Pace);
    }

    /// <summary>What a squad takes until it comes, with nobody to see it on the way.</summary>
    private static TimeSpan Time(WGBeadleErrand errand)
    {
        var march = Time(errand.From, errand.To);
        return errand.Door != null && march > CalledWithin ? CalledWithin : march;
    }

    /// <summary>Takes a squad's errand a step further.</summary>
    private void GoOn(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, WGBeadleSquad squad, WGBeadleErrand errand, List<EntityUid> men, TimeSpan now)
    {
        if (Place(ground, layer, squad, now) == null)
        {
            Return(ground, squad, now);
            return;
        }

        if (GoesInEarly(ground, squad, errand, now))
            return;

        men = Men(ground, squad);
        switch (errand.Stage)
        {
            case WGErrandStage.March when men.Count == 0 || errand.Short == null && Lines(ground, squad).Any(line => _table.IsAway(ground, line)):
                if (men.Count == 0 && now < errand.Due)
                    return;

                // Nobody is there any more: they have looked, and gone home.
                if (men.Count == 0 && errand.Search != null && _table.Nearest(errand.To - layer.Centre, ghosts: false) > WGTimetableSystem.Far)
                {
                    if (!SearchOn(ground, layer, squad, errand.Search, now))
                        Return(ground, squad, now);
                    return;
                }

                if (_table.Nearest(errand.To - layer.Centre, ghosts: false) > WGTimetableSystem.Far)
                {
                    if (men.Count == 0)
                        Return(ground, squad, now);
                    else
                        March(ground, squad, errand, men, now);
                    return;
                }

                // Those who are left lie where they fell, and nobody else can come.
                if (men.Count == 0 && !Lines(ground, squad).Any(line => _table.IsAway(ground, line)))
                {
                    Return(ground, squad, now);
                    return;
                }

                Appear(ground, layer, squad, errand, men);
                return;

            case WGErrandStage.March:
                if (errand.Short is not { } halt)
                {
                    March(ground, squad, errand, men, now);
                    return;
                }

                // With nobody to see them they need no legs.
                if ((At(men[0]) - errand.To).Length() > WGTimetableSystem.Far && men.All(man => _table.Nearest(At(man) - layer.Centre) > WGTimetableSystem.Far))
                {
                    (errand.From, errand.Short) = (At(men[0]), null);
                    errand.Due = now + Time(errand);
                    Stow(ground, squad, men);
                    return;
                }

                if ((Middle(men) - halt).Length() > 4f && now < errand.Due)
                    return;

                if (errand.Search != null)
                {
                    errand.Stage = WGErrandStage.In;
                    errand.Due = now + LooksAbout;
                    return;
                }

                errand.Stage = WGErrandStage.Stand;
                var held = TimeSpan.FromSeconds(WGCathedralBreath.Length - WGCathedralBreath.Stroke);
                errand.Due = errand.Door != null ? now + Gathers : WGCathedralBreath.NextStroke(now) + held;
                _audio.PlayPvs(Knock, men[0]);
                _ash.Jump(Transform(men[0]).Coordinates, WGAshJump.Knock, HeardFrom);
                return;

            case WGErrandStage.Stand when now >= errand.Due:
                GoIn(ground, squad, errand, now);
                return;

            case WGErrandStage.In when now >= errand.Due && !men.Any(man => _senses.InContact(man)):
                if (errand.Search == null || !SearchOn(ground, layer, squad, errand.Search, now))
                    Return(ground, squad, now);
                return;
        }
    }

    private int Living(Entity<WGTimetableComponent> ground, WGBeadleSquad squad)
    {
        return Lines(ground, squad).Count(line => !ground.Comp.Gone[line]);
    }

    /// <summary>The lines of a squad's own in the table.</summary>
    private static IEnumerable<int> Lines(Entity<WGTimetableComponent> ground, WGBeadleSquad squad)
    {
        return Enumerable.Range(ground.Comp.Table!.LineOf(squad.Index), WGCathedralTimetable.SquadSize);
    }

    private Vector2 Middle(List<EntityUid> men)
    {
        return men.Aggregate(Vector2.Zero, (sum, man) => sum + At(man)) / men.Count;
    }

    /// <summary>Has a squad that is on the ground walk to where it will wait.</summary>
    private void March(Entity<WGTimetableComponent> ground, WGBeadleSquad squad, WGBeadleErrand errand, List<EntityUid> men, TimeSpan now)
    {
        var from = Middle(men);
        var way = from - errand.To;
        var shortBy = errand.Search != null ? 1f : errand.Door != null && way.Length() < CalledNear ? CalledNear : ShortBy;
        var halt = way.Length() <= shortBy ? from : errand.To + Vector2.Normalize(way) * shortBy;
        var spot = _squads.Footing(ground, halt, from);
        errand.Short = _transform.ToMapCoordinates(spot).Position;
        errand.Due = now + Time(from, errand.To) + LongestMarch;
        Rouse(ground, squad, men, now);
        if (TryComp<WGSquadComponent>(squad.Order, out var order))
            _squads.Command((squad.Order.Value, order), WGSquadOrder.Move, spot, new List<EntityCoordinates>());
    }

    /// <summary>Puts a squad that has come without a body on the ground, two of them at a time, where nobody is looking.</summary>
    private void Appear(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, WGBeadleSquad squad, WGBeadleErrand errand, List<EntityUid> men)
    {
        if (men.Count == 0)
        {
            var way = errand.From - errand.To;
            var angle = way.LengthSquared() < 1f ? Angle.Zero : new Angle(way);
            var spot = errand.Door is { } door && _table.IsUnseen(door - layer.Centre) && _squads.IsClear(ground, door) ? door : (Vector2?) null;
            // All round and three deep, and as far out again if a crowd is there.
            for (var n = 0; n < 72 && spot == null; n++)
            {
                var turn = (n / 3 + 1) / 2 * (n / 3 % 2 == 0 ? 1 : -1) * MathF.PI / 6f;
                var at = errand.To + new Angle(angle.Theta + turn).ToVec() * (16f + n % 3 * 3f + n / 36 * 9f);
                if (_table.IsUnseen(at - layer.Centre) && _squads.IsClear(ground, at))
                    spot = at;
            }

            if (spot is not { } found)
                return;

            errand.From = found;
        }

        var first = ground.Comp.Table!.LineOf(squad.Index);
        var brought = 0;
        for (var line = first; line < first + WGCathedralTimetable.SquadSize && brought < 2; line++)
        {
            if (!_table.IsAway(ground, line))
                continue;

            var off = new Vector2((line - first) % 2 == 0 ? 0.7f : -0.7f, (line - first) / 2 * -0.9f);
            if (_table.Bring(ground, line, _squads.Footing(ground, errand.From + off)) is { } man)
                _table.Lose((man, Comp<WGTimetableWalkerComponent>(man)));
            brought++;
        }
    }

    /// <summary>A squad's errand is over: it goes back to its round.</summary>
    private void Return(Entity<WGTimetableComponent> ground, WGBeadleSquad squad, TimeSpan now)
    {
        squad.Errand = null;
        squad.Troubled = now;
        ground.Comp.Sent.Remove(squad.Index);
        if (TryComp<WGSquadComponent>(squad.Order, out var order))
            _squads.Command((squad.Order.Value, order), WGSquadOrder.Hold, posts: Stands(ground, _squads.Standing(order)));
    }
}
