using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Shared.Player;

namespace Content.Client._WG.Psionics.Lab;

/// <summary>Draws an interference generator's aura, in the colour of its setting, for a player who is an Esper.</summary>
public sealed partial class WGEsperInterferenceVisualizerSystem : VisualizerSystem<WGEsperInterferenceVisualsComponent>
{
    [Dependency] private IPlayerManager _player = default!;

    private static readonly Color Dampen = Color.FromHex("#F5C579");
    private static readonly Color Suppress = Color.FromHex("#FF8E5C");
    private static readonly Color Silence = Color.FromHex("#DCD6FF");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(_ => RefreshAll());
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => RefreshAll());
        SubscribeLocalEvent<WGEsperInterferenceVisualsComponent, ComponentStartup>((uid, _, _) => Refresh(uid));
        SubscribeLocalEvent<WGPsionComponent, AfterAutoHandleStateEvent>(OnPsion);
    }

    private void OnPsion(Entity<WGPsionComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (ent.Owner == _player.LocalEntity)
            RefreshAll();
    }

    private void RefreshAll()
    {
        var query = EntityQueryEnumerator<WGEsperInterferenceVisualsComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            Refresh(uid);
        }
    }

    protected override void OnAppearanceChange(EntityUid uid, WGEsperInterferenceVisualsComponent component, ref AppearanceChangeEvent args)
    {
        Refresh(uid);
    }

    private void Refresh(EntityUid uid)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        AppearanceSystem.TryGetData<WGEsperInterferenceLevel>(uid, WGEsperLabControlVisuals.Interference, out var level);
        var ent = (uid, sprite);
        SpriteSystem.LayerSetVisible(ent, WGEsperLabControlLayers.Aura,
            level != WGEsperInterferenceLevel.Off && HasComp<WGPsionComponent>(_player.LocalEntity));
        SpriteSystem.LayerSetColor(ent, WGEsperLabControlLayers.Aura, level switch
        {
            WGEsperInterferenceLevel.Dampen => Dampen,
            WGEsperInterferenceLevel.Suppress => Suppress,
            _ => Silence,
        });
    }
}
