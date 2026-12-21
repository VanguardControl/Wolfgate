using System.Numerics;
using Content.Shared.Camera;
using Content.Shared.Hands;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Wieldable;

namespace Content.Server._WG.Binoculars;

/// <summary>Applies binocular zoom while the item is wielded.</summary>
public sealed class WGBinocularZoomSystem : EntitySystem
{
    [Dependency] private SharedContentEyeSystem _eye = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBinocularZoomComponent, ItemWieldedEvent>(OnWielded);
        SubscribeLocalEvent<WGBinocularZoomComponent, ItemUnwieldedEvent>(OnUnwielded);
        SubscribeLocalEvent<WGBinocularZoomComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGBinocularZoomComponent, HeldRelayedEvent<GetEyePvsScaleRelayedEvent>>(OnPvsScale);
    }

    private void OnWielded(Entity<WGBinocularZoomComponent> ent, ref ItemWieldedEvent args)
    {
        if (!TryComp<ContentEyeComponent>(args.User, out var eye))
            return;

        ent.Comp.User = args.User;
        ent.Comp.PreviousMaxZoom = eye.MaxZoom;
        ent.Comp.PreviousZoom = eye.TargetZoom;
        ent.Comp.AppliedMaxZoom = Vector2.Max(eye.MaxZoom, ent.Comp.Zoom);
        _eye.SetMaxZoom(args.User, ent.Comp.AppliedMaxZoom, eye);
        _eye.SetZoom(args.User, Vector2.Max(eye.TargetZoom, ent.Comp.Zoom), eye: eye);
        _eye.UpdatePvsScale(args.User);
    }

    private void OnUnwielded(Entity<WGBinocularZoomComponent> ent, ref ItemUnwieldedEvent args)
    {
        Release(ent);
    }

    private void OnShutdown(Entity<WGBinocularZoomComponent> ent, ref ComponentShutdown args)
    {
        Release(ent);
    }

    private void Release(Entity<WGBinocularZoomComponent> ent)
    {
        if (ent.Comp.User is not { } user)
            return;

        ent.Comp.User = null;
        if (TerminatingOrDeleted(user))
            return;

        if (TryComp<ContentEyeComponent>(user, out var eye) && eye.MaxZoom == ent.Comp.AppliedMaxZoom)
        {
            _eye.SetMaxZoom(user, ent.Comp.PreviousMaxZoom, eye);
            _eye.SetZoom(user, ent.Comp.PreviousZoom, eye: eye);
        }

        _eye.UpdatePvsScale(user);
    }

    private void OnPvsScale(Entity<WGBinocularZoomComponent> ent, ref HeldRelayedEvent<GetEyePvsScaleRelayedEvent> args)
    {
        if (ent.Comp.User == null)
            return;

        const float overhead = 0.2f;
        var zoom = Math.Max(ent.Comp.Zoom.X, ent.Comp.Zoom.Y);
        args.Args.Scale += Math.Max(0f, (zoom + overhead) / (1f + overhead) - 1f);
    }
}
