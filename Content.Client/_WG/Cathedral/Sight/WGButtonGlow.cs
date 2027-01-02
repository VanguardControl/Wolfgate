using System.Numerics;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cathedral.Sight;

/// <summary>Gold light round the button it is put on, coming and going.</summary>
public sealed partial class WGButtonGlow : Control
{
    /// <summary>How far the light reaches, and the seconds it takes to come and go.</summary>
    private const float Reach = 10f, Takes = 2.4f;

    private static readonly Color Light = Color.FromHex("#ffd58a");

    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;

    public WGButtonGlow()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = MouseFilterMode.Ignore;
    }

    /// <summary>Moves a light to a button, or puts it out. The bar hands its buttons other actions as they come and go, so ask every frame.</summary>
    public static void Show(ref WGButtonGlow? glow, Control? button)
    {
        if (glow?.Parent == button)
            return;

        // It goes with its button when the whole screen does.
        if (glow is { Disposed: false })
            glow.Orphan();

        glow = null;
        button?.AddChild(glow = new WGButtonGlow());
    }

    /// <inheritdoc/>
    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var strength = _config.GetCVar(CCVars.ReducedMotion) ? 0.75f : 0.6f + 0.4f * MathF.Sin((float) (_timing.RealTime.TotalSeconds % Takes / Takes) * MathF.Tau);
        var steps = Math.Max(1, (int) MathF.Round(Reach * UIScale));
        for (var i = 0; i < steps; i++)
        {
            var fade = 1f - i / (float) steps;
            handle.DrawRect(new UIBox2(new Vector2(-i), PixelSize + new Vector2(i)), Light.WithAlpha(fade * fade * 0.8f * strength), false);
        }
    }
}
