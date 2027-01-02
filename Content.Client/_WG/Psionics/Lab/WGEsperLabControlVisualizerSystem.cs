using Content.Shared._WG.Psionics.Lab;
using Robust.Client.Animations;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Psionics.Lab;

/// <summary>Shows the lab console asleep, idle or in use, and plays the screen waking up when somebody sits down to it.</summary>
public sealed partial class WGEsperLabControlVisualizerSystem : VisualizerSystem<WGEsperLabControlVisualsComponent>
{
    [Dependency] private AnimationPlayerSystem _player = default!;

    private const string WakeKey = "wg-esper-lab-wake";

    private static readonly Animation Wake = new()
    {
        Length = TimeSpan.FromSeconds(0.7),
        AnimationTracks =
        {
            Flick(WGEsperLabControlLayers.Screen, "screen-wake", "screen-on"),
            Flick(WGEsperLabControlLayers.Stick, "stick-wake", "stick-on"),
        },
    };

    private static AnimationTrackSpriteFlick Flick(WGEsperLabControlLayers layer, string first, string then)
    {
        return new AnimationTrackSpriteFlick
        {
            LayerKey = layer,
            KeyFrames =
            {
                new AnimationTrackSpriteFlick.KeyFrame(first, 0f),
                new AnimationTrackSpriteFlick.KeyFrame(then, 0.7f),
            },
        };
    }

    protected override void OnAppearanceChange(EntityUid uid, WGEsperLabControlVisualsComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null
            || !AppearanceSystem.TryGetData<WGEsperConsoleScreen>(uid, WGEsperLabControlVisuals.Screen, out var screen, args.Component)
            || component.Shown == screen)
            return;

        var wake = component.Shown == WGEsperConsoleScreen.Idle && screen == WGEsperConsoleScreen.InUse;
        component.Shown = screen;
        if (_player.HasRunningAnimation(uid, WakeKey))
            _player.Stop(uid, WakeKey);

        var ent = (uid, args.Sprite);
        SpriteSystem.LayerSetVisible(ent, WGEsperLabControlLayers.Screen, screen != WGEsperConsoleScreen.Dead);
        SpriteSystem.LayerSetRsiState(ent, WGEsperLabControlLayers.Keys, screen switch
        {
            WGEsperConsoleScreen.Dead => "keys-off",
            WGEsperConsoleScreen.InUse => "keys-on",
            _ => "keys-idle",
        });
        SpriteSystem.LayerSetRsiState(ent, WGEsperLabControlLayers.Stick, screen == WGEsperConsoleScreen.InUse ? "stick-on" : "stick");
        SpriteSystem.LayerSetRsiState(ent, WGEsperLabControlLayers.Screen, screen == WGEsperConsoleScreen.InUse ? "screen-on" : "screen-idle");
        if (wake)
            _player.Play(uid, Wake, WakeKey);
    }
}
