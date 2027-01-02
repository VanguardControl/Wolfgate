using Content.Shared._WG.Gags;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Clothing;
using Content.Shared.Inventory;

namespace Content.Server._WG.Psionics.Clothing;

/// <summary>What Esper clothes do for the Esper in them: Focus comes back faster, and some take on their light.</summary>
public sealed partial class WGEsperClothingSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedWGGagsSystem _gags = default!;

    /// <summary>How much faster Focus comes back in the suit they wear; 1 without one.</summary>
    public float FocusFactor(EntityUid psion)
    {
        var bonus = 0f;
        var slots = _inventory.GetSlotEnumerator(psion, SlotFlags.INNERCLOTHING);
        while (slots.NextItem(out var item))
        {
            if (TryComp<WGEsperWetsuitComponent>(item, out var suit))
                bonus = Math.Max(bonus, suit.FocusBonus);
        }

        return 1f + bonus;
    }

    /// <summary>Recolours worn pieces that follow their Esper. Never for a latent, whom trying one on would give away.</summary>
    public void FollowLight(Entity<WGPsionComponent> ent)
    {
        if (ent.Comp.Rank < 1)
            return;

        var light = ent.Comp.Colour.WithAlpha(1f);
        var slots = _inventory.GetSlotEnumerator(ent.Owner, SlotFlags.INNERCLOTHING | SlotFlags.GLOVES | SlotFlags.FEET);
        while (slots.NextItem(out var item))
        {
            if (HasComp<WGTakesEsperLightComponent>(item)
                && TryComp<WGGagsComponent>(item, out var gags)
                && gags.Colors.Count > 0
                && gags.Colors[0] != light)
                _gags.SetColors((item, gags), new List<Color> { light });
        }
    }
}
