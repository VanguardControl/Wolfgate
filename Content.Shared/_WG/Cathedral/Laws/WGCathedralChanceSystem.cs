using Content.Shared._WG.Cathedral.Land;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Shared._WG.Cathedral.Laws;

/// <summary>Raised broadcast as a die is thrown. Whoever knows how it will fall sets <see cref="Side"/>.</summary>
[ByRefEvent]
public record struct WGDiceThrownEvent(EntityUid Die, int Sides)
{
    /// <summary>The side it falls on, from 1; null to leave it to chance.</summary>
    public int? Side;
}

/// <summary>Raised broadcast as something throws somebody to a place at random. Whoever knows where they will land sets <see cref="To"/>.</summary>
[ByRefEvent]
public record struct WGThrownAtRandomEvent(EntityUid Who)
{
    public EntityCoordinates? To;
}

/// <summary>Raised broadcast as a pack of cards has been shuffled.</summary>
[ByRefEvent]
public readonly record struct WGCardsShuffledEvent(EntityUid Pack, List<EntityUid> Cards);

/// <summary>Raised broadcast before chance is taken away from something on the Shard. Whoever sets <see cref="Free"/> leaves it to fall as it likes.</summary>
[ByRefEvent]
public record struct WGLeftToChanceEvent(EntityUid Thing)
{
    public bool Free;
}

/// <summary>Nothing is left to chance on the Shard: a die doesn't fall there, it counts, one more for each breath.</summary>
public sealed partial class WGCathedralChanceSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDiceThrownEvent>(OnThrown);
        SubscribeLocalEvent<WGCardsShuffledEvent>(OnShuffled);
    }

    private void OnThrown(ref WGDiceThrownEvent args)
    {
        if (args.Sides > 0 && Agrees(args.Die))
            args.Side = Side(args.Sides, _timing.CurTime);
    }

    /// <summary>However it is shuffled, a pack is in the order it was made in.</summary>
    private void OnShuffled(ref WGCardsShuffledEvent args)
    {
        if (Agrees(args.Pack))
            args.Cards.Sort((one, other) => GetNetEntity(one).Id.CompareTo(GetNetEntity(other).Id));
    }

    /// <summary>Whether there is no chance where something is. Down in the crypts, in the Sultan's hymn, and once nobody keeps the place, things fall as they like.</summary>
    private bool Agrees(EntityUid thing)
    {
        if (!TryComp<WGCathedralLayerComponent>(Transform(thing).MapUid, out var layer) || layer is not { Under: false, Still: false })
            return false;

        var left = new WGLeftToChanceEvent(thing);
        RaiseLocalEvent(ref left);
        return !left.Free;
    }

    /// <summary>What every die of so many sides shows. One of six shows the road that the hand is on its way to.</summary>
    public static int Side(int sides, TimeSpan now) => (int) (WGCathedralBreath.Count(now) % sides) + 1;
}
