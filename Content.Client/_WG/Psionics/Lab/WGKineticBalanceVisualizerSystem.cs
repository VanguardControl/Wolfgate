using Content.Shared._WG.Psionics.Lab;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Psionics.Lab;

/// <summary>The balance spins in the gripper's colour while held with Grip, and rests in its own colour otherwise.</summary>
public sealed class WGKineticBalanceVisualizerSystem : VisualizerSystem<WGKineticBalanceComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, WGKineticBalanceComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        var spinning = AppearanceSystem.TryGetData<Color>(uid, WGEsperLabVisuals.Gripped, out var colour, args.Component);
        var ent = (uid, sprite);
        if (SpriteSystem.LayerMapTryGet(ent, WGEsperLabLayers.Shell, out var shell, false))
            SpriteSystem.LayerSetRsiState(ent, shell, spinning ? "spinning" : "icon");
        if (SpriteSystem.LayerMapTryGet(ent, WGEsperLabLayers.Channel, out var channel, false))
        {
            SpriteSystem.LayerSetRsiState(ent, channel, spinning ? "spinning-1-c1" : "icon-1-c1");
            SpriteSystem.LayerSetColor(ent, channel, spinning ? colour : component.Idle);
        }
    }
}
