using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Popups;
using Content.Shared._WG.Asf;
using Content.Shared.Actions;
using Content.Shared.Atmos;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Asf;

/// <summary>Runs grid-relative survey flights and delivers a sample only on landing.</summary>
public sealed partial class WGSurveyMothSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const float Range = 5f;
    private TimeSpan _nextStep;
    private TimeSpan _nextIdle;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSurveyMothComponent, GetItemActionsEvent>(OnActions);
        SubscribeLocalEvent<WGSurveyMothComponent, GotEquippedEvent>(OnEquip);
        SubscribeLocalEvent<WGSurveyMothComponent, GotUnequippedEvent>(OnRemove);
        SubscribeLocalEvent<WGSurveyMothComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGSurveyMothComponent, WGPipSurveyEvent>(OnSurvey);
    }

    private void OnActions(Entity<WGSurveyMothComponent> ent, ref GetItemActionsEvent args)
    {
        if (args.SlotFlags == SlotFlags.NECK)
            args.AddAction(ref ent.Comp.Action, ent.Comp.SurveyAction);
    }

    private void OnEquip(Entity<WGSurveyMothComponent> ent, ref GotEquippedEvent args)
    {
        if (args.Slot != "neck")
            return;

        ent.Comp.Wearer = args.Equipee;
        ent.Comp.NextTap = NextTap();
        var first = _timing.CurTime + TimeSpan.FromSeconds(8);
        if (ent.Comp.NextGreeting < first)
            ent.Comp.NextGreeting = first;
    }

    private void OnRemove(Entity<WGSurveyMothComponent> ent, ref GotUnequippedEvent args)
    {
        if (args.Equipee != ent.Comp.Wearer)
            return;

        Finish(ent);
        ent.Comp.Wearer = null;
    }

    private void OnShutdown(Entity<WGSurveyMothComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Flight is { } flight)
            QueueDel(flight.Sprite);
    }

    private bool Perched(EntityUid moth, EntityUid user, out EntityUid grid)
    {
        grid = default;
        if (TerminatingOrDeleted(user) || !_mobs.IsAlive(user) ||
            !_inventory.TryGetSlotEntity(user, "neck", out var item) || item != moth)
            return false;

        var xform = Transform(user);
        if (xform.GridUid is not { } ship || xform.ParentUid != ship || TerminatingOrDeleted(ship))
            return false;

        grid = ship;
        return true;
    }

    private void OnSurvey(Entity<WGSurveyMothComponent> ent, ref WGPipSurveyEvent args)
    {
        var user = args.Performer;
        if (args.Handled || ent.Comp.Wearer != user || !Perched(ent, user, out var grid))
            return;

        args.Handled = true;
        if (ent.Comp.Flight is { Partner: null } flight)
        {
            if (!flight.Returning && !TerminatingOrDeleted(flight.Sprite))
                Return(flight);
            return;
        }

        if (_timing.CurTime < ent.Comp.ReadyAt)
        {
            Tell(user, "wg-pip-rest");
            return;
        }

        if (!args.Target.IsValid(EntityManager) || _transform.GetGrid(args.Target) != grid ||
            !TryComp<MapGridComponent>(grid, out var map))
        {
            Tell(user, "wg-pip-blocked");
            return;
        }

        var tile = _map.TileIndicesFor(grid, map, args.Target);
        var centre = _map.GridTileToLocal(grid, map, tile);
        if (_map.GetTileRef(grid, map, tile).Tile.IsEmpty || !Clear(user, centre))
        {
            Tell(user, "wg-pip-blocked");
            return;
        }

        // A direct order can interrupt a social visit. Reuse the existing visual.
        var trip = Depart(ent, user, grid, centre.Position);
        trip.Lamp = HasLight(centre);
    }

    private bool Clear(EntityUid user, EntityCoordinates target)
    {
        return _interaction.InRangeUnobstructed(user, target, Range);
    }

    private void Tell(EntityUid wearer, string key)
    {
        _popup.PopupEntity(Loc.GetString(key), wearer, wearer);
    }

    private Vector2 Shoulder(EntityUid wearer)
    {
        var xform = Transform(wearer);
        var x = xform.LocalRotation.GetCardinalDir() switch
        {
            Direction.South => 8,
            Direction.North => -7,
            Direction.East => 3,
            _ => 1,
        };
        return xform.LocalPosition + new Vector2(x, 7) / 32f;
    }

    private WGPipFlight Depart(Entity<WGSurveyMothComponent> ent, EntityUid user, EntityUid grid, Vector2 target)
    {
        var start = Shoulder(user);
        var sprite = ent.Comp.Flight?.Sprite;
        if (sprite == null || TerminatingOrDeleted(sprite.Value))
            sprite = SpawnAttachedTo(ent.Comp.FlightSprite, new EntityCoordinates(grid, start));
        else
            start = Transform(sprite.Value).LocalPosition;

        var flight = new WGPipFlight
        {
            Sprite = sprite.Value,
            Grid = grid,
            Start = start,
            Target = target,
            Since = _timing.CurTime,
            HadPilot = HasComp<ActorComponent>(user),
        };
        ent.Comp.Flight = flight;
        _clothing.SetEquippedPrefix(ent, "away");
        _actions.SetToggled(ent.Comp.Action, true);
        Animate(flight, WGPipPhase.Lift);
        return flight;
    }

    private void Animate(WGPipFlight flight, WGPipPhase phase)
    {
        flight.Phase = phase;
        flight.Since = _timing.CurTime;
        _appearance.SetData(flight.Sprite, WGPipVisuals.Phase, phase);
    }

    private void Return(WGPipFlight flight)
    {
        flight.Start = Transform(flight.Sprite).LocalPosition;
        flight.Returning = true;
        Animate(flight, flight.Reading == null ? WGPipPhase.Fly : WGPipPhase.Return);
    }

    private void Finish(Entity<WGSurveyMothComponent> ent, bool landed = false)
    {
        if (ent.Comp.Flight is not { } flight)
            return;

        ent.Comp.Flight = null;
        QueueDel(flight.Sprite);
        _clothing.SetEquippedPrefix(ent, null);
        _actions.SetToggled(ent.Comp.Action, false);
        if (flight.Partner != null)
            return;

        ent.Comp.ReadyAt = _timing.CurTime + TimeSpan.FromSeconds(2);
        _actions.SetCooldown(ent.Comp.Action, ent.Comp.ReadyAt - _timing.CurTime);
        if (landed && ent.Comp.Wearer is { } user)
            _popup.PopupEntity(flight.Reading ?? Loc.GetString("wg-pip-back"), user, user);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextStep)
            return;

        _nextStep = now + TimeSpan.FromMilliseconds(50);
        var idle = now >= _nextIdle;
        if (idle)
            _nextIdle = now + TimeSpan.FromSeconds(1);

        var query = EntityQueryEnumerator<WGSurveyMothComponent>();
        while (query.MoveNext(out var uid, out var moth))
        {
            if (moth.Wearer is not { } wearer)
                continue;

            if (moth.Flight is { } flight)
                Step((uid, moth), wearer, flight);
            else if (idle && now >= moth.ReadyAt && Perched(uid, wearer, out var grid))
                Idle((uid, moth), wearer, grid);
        }
    }

    private void Step(Entity<WGSurveyMothComponent> ent, EntityUid user, WGPipFlight f)
    {
        if (!Perched(ent, user, out var grid) || grid != f.Grid ||
            f.HadPilot && !HasComp<ActorComponent>(user) ||
            TerminatingOrDeleted(f.Sprite) || Transform(f.Sprite).ParentUid != grid)
        {
            Finish(ent);
            return;
        }

        if (!f.Returning && f.Partner is { } other &&
            (!TryComp<WGSurveyMothComponent>(other, out var mate) || mate.Flight?.Partner != ent.Owner))
            Return(f);

        if (!f.Returning && !Clear(user, new EntityCoordinates(grid, f.Target)))
        {
            Finish(ent);
            return;
        }

        var age = (float) (_timing.CurTime - f.Since).TotalSeconds;
        var shoulder = Shoulder(user);
        var pos = Transform(f.Sprite).LocalPosition;
        var aim = f.Partner is { } partner
            ? f.Target + GreetingOffset(ent, partner, 0f)
            : f.Target + new Vector2(0, 0.34f);
        switch (f.Phase)
        {
            case WGPipPhase.Lift:
                pos = f.Start + new Vector2(0, 0.14f * Math.Min(1, age / 0.3f));
                if (age >= 0.3f)
                {
                    f.Start = pos;
                    Animate(f, WGPipPhase.Fly);
                }
                break;
            case WGPipPhase.Fly:
            case WGPipPhase.Return:
                var end = f.Returning ? shoulder + new Vector2(0, 0.18f) : aim;
                var duration = f.Returning ? 1.25f : 0.6f + Vector2.Distance(f.Start, end) * 0.17f;
                var t = Math.Clamp(age / duration, 0, 1);
                pos = Vector2.Lerp(f.Start, end, t * t * (3 - 2 * t));
                // Keep the arc inside a one-tile passage, including the take-off offset.
                pos.Y += 0.045f * MathF.Sin(MathF.PI * t);
                if (t >= 1)
                {
                    if (f.Returning)
                        Animate(f, WGPipPhase.Land);
                    else if (f.Partner != null)
                        Animate(f, WGPipPhase.Greet);
                    else
                    {
                        Animate(f, WGPipPhase.Survey);
                        if (f.Lamp)
                            Tell(user, "wg-pip-lamp");
                    }
                }
                break;
            case WGPipPhase.Greet:
                pos = f.Target + GreetingOffset(ent, f.Partner!.Value, age);
                if (age >= 2f)
                    Return(f);
                break;
            case WGPipPhase.Survey:
                pos = Inspect(f, aim, age);
                if (age >= (f.Lamp ? 2.6f : 1.4f))
                {
                    f.Reading = Sample(f);
                    Return(f);
                }
                break;
            case WGPipPhase.Land:
                pos = shoulder + new Vector2(0, 0.18f * Math.Max(0, 1 - age / 0.3f));
                if (age >= 0.3f)
                {
                    Finish(ent, true);
                    return;
                }
                break;
        }

        // A closing door or a wearer leaving range cancels the trip and discards the sample.
        var here = new EntityCoordinates(grid, pos);
        if (!_interaction.InRangeUnobstructed(user, here, Range + 0.8f))
        {
            Finish(ent);
            return;
        }

        var delta = pos - Transform(f.Sprite).LocalPosition;
        if (delta.LengthSquared() > 0.0001f && f.Phase is WGPipPhase.Fly or WGPipPhase.Return)
            _transform.SetLocalRotation(f.Sprite, delta.ToWorldAngle());
        _transform.SetLocalPosition(f.Sprite, pos);
    }

    private string Sample(WGPipFlight f)
    {
        var map = Comp<MapGridComponent>(f.Grid);
        var tile = _map.TileIndicesFor(f.Grid, map, new EntityCoordinates(f.Grid, f.Target));
        if (_map.GetTileRef(f.Grid, map, tile).Tile.IsEmpty)
            return Loc.GetString("wg-pip-no-reading");

        var mix = _atmos.GetTileMixture(f.Grid, Transform(f.Grid).MapUid, tile);
        if (mix == null)
            return Loc.GetString("wg-pip-no-reading");
        if (mix.TotalMoles <= 0)
            return Loc.GetString("wg-pip-vacuum");

        return Loc.GetString("wg-pip-reading", ("pressure", MathF.Round(mix.Pressure, 1)),
            ("temperature", MathF.Round(mix.Temperature - Atmospherics.T0C, 1)));
    }
}
