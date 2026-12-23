using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Robust.Shared.Timing;

namespace Content.Shared._WG.RaceShadekin.ShadeHood;

/// <summary>Makes pulling up a shade hood take its time.</summary>
public sealed partial class WGShadeHoodSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private ToggleableClothingSystem _toggles = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShadeCloakComponent, ToggleClothingAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGShadeCloakComponent, ToggleClothingDoAfterEvent>(OnWaited, before: new[] { typeof(ToggleableClothingSystem) });
        SubscribeLocalEvent<WGShadeHoodComponent, GotUnequippedEvent>(OnLowered);
    }

    private void OnAttempt(Entity<WGShadeCloakComponent> ent, ref ToggleClothingAttemptEvent args)
    {
        // One wait is good for one toggle, whichever way that goes.
        var ready = ent.Comp.Ready;
        ent.Comp.Ready = false;
        if (args.Cancelled || ready || !IsDown(ent))
            return;

        args.Cancel();
        if (args.User != Transform(ent).ParentUid || !IsWorn(ent))
            return;

        // The end of the wait is the event that toggles it for someone else's hands too.
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.RaiseTime, new ToggleClothingDoAfterEvent(), ent, args.User)
        {
            BreakOnDamage = true,
            NeedHand = true,
            BreakOnHandChange = false,
            BreakOnDropItem = false,
        });
    }

    private void OnWaited(Entity<WGShadeCloakComponent> ent, ref ToggleClothingDoAfterEvent args)
    {
        ent.Comp.Ready = !args.Cancelled && IsWorn(ent) && IsDown(ent) && args.DoAfter.StartTime >= ent.Comp.LoweredAt;
    }

    private void OnLowered(Entity<WGShadeHoodComponent> ent, ref GotUnequippedEvent args)
    {
        if (TryComp<AttachedClothingComponent>(ent, out var attached) && TryComp<WGShadeCloakComponent>(attached.AttachedUid, out var cloak))
            cloak.LoweredAt = _timing.CurTime;
    }

    private bool IsDown(EntityUid cloak)
    {
        return _toggles.GetAttachedToggleStatus(cloak) == ToggleableClothingAttachedStatus.NoneToggled;
    }

    private bool IsWorn(EntityUid cloak)
    {
        return _inventory.InSlotWithFlags(cloak, SlotFlags.NECK);
    }
}
