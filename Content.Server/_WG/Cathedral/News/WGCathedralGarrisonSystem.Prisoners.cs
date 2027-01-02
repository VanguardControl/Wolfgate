using System.Linq;
using System.Numerics;
using Content.Server._WG.Cathedral.Beds;
using Content.Server._WG.Cathedral.People;
using Content.Server._WG.Cathedral.Prisoners;
using Content.Server._WG.NpcSquads;
using Content.Server.Carrying;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared.Buckle.Components;
using Content.Shared.Ghost;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._WG.Cathedral.News;

/// <summary>What becomes of whoever goes down before the beadles: one takes them over a shoulder, and they are brought to the Cells.</summary>
public sealed partial class WGCathedralGarrisonSystem
{
    /// <summary>Tiles from a squad within which it sees to somebody who is down, and from which one of them can lift them.</summary>
    private const float TakesWithin = 12f, Lifts = 1.7f;

    /// <summary>Tiles from the cell they go on from if somebody is there to see them come, between reminders, and at which they count as there.</summary>
    private const float ComesFrom = 18f, EachLeg = 18f, AtCell = 2.6f;

    /// <summary>Lines a beadle has for it in <c>news.ftl</c>.</summary>
    private const int TakeLines = 3;

    /// <summary>How long they walk before they can be out of sight, how often they are told where to go, and when they give it up.</summary>
    private static readonly TimeSpan WalksFor = TimeSpan.FromSeconds(12), TakeAgain = TimeSpan.FromSeconds(4), GivesUp = TimeSpan.FromSeconds(180), LooksDown = TimeSpan.FromSeconds(1);

    [Dependency] private CarryingSystem _carrying = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGCathedralCellSystem _cells = default!;
    [Dependency] private WGCathedralWheelchairSystem _chairs = default!;

    /// <summary>What a squad does about somebody who is down. False while there is nobody, or something worse to see to.</summary>
    private bool Takes(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, WGBeadleSquad squad, List<EntityUid> men, TimeSpan now)
    {
        if (squad.Taking is not { } taking)
        {
            if (squad.Question != null || now < squad.NextTake)
                return false;

            squad.NextTake = now + LooksDown;
            if (men.Any(man => _senses.InContact(man)) || Fallen(ground, men) is not { } who || _cells.Vacant(who) is not { } cell)
                return false;

            taking = squad.Taking = new WGTaking { Who = who, Cell = cell, Since = now };
            if (squad.Errand != null)
                Return(ground, squad, now);
            Rouse(ground, squad, men, now);
            Say(men[0], $"wg-cathedral-beadle-take-{_random.Next(TakeLines) + 1}");
        }

        squad.Troubled = now;
        var carried = CompOrNull<BeingCarriedComponent>(taking.Who)?.Carrier;
        if (TerminatingOrDeleted(taking.Who) || _mobs.IsDead(taking.Who) || _world.Belongs(taking.Who) || Transform(taking.Who).MapUid != ground.Owner || now - taking.Since > GivesUp
            || carried != null && carried != taking.By || carried == null && (!_cells.IsDown(taking.Who) || IsLed(taking.Who) || _procession.Spares(taking.Who))
            || !_chapels.Has(WGCathedralChapelKind.Cells))
        {
            Leave(squad);
            return false;
        }

        // First things first: whoever has them sets them down.
        if (men.Any(man => _senses.InContact(man)))
        {
            SetDown(taking);
            return false;
        }

        if (carried == null)
        {
            taking.By = null;
            Lift(ground, squad, taking, men, now);
            return true;
        }

        Bring(ground, layer, squad, taking, men, now);
        return true;
    }

    /// <summary>A visitor who lies near a squad, whom nobody has hold of or is taking already.</summary>
    private EntityUid? Fallen(Entity<WGTimetableComponent> ground, List<EntityUid> men)
    {
        var garrison = Comp<WGCathedralGarrisonComponent>(ground);
        var middle = Middle(men);
        foreach (var (_, mob) in _world.Visitors())
        {
            var xform = Transform(mob);
            if (xform.MapUid != ground.Owner || xform.GridUid != ground.Owner || !_cells.IsDown(mob) || _world.Belongs(mob) || (At(mob) - middle).Length() > TakesWithin
                || !HasComp<CarriableComponent>(mob) || HasComp<BeingCarriedComponent>(mob) || IsLed(mob) || _containers.IsEntityInContainer(mob) || _cells.Of(mob) != null
                || garrison.Squads.Any(squad => squad.Taking?.Who == mob) || _procession.Spares(mob)
                || !men.Any(man => _news.Sees(man, mob, TakesWithin + 4f)))
                continue;

            return mob;
        }

        return null;
    }

    /// <summary>Whether a friend has somebody by the hand, or pushes what they lie on.</summary>
    private bool IsLed(EntityUid mob)
    {
        return CompOrNull<PullableComponent>(mob)?.BeingPulled == true
            || CompOrNull<BuckleComponent>(mob)?.BuckledTo is { } on && CompOrNull<PullableComponent>(on)?.BeingPulled == true;
    }

    /// <summary>The nearest of them goes to whoever it is and lifts them.</summary>
    private void Lift(Entity<WGTimetableComponent> ground, WGBeadleSquad squad, WGTaking taking, List<EntityUid> men, TimeSpan now)
    {
        var at = At(taking.Who);
        var man = men.MinBy(one => (At(one) - at).LengthSquared());
        if ((At(man) - at).Length() <= Lifts)
        {
            taking.Chair ??= _chairs.Of(taking.Who);
            if (!_carrying.TryShoulder(man, taking.Who))
            {
                Leave(squad);
                return;
            }

            (taking.By, taking.Lifted, taking.Next) = (man, now, now);
            _popup.PopupEntity(Loc.GetString("wg-cathedral-beadle-lifts"), taking.Who, taking.Who, PopupType.LargeCaution);
            return;
        }

        if (now < taking.Next || !TryComp<WGSquadComponent>(squad.Order, out var order))
            return;

        taking.Next = now + TakeAgain;
        _squads.Command((squad.Order.Value, order), WGSquadOrder.Move, _squads.Footing(ground, at, Middle(men)), new List<EntityCoordinates>());
    }

    /// <summary>Walks a prisoner toward the Cells, and skips the rest of the way once nobody else can see them.</summary>
    private void Bring(Entity<WGTimetableComponent> ground, WGCathedralLayerComponent layer, WGBeadleSquad squad, WGTaking taking, List<EntityUid> men, TimeSpan now)
    {
        var by = taking.By!.Value;
        var here = At(by);
        var front = _transform.ToMapCoordinates(taking.Cell.Front).Position;
        var there = (front - here).Length() <= AtCell;
        if (!there && now - taking.Lifted >= WalksFor && !Watched(here, taking.Who))
        {
            there = !Watched(front, taking.Who);
            if (!there && (front - here).Length() > ComesFrom + 8f && Aside(ground, front, taking.Who) is { } spot)
            {
                foreach (var man in men)
                {
                    _transform.SetCoordinates(man, _squads.Footing(ground, spot));
                }

                (taking.Lifted, taking.Since, taking.Next) = (now, now, now);
            }
        }

        if (there)
        {
            _carrying.DropCarried(by, taking.Who);
            squad.Taking = null;
            _cells.Imprison(taking.Who, taking.Cell, true, taking.Chair);
            return;
        }

        if (now < taking.Next || !TryComp<WGSquadComponent>(squad.Order, out var order))
            return;

        taking.Next = now + TakeAgain;
        here = At(by);
        // A step back from it, or some of them are given a place in the door or behind it.
        var before = front + Vector2.Normalize(front - _transform.ToMapCoordinates(taking.Cell.DoorAt).Position);
        _squads.Command((squad.Order.Value, order), WGSquadOrder.Move, _squads.Footing(ground, _squads.Along(ground, here, before, EachLeg), here), new List<EntityCoordinates>());
    }

    /// <summary>Whether any visitor who is on their feet could see what happens at a place, besides one.</summary>
    private bool Watched(Vector2 at, EntityUid but)
    {
        return _world.Present().Any(visitor => visitor.Mob != but && _mobs.IsAlive(visitor.Mob) && !_cells.IsDown(visitor.Mob) && !HasComp<GhostComponent>(visitor.Mob)
            && Transform(visitor.Outside).MapUid == Transform(but).MapUid && !_eyes.IsUnseen(visitor.Outside, at - At(visitor.Outside)));
    }

    /// <summary>A clear spot out of sight of a place, for a squad to come from.</summary>
    private Vector2? Aside(EntityUid ground, Vector2 from, EntityUid who)
    {
        for (var n = 0; n < 36; n++)
        {
            var at = from + new Angle(n * MathF.PI / 6f).ToVec() * (ComesFrom + n / 12 * 3f);
            if (_squads.IsClear(ground, at) && !Watched(at, who))
                return at;
        }

        return null;
    }

    private void SetDown(WGTaking taking)
    {
        if (taking.By is { } by && CompOrNull<BeingCarriedComponent>(taking.Who)?.Carrier == by)
            _carrying.DropCarried(by, taking.Who);
        taking.By = null;
    }

    /// <summary>A squad gives up on whoever it was taking.</summary>
    private void Leave(WGBeadleSquad squad)
    {
        if (squad.Taking is not { } taking)
            return;

        squad.Taking = null;
        if (taking.Cell.For == taking.Who)
            taking.Cell.For = null;
        if (!TerminatingOrDeleted(taking.Who))
            SetDown(taking);
    }
}
