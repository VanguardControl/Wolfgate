using Content.Shared.Clothing.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Inventory;

namespace Content.Shared._WG.RaceShadekin.ShadeHood;

/// <summary>Makes pulling up a shade hood take its time.</summary>
public sealed partial class WGShadeHoodSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private ToggleableClothingSystem _toggles = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShadeCloakComponent, ToggleClothingAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<WGShadeCloakComponent, ToggleClothingDoAfterEvent>(OnWaited, before: new[] { typeof(ToggleableClothingSystem) });
    }

    private void OnAttempt(Entity<WGShadeCloakComponent> ent, ref ToggleClothingAttemptEvent args)
    {
        if (args.Cancelled || _toggles.GetAttachedToggleStatus(ent) != ToggleableClothingAttachedStatus.NoneToggled)
            return;

        if (ent.Comp.Ready)
        {
            ent.Comp.Ready = false;
            return;
        }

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
        ent.Comp.Ready = !args.Cancelled && IsWorn(ent);
    }

    private bool IsWorn(EntityUid cloak)
    {
        return _inventory.InSlotWithFlags(cloak, SlotFlags.NECK);
    }
}
