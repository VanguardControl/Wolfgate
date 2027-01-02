using System.Numerics;
using Content.Server._WG.Cathedral.Laws;
using Content.Server._WG.Lattice;
using Content.Server._WG.NpcSquads;
using Content.Shared._WG.Cathedral.Sight;
using Content.Shared._WG.Lattice;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;

namespace Content.Server._WG.Cathedral.Sight;

/// <summary>Lets those through the doors in the Shard's walls who can see them, with what they ride and whoever they are pulling.</summary>
public sealed partial class WGSungDoorSystem : EntitySystem
{
    private static readonly SoundSpecifier Through = new SoundPathSpecifier("/Audio/_WG/Fragments/seeing.ogg", AudioParams.Default.WithVolume(-14f).WithPitchScale(1.5f));

    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;
    [Dependency] private WGDriftMindSystem _drift = default!;
    [Dependency] private WGNoEdgeSystem _edge = default!;
    [Dependency] private WGSquadSystem _squads = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSungDoorComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<WGSungDoorComponent, InteractHandEvent>(OnHand);
        SubscribeLocalEvent<WGSungDoorComponent, WGSungDoorDoAfterEvent>(OnThrough);
    }

    /// <summary>Whether somebody sees a door where there is wall.</summary>
    public bool Sees(EntityUid mob) => _sight.Of(mob) >= WGCathedralSight.Doors;

    private void OnActivate(Entity<WGSungDoorComponent> ent, ref ActivateInWorldEvent args)
    {
        if (!args.Handled)
            args.Handled = Use(ent, args.User);
    }

    private void OnHand(Entity<WGSungDoorComponent> ent, ref InteractHandEvent args)
    {
        if (!args.Handled)
            args.Handled = Use(ent, args.User);
    }

    private bool Use(Entity<WGSungDoorComponent> ent, EntityUid user)
    {
        return Sees(user) && _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.Takes, new WGSungDoorDoAfterEvent(), ent, ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        });
    }

    private void OnThrough(Entity<WGSungDoorComponent> ent, ref WGSungDoorDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !Sees(args.User) || Transform(ent).MapUid is not { } map)
            return;

        var door = _transform.GetWorldPosition(ent);
        var way = door - _transform.GetWorldPosition(args.User);
        way = MathF.Abs(way.X) > MathF.Abs(way.Y) ? new Vector2(MathF.Sign(way.X), 0f) : new Vector2(0f, MathF.Sign(way.Y));
        if (!_squads.IsClear(map, door + way))
            return;

        args.Handled = true;
        var beyond = _squads.Footing(map, door + way);
        var pulled = CompOrNull<PullerComponent>(args.User)?.Pulling;
        Put(args.User);
        if (pulled is { } other && TryComp<PullableComponent>(other, out var pullable))
        {
            _pulling.TryStopPull(other, pullable);
            Put(other);
            _pulling.TryStartPull(args.User, other);
        }

        _drift.Add(args.User, WGCathedralSight.DoorCosts, WGDriftFlavour.Unmooring);
        _audio.PlayGlobal(Through, args.User);
        return;

        // Nobody is left on the floor without their wheelchair.
        void Put(EntityUid one) => _transform.SetCoordinates(_edge.TryGetOutermost(one, map, out var whole) ? whole : one, beyond);
    }
}
