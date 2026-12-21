using Content.Shared._WG.Gags;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;

namespace Content.Server._WG.CompositeSoftSuit;

/// <summary>Copies the suit's chosen colours to its attached helmet.</summary>
public sealed class WGCompositeSoftSuitSystem : EntitySystem
{
    [Dependency] private SharedWGGagsSystem _gags = default!;
    [Dependency] private ToggleableClothingSystem _toggleable = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCompositeSoftSuitComponent, MapInitEvent>(OnMapInit, after: [typeof(ToggleableClothingSystem)]);
        SubscribeLocalEvent<WGCompositeSoftSuitComponent, WGGagsColorsChangedEvent>(OnColorsChanged);
    }

    private void OnMapInit(Entity<WGCompositeSoftSuitComponent> ent, ref MapInitEvent args)
    {
        SyncColors(ent.Owner);
    }

    private void OnColorsChanged(Entity<WGCompositeSoftSuitComponent> ent, ref WGGagsColorsChangedEvent args)
    {
        SyncColors(ent.Owner);
    }

    private void SyncColors(EntityUid suit)
    {
        if (!TryComp<WGGagsComponent>(suit, out var colors) ||
            !TryComp<ToggleableClothingComponent>(suit, out var toggleable) ||
            _toggleable.GetAttachedClothingsList(suit, toggleable) is not { } attached)
            return;

        foreach (var piece in attached)
        {
            if (HasComp<WGGagsComponent>(piece))
                _gags.SetColors(piece, colors.Colors);
        }
    }
}
