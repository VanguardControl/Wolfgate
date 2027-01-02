using Content.Server._WG.Cathedral.World;
using Content.Shared._WG.Cathedral.World;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cathedral.Rooms;

/// <summary>A rack in the Vestry, with a robe and a hood on it.</summary>
[RegisterComponent]
public sealed partial class WGRobeRackComponent : Component
{
    [DataField(required: true)]
    public List<EntProtoId> Holds = new();

    /// <summary>What was hung on it last, and may still hang there.</summary>
    [ViewVariables]
    public readonly List<EntityUid> Hung = new();
}

/// <summary>Keeps the Vestry's racks filled: as the church is built, and again whenever the world goes under.</summary>
public sealed partial class WGCathedralVestrySystem : EntitySystem
{
    /// <summary>Tiles from its rack within which a robe still hangs there.</summary>
    private const float Hangs = 0.8f;

    [Dependency] private SharedTransformSystem _transform = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGRobeRackComponent, MapInitEvent>((uid, rack, _) => Fill((uid, rack)));
        SubscribeLocalEvent<WGCathedralPhaseEvent>(OnPhase);
    }

    private void OnPhase(ref WGCathedralPhaseEvent args)
    {
        if (args.World.Comp.Phase != WGCathedralPhase.Under)
            return;

        var racks = EntityQueryEnumerator<WGRobeRackComponent>();
        while (racks.MoveNext(out var uid, out var rack))
        {
            Fill((uid, rack));
        }
    }

    /// <summary>Hangs up whatever has been taken.</summary>
    public void Fill(Entity<WGRobeRackComponent> rack)
    {
        var at = Transform(rack).Coordinates;
        for (var i = 0; i < rack.Comp.Holds.Count; i++)
        {
            if (i < rack.Comp.Hung.Count && !TerminatingOrDeleted(rack.Comp.Hung[i])
                && Transform(rack.Comp.Hung[i]).Coordinates.TryDistance(EntityManager, _transform, at, out var distance) && distance < Hangs)
                continue;

            var hung = SpawnAtPosition(rack.Comp.Holds[i], at);
            if (i < rack.Comp.Hung.Count)
                rack.Comp.Hung[i] = hung;
            else
                rack.Comp.Hung.Add(hung);
        }
    }
}
