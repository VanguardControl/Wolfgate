using Content.Client._Crescent.SpaceBiomes;
using Content.Shared._WG.Srom;
using Robust.Client.Graphics;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Srom;

/// <summary>The ambient biome banner otherwise displays the raw Fluent IDs.</summary>
public sealed partial class WGSromBannerSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBiomeSwapMessage>(OnBiome, after: new[] { typeof(SpaceTextDisplaySystem) });
    }

    private void OnBiome(ref SpaceBiomeSwapMessage ev)
    {
        if (ev.Id != "WGBiomeSrom" || !_overlays.TryGetOverlay<SpaceBiomeTextOverlay>(out var banner))
            return;
        banner.Text = Loc.GetString("wg-srom-title");
        banner.TextDescription = Loc.GetString("wg-srom-subtitle");
        banner.CharInterval = TimeSpan.FromSeconds(2d / banner.Text.Length);
        banner.CharIntervalDescription = TimeSpan.FromSeconds(2d / banner.TextDescription.Length);
    }
}

/// <summary>One animated body per visitor. Never touch the character studio or the sleeping sprite.</summary>
public sealed class WGSromVisuals : VisualizerSystem<WGSromAvatarComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, WGSromAvatarComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;
        AppearanceSystem.TryGetData<WGSromForm>(uid, WGSromVisual.Form, out var form, args.Component);
        SpriteSystem.LayerSetRsiState((uid, sprite), 0, form switch
        {
            WGSromForm.Moth => "moth",
            WGSromForm.Bell => "bell",
            _ => "ray",
        });
    }
}
