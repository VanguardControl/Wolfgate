using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;

namespace Content.Shared._WG.Cathedral.Sight;

/// <summary>Nobody sees the Shard as it is sung with their eyes, so with them shut the blind and the short-sighted see it as well as anybody.</summary>
public sealed partial class WGShutEyesSystem : EntitySystem
{
    [Dependency] private BlindableSystem _blind = default!;
    [Dependency] private BlurryVisionSystem _blur = default!;
    [Dependency] private EyeClosingSystem _lids = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShutEyesComponent, GetBlurEvent>(OnBlur);
    }

    private void OnBlur(Entity<WGShutEyesComponent> ent, ref GetBlurEvent args)
    {
        if (ent.Comp.Sees)
            args.Blur -= args.BaseBlur;
    }

    /// <summary>Works out again how well somebody sees, after their eyes have shut or opened.</summary>
    public void Refresh(EntityUid mob)
    {
        if (!TryComp<BlindableComponent>(mob, out var eyes) || eyes.EyeDamage == 0)
            return;

        _blur.UpdateBlurMagnitude((mob, eyes));
        _blind.UpdateIsBlind((mob, eyes));
        // It counts on their blur, and may have found none while their eyes were shut.
        if (!TryComp<WGShutEyesComponent>(mob, out var shut) || !shut.Sees)
            _lids.UpdateEyesClosable((mob, eyes));
    }
}
