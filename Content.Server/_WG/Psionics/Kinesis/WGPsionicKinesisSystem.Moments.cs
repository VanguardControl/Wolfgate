using Content.Shared._WG.Psionics.Kinesis;
using Content.Shared.Hands.Components;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._WG.Psionics.Kinesis;

public sealed partial class WGPsionicKinesisSystem
{
    /// <summary>Shows a moment of a power on a body to everyone near it.</summary>
    public void Show(EntityUid on, WGPsionicKinesisMoment moment, Color colour, Angle way = default,
        HandLocation hand = HandLocation.Middle, int step = 0, bool quiet = false)
    {
        if (TerminatingOrDeleted(on))
            return;

        var ev = new WGPsionicKinesisMomentEvent(GetNetEntity(on), moment, colour)
        {
            Way = way,
            Hand = hand,
            Step = (byte) Math.Clamp(step, 0, byte.MaxValue),
            Quiet = quiet,
        };
        RaiseNetworkEvent(ev, Filter.Pvs(on, entityManager: EntityManager));
    }

    /// <summary>The way from one body to another, in world space.</summary>
    private Angle Way(EntityUid from, EntityUid to)
    {
        return Way(_transform.GetMapCoordinates(from), _transform.GetMapCoordinates(to));
    }

    private static Angle Way(MapCoordinates from, MapCoordinates to)
    {
        return new Angle(to.Position - from.Position);
    }

    /// <summary>Ends a Crush, however it ended.</summary>
    private void EndCrush(EntityUid target, WGPsionicCrushedComponent crush)
    {
        var colour = crush.Colour;
        RemComp<WGPsionicCrushedComponent>(target);
        Show(target, WGPsionicKinesisMoment.CrushEnd, colour);
    }
}
