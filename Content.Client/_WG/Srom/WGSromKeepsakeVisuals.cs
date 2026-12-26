using Content.Shared._WG.Srom;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Srom;

/// <summary>Tint the two flower layers independently. A nearby solitary dreamer stills the pearl's ripples.</summary>
public sealed class WGSromKeepsakeVisuals : VisualizerSystem<WGSromKeepsakeComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, WGSromKeepsakeComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;
        if (AppearanceSystem.TryGetData<Color>(uid, WGSromVisual.Petals, out var petals, args.Component))
            SpriteSystem.LayerSetColor((uid, sprite), 1, petals);
        if (AppearanceSystem.TryGetData<Color>(uid, WGSromVisual.Heart, out var heart, args.Component))
            SpriteSystem.LayerSetColor((uid, sprite), 2, heart);
        if (AppearanceSystem.TryGetData<bool>(uid, WGSromVisual.Still, out var still, args.Component))
            SpriteSystem.LayerSetRsiState((uid, sprite), 0, still ? "still" : "pearl");
    }
}
