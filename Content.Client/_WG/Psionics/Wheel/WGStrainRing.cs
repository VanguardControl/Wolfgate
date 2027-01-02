using System.Numerics;
using Content.Shared._WG.Psionics;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;

namespace Content.Client._WG.Psionics.Wheel;

/// <summary>Debt lights edges on the hex. Strain fills a separate, segmented ring around it.</summary>
public sealed partial class WGStrainRing : Control
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;

    private static readonly Color Mild = Color.FromHex("#ec9373");
    private static readonly Color Moderate = Color.FromHex("#ff614c");
    private static readonly Color Severe = Color.FromHex("#ff233e");
    private static readonly Color Ash = Color.FromHex("#acabb4");
    private static readonly Color Track = Color.FromHex("#3f272b");
    private const int Steps = 20;
    internal const int VertexCount = 2 * (Steps + 1);
    private readonly Vector2[] _arc = new Vector2[VertexCount];

    public WGStrainRing()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = MouseFilterMode.Ignore;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        if (_player.LocalEntity is not { } uid || !_entities.TryGetComponent<WGPsionComponent>(uid, out var psion))
            return;

        var centre = PixelSize / 2f;
        Paint(handle, _arc, psion, centre, Math.Min(centre.X, centre.Y) - UIScale, UIScale, 1f, 1f);
    }

    internal static void Paint(DrawingHandleScreen handle, Vector2[] arc, WGPsionComponent psion, Vector2 at,
        float radius, float scale, float squash, float fade)
    {
        if (psion.Strain == 0 || radius <= 4f * scale)
            return;

        var colour = psion.BurnoutRemaining > 0f ? Ash : psion.Strain switch
        {
            1 => Mild,
            2 => Moderate,
            _ => Severe,
        };
        for (var third = 0; third < 3; third++)
        {
            var filled = third < psion.Strain;
            var width = (filled ? 2f + psion.Strain * 0.5f : 1.5f) * scale;
            for (var i = 0; i <= Steps; i++)
            {
                var angle = -MathF.PI / 2f + third * MathF.Tau / 3f + 0.065f + (MathF.Tau / 3f - 0.13f) * i / Steps;
                var direction = new Vector2(MathF.Cos(angle) * squash, MathF.Sin(angle));
                arc[2 * i] = at + direction * radius;
                arc[2 * i + 1] = at + direction * (radius - width);
            }

            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, arc, (filled ? colour : Track).WithAlpha(fade));
        }
    }
}
