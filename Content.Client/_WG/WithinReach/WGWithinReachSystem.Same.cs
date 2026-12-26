using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Client.GameObjects;

namespace Content.Client._WG.WithinReach;

// Tells things apart by what anybody sees or reads on examining them. This client knows more, such as what is in a closed bag
// or that a pen is a bomb, and two rows where the game shows two like things would give that away.
public sealed partial class WGWithinReachSystem
{
    private WGReachKey KeyOf(EntityUid uid)
    {
        var meta = MetaData(uid);
        var name = meta.EntityName;
        if (TryComp<StackComponent>(uid, out var stack) && stack.Count > 1)
            name = Loc.GetString("wg-within-reach-stack", ("name", name), ("count", stack.Count));

        return new WGReachKey(name, meta.EntityDescription, LooksOf(uid));
    }

    /// <summary>
    /// A number for how an item looks: its sprite, which shows fill levels, charge, damage and whether it is open or on,
    /// the shots that examining a gun or magazine counts, and what is in it if the player has it open.
    /// </summary>
    private ulong LooksOf(EntityUid uid)
    {
        ulong looks = 17;
        if (TryComp<SpriteComponent>(uid, out var sprite))
            looks = Mix(looks, 1, SpriteOf(sprite));

        if (ShowsShots(uid))
        {
            var shots = new GetAmmoCountEvent();
            RaiseLocalEvent(uid, ref shots);
            looks = Mix(looks, 2, shots.Count);
        }

        if (!TryComp<StorageComponent>(uid, out var storage) || _player.LocalEntity is not { } player ||
            !Ui.IsUiOpen(uid, StorageComponent.StorageUiKey.Key, player))
            return looks;

        // Added up, as the order in a bag says nothing.
        ulong inside = 0;
        foreach (var item in storage.Container.ContainedEntities)
        {
            inside += Mix(17, 3, Name(item).GetHashCode());
        }

        return Mix(looks, 4, inside);
    }

    /// <summary>Whether examining something says how many shots it has.</summary>
    private bool ShowsShots(EntityUid uid)
    {
        return HasComp<BallisticAmmoProviderComponent>(uid) || HasComp<MagazineAmmoProviderComponent>(uid) ||
               HasComp<ChamberMagazineAmmoProviderComponent>(uid) || HasComp<HitscanBatteryAmmoProviderComponent>(uid) ||
               HasComp<ProjectileBatteryAmmoProviderComponent>(uid);
    }

    /// <summary>The layers that are drawn, in order.</summary>
    private static ulong SpriteOf(SpriteComponent sprite)
    {
        var looks = Mix(17, 5, Shade(sprite.Color));
        foreach (var layer in sprite.AllLayers)
        {
            if (!layer.Visible)
                continue;

            looks = Mix(looks, 6, layer.ActualRsi?.Path.GetHashCode() ?? 0);
            looks = Mix(looks, 7, layer.RsiState.GetHashCode());
            looks = Mix(looks, 8, Shade(layer.Color));
        }

        return looks;
    }

    /// <summary>A color in coarse steps. A drop of something else in a drink changes it by less than an eye sees.</summary>
    private static int Shade(Color color)
    {
        return color.RByte / 64 << 6 | color.GByte / 64 << 4 | color.BByte / 64 << 2 | color.AByte / 64;
    }

    private static ulong Mix(ulong looks, int what, int value)
    {
        return Mix(looks, what, (ulong) (uint) value);
    }

    private static ulong Mix(ulong looks, int what, ulong value)
    {
        unchecked
        {
            looks = (looks ^ (uint) what) * 1099511628211UL;
            looks = (looks ^ value) * 1099511628211UL;
            return looks ^ (looks >> 29);
        }
    }
}
