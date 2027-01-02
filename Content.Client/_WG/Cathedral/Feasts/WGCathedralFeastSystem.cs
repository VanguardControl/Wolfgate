using Content.Client._WG.Cathedral.Laws;
using Content.Client._WG.Cathedral.People;
using Content.Client._WG.Cathedral.Sight;
using Content.Shared._WG.Cathedral.Feasts;
using Content.Shared._WG.Cathedral.Land;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Cathedral.Feasts;

/// <summary>What is seen of the Shard's feast: what everyone has with them, and its colour in the windows. Others read the rest from it. Lights that say whose a chapel is are its too.</summary>
public sealed partial class WGCathedralFeastSystem : EntitySystem
{
    /// <summary>The layers of a lamp or a window that shine by themselves, and their colour with no light in them.</summary>
    private static readonly string[] Shines = { "glow", "panes" };

    private static readonly Color Unlit = Color.FromHex("#17141b");

    /// <summary>The light of a chapel that is turned.</summary>
    private static readonly Color Ours = Color.FromHex("#ffd27a");

    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;
    [Dependency] private WGPilgrimVisualsSystem _pilgrims = default!;
    [Dependency] private WGShardLightSystem _lights = default!;

    /// <summary>The feast that is kept where the viewer is, or null.</summary>
    public WGCathedralFeastPrototype? On { get; private set; }

    /// <summary>Whether every lamp is out. To shut eyes they never are.</summary>
    public bool Dark => On?.Dark == true && _sight.Amount < 0.5f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGChapelLightComponent, ComponentRemove>(OnSaysNothing);
    }

    private void OnSaysNothing(Entity<WGChapelLightComponent> ent, ref ComponentRemove args)
    {
        if (!TerminatingOrDeleted(ent) && TryComp<PointLightComponent>(ent, out var light))
            _lights.SetFeast((ent, light), Dark ? Color.Black : null);
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var layer = _maps.TryGetMap(_eyes.CurrentEye.Position.MapId, out var map) ? CompOrNull<WGCathedralLayerComponent>(map) : null;
        var feast = WGCathedralFeast.On(layer, _proto);
        if (feast != On)
        {
            On = feast;
            _pilgrims.WearAll(feast?.Worn ?? WGFeastWorn.None);
        }

        if (layer == null)
            return;

        Color? window = feast?.Colour;
        Color? lamp = null;
        if (Dark)
            window = lamp = Color.Black;
        else if (feast?.Dark == true)
            window = null;

        var lights = EntityQueryEnumerator<WGFeastLightComponent, PointLightComponent>();
        while (lights.MoveNext(out var uid, out var comp, out var light))
        {
            var shown = comp.Window ? window : lamp;
            if (shown == comp.Shown)
                continue;

            comp.Shown = shown;
            _lights.SetFeast((uid, light), shown);
            Shine(uid, shown == Color.Black ? Unlit : shown ?? Color.White);
        }

        var chapels = EntityQueryEnumerator<WGChapelLightComponent, PointLightComponent>();
        while (chapels.MoveNext(out var uid, out var comp, out var light))
        {
            Color? shown = Dark || comp.Says == WGChapelLight.Out ? Color.Black : comp.Says == WGChapelLight.Ours ? Ours : null;
            if (shown == comp.Shown)
                continue;

            comp.Shown = shown;
            _lights.SetFeast((uid, light), shown);
        }
    }

    /// <summary>Gives a colour to whatever of a lamp or a window shines by itself.</summary>
    private void Shine(EntityUid uid, Color color)
    {
        foreach (var key in Shines)
        {
            // As solid as it is: the song may have faded it out.
            if (_sprite.LayerMapTryGet(uid, key, out var index, false) && _sprite.TryGetLayer(uid, index, out var layer, false))
                _sprite.LayerSetColor(uid, index, color.WithAlpha(layer.Color.A));
        }
    }
}
