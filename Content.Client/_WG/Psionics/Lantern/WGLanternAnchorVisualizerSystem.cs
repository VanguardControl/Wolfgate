using Content.Shared._WG.Psionics.Lantern;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Psionics.Lantern;

/// <summary>
/// Draws the finished Lantern anchor: its mode, its light, and one ring segment in each holder's colour. At four or five
/// held the ring turns, its glints kept in step with the body.
/// </summary>
public sealed class WGLanternAnchorVisualizerSystem : VisualizerSystem<WGLanternAnchorVisualsComponent>
{
    private static readonly WGLanternLayers[] Channels =
    {
        WGLanternLayers.Channel1, WGLanternLayers.Channel2, WGLanternLayers.Channel3,
        WGLanternLayers.Channel4, WGLanternLayers.Channel5, WGLanternLayers.Channel6,
    };

    protected override void OnAppearanceChange(EntityUid uid, WGLanternAnchorVisualsComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        var ent = (uid, sprite);
        AppearanceSystem.TryGetData<WGLanternMode>(uid, WGLanternVisuals.Mode, out var mode, args.Component);
        var spin = mode == WGLanternMode.Spin;
        var state = mode.ToString().ToLowerInvariant();

        if (!SpriteSystem.LayerMapTryGet(ent, WGLanternLayers.Body, out var body, false))
            return;

        SpriteSystem.LayerSetRsiState(ent, body, state);
        if (SpriteSystem.LayerMapTryGet(ent, WGLanternLayers.Glow, out var glow, false))
            SpriteSystem.LayerSetRsiState(ent, glow, spin ? "awake-glow" : $"{state}-glow");

        var time = sprite[body].AnimationTime;
        for (var i = 0; i < Channels.Length; i++)
        {
            if (!SpriteSystem.LayerMapTryGet(ent, Channels[i], out var layer, false))
                continue;

            var held = AppearanceSystem.TryGetData<Color>(uid, (WGLanternChannel) i, out var colour, args.Component);
            SpriteSystem.LayerSetVisible(ent, layer, held);
            if (!held)
                continue;

            SpriteSystem.LayerSetRsiState(ent, layer, spin ? $"spin-channel-{i + 1}" : $"channel-{i + 1}");
            SpriteSystem.LayerSetColor(ent, layer, colour);
            if (spin)
                SpriteSystem.LayerSetAnimationTime(ent, layer, time);
        }
    }
}
