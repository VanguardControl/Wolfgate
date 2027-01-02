using Content.Shared._WG.Psionics.Stasis;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Stasis;

/// <summary>A border in the psion's colour round the screen of whoever they hold.</summary>
public sealed partial class WGPsionicHeldOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const float Thickness = 14f;

    /// <summary>True with reduced motion: the border holds steady.</summary>
    public bool Still;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public WGPsionicHeldOverlay()
    {
        IoCManager.InjectDependencies(this);
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _entMan.TryGetComponent<WGPsionicHeldComponent>(_player.LocalEntity, out var held) && held.Until > _timing.CurTime;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!_entMan.TryGetComponent<WGPsionicHeldComponent>(_player.LocalEntity, out var held))
            return;

        var handle = args.ScreenHandle;
        var box = WGPsionicScreen.Seen(args);
        var alpha = Still ? 0.5f : 0.4f + 0.15f * MathF.Sin((float) _timing.RealTime.TotalSeconds * 3f);
        var colour = held.Colour.WithAlpha(alpha);
        handle.DrawRect(new UIBox2(box.Left, box.Top, box.Right, box.Top + Thickness), colour);
        handle.DrawRect(new UIBox2(box.Left, box.Bottom - Thickness, box.Right, box.Bottom), colour);
        handle.DrawRect(new UIBox2(box.Left, box.Top + Thickness, box.Left + Thickness, box.Bottom - Thickness), colour);
        handle.DrawRect(new UIBox2(box.Right - Thickness, box.Top + Thickness, box.Right, box.Bottom - Thickness), colour);
    }
}
