using System.Numerics;
using Content.Shared._WG.RaceTajaran;
using Content.Shared.Doors.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.RaceTajaran;

/// <summary>Draws a sign's scratches over the wall, rock or door they are in, and hides them while the door is open.</summary>
public sealed partial class WGCaravanSignVisualsSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly Color Scratches = Color.FromHex("#CFC8B8D0");
    private static readonly Vector2 Size = new(0.6f, 0.6f);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGScratchedSurfaceComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGScratchedSurfaceComponent, AppearanceChangeEvent>(OnAppearance);
        SubscribeLocalEvent<WGScratchedSurfaceComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnState(Entity<WGScratchedSurfaceComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite) || !_proto.TryIndex(ent.Comp.Sign, out var sign))
            return;

        _sprite.RemoveLayer((ent.Owner, sprite), WGCaravanSignLayers.Scratches, false);
        var layer = _sprite.AddLayer((ent.Owner, sprite), new PrototypeLayerData
        {
            RsiPath = WGScratchedSurfaceComponent.Sprite,
            State = sign.State,
            Color = Scratches,
            Scale = Size,
        }, null);
        _sprite.LayerMapSet((ent.Owner, sprite), WGCaravanSignLayers.Scratches, layer);
        SetShown((ent.Owner, sprite));
    }

    private void OnAppearance(Entity<WGScratchedSurfaceComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite != null)
            SetShown((ent.Owner, args.Sprite));
    }

    private void OnShutdown(Entity<WGScratchedSurfaceComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent) && TryComp<SpriteComponent>(ent, out var sprite))
            _sprite.RemoveLayer((ent.Owner, sprite), WGCaravanSignLayers.Scratches, false);
    }

    private void SetShown(Entity<SpriteComponent> ent)
    {
        if (!_sprite.LayerMapTryGet((ent.Owner, ent.Comp), WGCaravanSignLayers.Scratches, out var layer, false))
            return;

        var open = _appearance.TryGetData<DoorState>(ent, DoorVisuals.State, out var state)
                   && state is DoorState.Open or DoorState.Opening or DoorState.Closing;
        _sprite.LayerSetVisible((ent.Owner, ent.Comp), layer, !open);
    }

    private enum WGCaravanSignLayers : byte
    {
        Scratches,
    }
}