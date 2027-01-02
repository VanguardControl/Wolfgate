using System.Numerics;
using Content.Client._WG.Cathedral.Laws;
using Content.Client._WG.Cathedral.Sight;
using Content.Client._WG.WolfWeather;
using Content.Client.Popups;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Strange;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Map;

namespace Content.Client._WG.Cathedral.Strange;

/// <summary>
/// Who runs on the Long Road as it is sung: none of them gets any further, and one looks across at you. Whoever is put back
/// takes along what is in the air, and how far everything has turned.
/// </summary>
public sealed partial class WGLongRoadSightSystem : EntitySystem
{
    /// <summary>Those on each of its thirds: their number among the folk, how far along it they are, tiles off its middle, and whether it is back that they run.</summary>
    public static readonly (int Who, float Along, float Off, bool Back)[] Runners =
    {
        (9, 0.06f, -1.5f, false), (17, 0.2f, 1.1f, false), (38, 0.33f, -0.3f, true), (26, 0.47f, 1.9f, false),
        (3, 0.61f, -1.9f, false), (44, 0.76f, 0.6f, true), (16, 0.9f, 1.5f, false),
    };

    /// <summary>Which of them looks across, and tiles from them within which they do.</summary>
    public const int Smiles = 3;
    public const float Near = 2.5f;

    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private WGCathedralAshSystem _ash = default!;
    [Dependency] private WGCathedralSightSystem _sight = default!;
    [Dependency] private WGKeptWaySystem _way = default!;
    [Dependency] private WGTwofoldSystem _twofold = default!;
    [Dependency] private WolfWeatherSystem _weather = default!;

    /// <summary>The ground on which they have smiled at you.</summary>
    private EntityUid? _smiled;

    /// <summary>Where the view was in the last frame.</summary>
    private MapCoordinates _was;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(EyeSystem));
        _overlays.AddOverlay(new WGLongRoadOverlay());
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<WGLongRoadOverlay>();
    }

    /// <summary>Whether anybody runs on a level: the Cells keep the road as it is.</summary>
    public static bool Run(WGCathedralLayerComponent layer)
    {
        return layer.Ground && layer.LongRoad != Vector2i.Zero && layer.Keeps(WGCathedralChapelKind.Cells);
    }

    /// <inheritdoc/>
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var (was, eye) = (_was, _eyes.CurrentEye.Position);
        _was = eye;
        if (!_maps.TryGetMap(eye.MapId, out var map) || !TryComp<WGCathedralLayerComponent>(map, out var layer))
        {
            _smiled = null;
            return;
        }

        if (was.MapId == eye.MapId && WGLongRoad.Turned(eye.Position - was.Position, layer.LongRoad) is { } back)
        {
            _weather.Carry(map.Value, back);
            _ash.Carry(back);
            _twofold.Carry();
            _way.Carry();
        }

        if (_player.LocalEntity == null || _smiled == map || _sight.Shut < 1f || !Run(layer))
            return;

        var (_, along, off, _) = Runners[Smiles];
        for (var third = 0; third < 3; third++)
        {
            var at = layer.Centre + WGLongRoad.At(layer.LongRoad, third + along, off);
            if ((eye.Position - at).Length() > Near)
                continue;

            _smiled = map;
            _popup.PopupCoordinates(Loc.GetString("wg-cathedral-road-smiles"), new EntityCoordinates(map.Value, at));
            return;
        }
    }
}
