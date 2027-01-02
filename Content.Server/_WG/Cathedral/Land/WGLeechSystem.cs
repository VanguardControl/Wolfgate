using System.Numerics;
using Content.Server._WG.Cathedral.World;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cathedral.Land;

/// <summary>A leech, which drinks from whoever it sits on until it is full.</summary>
[RegisterComponent, Access(typeof(WGLeechSystem))]
public sealed partial class WGLeechComponent : Component
{
    /// <summary>Units of blood it drinks at a time, and those it holds.</summary>
    [DataField]
    public float Drinks = 1f, Holds = 12f;

    /// <summary>Units it has had.</summary>
    [DataField]
    public float Drunk;
}

/// <summary>The leeches in the marsh. They sit on whoever wades there, until they have had enough or are pulled off.</summary>
public sealed partial class WGLeechSystem : EntitySystem
{
    /// <summary>The most that sit on somebody at once.</summary>
    public const int Most = 3;

    /// <summary>How likely somebody who wades gets one at a look, and tiles from their middle that it sits at most.</summary>
    private const float Chance = 0.15f, Reach = 0.15f;

    private const string SuitSlot = "outerClothing";

    private static readonly EntProtoId Leech = "WGCathedralLeech";
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(5);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedProjectileSystem _projectiles = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralWorldSystem _world = default!;

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLeechComponent, InteractHandEvent>(OnHand, before: new[] { typeof(SharedItemSystem) });
    }

    /// <summary>A click pulls it off, as using it does.</summary>
    private void OnHand(Entity<WGLeechComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || CompOrNull<EmbeddableProjectileComponent>(ent) is not { EmbeddedIntoUid: not null, RemovalTime: { } takes })
            return;

        args.Handled = true;
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, takes, new SharedProjectileSystem.RemoveEmbeddedProjectileEvent(), ent, target: ent));
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = WGCathedralTurns.Next(now, Every);
        var leeches = EntityQueryEnumerator<WGLeechComponent, EmbeddableProjectileComponent>();
        while (leeches.MoveNext(out var uid, out var leech, out var sits))
        {
            if (sits.EmbeddedIntoUid is { } host)
                Drink((uid, leech), sits, host);
        }

        foreach (var (_, mob) in _world.Visitors())
        {
            if (Wades(mob) && _random.Prob(Chance))
                Take(mob);
        }
    }

    /// <summary>Whether somebody stands in the marsh's water in nothing that would keep a leech off them.</summary>
    public bool Wades(EntityUid mob)
    {
        return IsInWater(mob) && HasComp<BloodstreamComponent>(mob) && HasComp<RespiratorComponent>(mob) && !_mobs.IsDead(mob)
               && !(_inventory.TryGetSlotEntity(mob, SuitSlot, out var suit) && HasComp<PressureProtectionComponent>(suit));
    }

    /// <summary>Puts a leech on somebody, unless there are enough on them.</summary>
    public bool Take(EntityUid mob)
    {
        var there = 0;
        if (TryComp<EmbeddedContainerComponent>(mob, out var sits))
        {
            foreach (var thing in sits.EmbeddedObjects)
            {
                if (HasComp<WGLeechComponent>(thing))
                    there++;
            }
        }

        if (there >= Most)
            return false;

        var leech = SpawnAtPosition(Leech, Transform(mob).Coordinates);
        var hit = new ProjectileHitEvent(new DamageSpecifier(), mob);
        RaiseLocalEvent(leech, ref hit);
        _transform.SetLocalPosition(leech, _random.NextVector2(Reach));
        _popup.PopupEntity(Loc.GetString("wg-cathedral-leech-bites"), mob, mob, PopupType.SmallCaution);
        return true;
    }

    /// <summary>It lets go once it is full, or there is nothing more to be had.</summary>
    private void Drink(Entity<WGLeechComponent> ent, EmbeddableProjectileComponent sits, EntityUid host)
    {
        var had = 0f;
        if (!_mobs.IsDead(host) && TryComp<BloodstreamComponent>(host, out var blood)
            && _solutions.TryGetSolution(host, blood.BloodSolutionName, out var solution, out _))
            had = _solutions.SplitSolution(solution.Value, ent.Comp.Drinks).Volume.Float();

        ent.Comp.Drunk += had;
        if (had > 0f && ent.Comp.Drunk < ent.Comp.Holds)
            return;

        _projectiles.EmbedDetach(ent, sits);
        if (had > 0f)
            _popup.PopupEntity(Loc.GetString("wg-cathedral-leech-full"), host, host);
        // Over the water it is gone at once. Anywhere else it lies there.
        if (IsInWater(host))
            QueueDel(ent);
    }

    private bool IsInWater(EntityUid mob)
    {
        var xform = Transform(mob);
        return xform.MapUid is { } map && xform.ParentUid == map && CompOrNull<WGCathedralLandComponent>(map) is { Plan: { } plan } land
               && plan.Cells.GetValueOrDefault(_transform.GetWorldPosition(xform).Floored() - land.Origin) == WGCathedralCell.Marsh;
    }
}
