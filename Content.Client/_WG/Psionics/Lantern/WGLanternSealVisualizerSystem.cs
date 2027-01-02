using Content.Shared._WG.Psionics.Lantern;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Psionics.Lantern;

/// <summary>A seal: a faint mark while the anchor is built, a ring once it stands, lit in its holder's colour.</summary>
public sealed class WGLanternSealVisualizerSystem : VisualizerSystem<WGLanternSealVisualsComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, WGLanternSealVisualsComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        var ent = (uid, sprite);
        AppearanceSystem.TryGetData<bool>(uid, WGLanternVisuals.Built, out var built, args.Component);
        AppearanceSystem.TryGetData<bool>(uid, WGLanternVisuals.Warning, out var warning, args.Component);
        var held = AppearanceSystem.TryGetData<Color>(uid, WGLanternVisuals.Colour, out var colour, args.Component);

        if (SpriteSystem.LayerMapTryGet(ent, WGLanternLayers.Seal, out var seal, false))
            SpriteSystem.LayerSetRsiState(ent, seal, built ? "idle" : "mark");
        if (SpriteSystem.LayerMapTryGet(ent, WGLanternLayers.SealChannel, out var channel, false))
        {
            SpriteSystem.LayerSetVisible(ent, channel, held);
            SpriteSystem.LayerSetColor(ent, channel, colour);
        }

        if (SpriteSystem.LayerMapTryGet(ent, WGLanternLayers.SealStar, out var star, false))
            SpriteSystem.LayerSetVisible(ent, star, held);
        if (SpriteSystem.LayerMapTryGet(ent, WGLanternLayers.SealWarning, out var warn, false))
            SpriteSystem.LayerSetVisible(ent, warn, warning);
    }
}
