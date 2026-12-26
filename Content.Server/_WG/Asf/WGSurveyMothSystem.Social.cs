using System.Numerics;
using Content.Shared.Inventory;
using Content.Shared.Stealth.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Map;

namespace Content.Server._WG.Asf;

public sealed partial class WGSurveyMothSystem
{
    private TimeSpan NextTap() => _timing.CurTime + TimeSpan.FromSeconds(_random.Next(150, 301));

    private bool Hidden(EntityUid wearer)
    {
        return TryComp<StealthComponent>(wearer, out var stealth) && stealth.Enabled;
    }

    private void Idle(Entity<WGSurveyMothComponent> ent, EntityUid user, EntityUid grid)
    {
        var now = _timing.CurTime;
        if (Hidden(user))
            return;

        if (now >= ent.Comp.NextTap)
        {
            ent.Comp.NextTap = NextTap();
            Tell(user, "wg-pip-tap");
        }

        if (now < ent.Comp.NextGreeting)
            return;

        var here = Transform(user).Coordinates;
        foreach (var other in _lookup.GetEntitiesInRange<InventoryComponent>(here, 3f))
        {
            if (other.Owner == user || !_inventory.TryGetSlotEntity(other.Owner, "neck", out var item) ||
                item is not { } uid || !TryComp<WGSurveyMothComponent>(uid, out var mate) ||
                mate.Wearer != other.Owner || mate.Flight != null || mate.NextGreeting > now ||
                mate.ReadyAt > now || !Perched(uid, other.Owner, out var ship) || ship != grid ||
                Hidden(other.Owner))
                continue;

            var there = Transform(other.Owner).Coordinates;
            if (!_interaction.InRangeUnobstructed(user, there, 3f))
                continue;

            // Reserve both together. A third moth can't join midway through the greeting.
            var middle = (here.Position + there.Position) * 0.5f;
            var a = Depart(ent, user, grid, middle);
            var b = Depart((uid, mate), other.Owner, grid, middle);
            ent.Comp.NextTap = NextTap();
            mate.NextTap = NextTap();
            a.Partner = uid;
            b.Partner = ent.Owner;
            ent.Comp.NextGreeting = mate.NextGreeting = now + TimeSpan.FromSeconds(120);
            Tell(user, "wg-pip-hello");
            Tell(other.Owner, "wg-pip-hello");
            break;
        }
    }

    private static Vector2 GreetingOffset(EntityUid moth, EntityUid partner, float age)
    {
        var side = moth.CompareTo(partner) < 0 ? -1 : 1;
        var turn = MathF.Tau * Math.Min(age / 1.65f, 1);
        var reach = 0.26f + 0.16f * MathF.Sin(turn / 2);
        var offset = new Vector2(MathF.Cos(turn) * reach, MathF.Sin(turn) * 0.18f);
        return new Vector2(0, 0.21f) + side * offset;
    }

    private bool HasLight(EntityCoordinates target)
    {
        foreach (var light in _lookup.GetEntitiesInRange<PointLightComponent>(target, 0.6f))
        {
            var xform = Transform(light);
            if (light.Comp.Enabled && xform.ParentUid == target.EntityId &&
                Vector2.DistanceSquared(target.Position, xform.LocalPosition) < 0.36f)
                return true;
        }

        return false;
    }

    private static Vector2 Inspect(WGPipFlight flight, Vector2 aim, float age)
    {
        if (flight.Lamp && age < 1.2f)
        {
            var angle = age * MathF.Tau / 1.2f;
            return aim + new Vector2(0.4f * MathF.Sin(angle), 0.25f * (MathF.Cos(angle) - 1));
        }

        return aim + new Vector2(0.065f * MathF.Sin(5 * age), 0.04f * MathF.Sin(10 * age));
    }
}
