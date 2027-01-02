using Content.Shared._WG.Cathedral.Laws;
using Robust.Client.GameObjects;

namespace Content.Client._WG.Cathedral.Laws;

/// <summary>Colours the lights that people have brought to the Shard as <see cref="WGAgreedLightComponent"/> says.</summary>
public sealed partial class WGAgreedLightSystem : EntitySystem
{
    [Dependency] private PointLightSystem _lights = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAgreedLightComponent, AfterAutoHandleStateEvent>((uid, comp, ref _) => Show(uid, comp.Shown));
        SubscribeLocalEvent<WGAgreedLightComponent, ComponentShutdown>((uid, comp, _) => Show(uid, comp.Own));
    }

    private void Show(EntityUid uid, Color color)
    {
        if (!TerminatingOrDeleted(uid) && TryComp<PointLightComponent>(uid, out var light))
            _lights.SetColor(uid, color, light);
    }
}
