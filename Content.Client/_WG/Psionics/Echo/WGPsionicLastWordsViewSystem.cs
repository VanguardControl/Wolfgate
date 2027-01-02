using System.Numerics;
using Content.Client._WG.Psionics.Undertow;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Echo;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._WG.Psionics.Echo;

/// <summary>
/// Echo of the Dead on the Look view: where somebody died there is a small ring with three points in it that light in turn,
/// like somebody about to speak. Only a psion who can listen sees it.
/// </summary>
public sealed partial class WGPsionicLastWordsViewSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private WGPsionicLookSystem _look = default!;

    private const string Power = "WGPsionicLastWords";
    private const float Radius = 0.42f;
    private static readonly Color Pale = Color.FromHex("#c9d4ea");

    public override void Initialize()
    {
        base.Initialize();
        _look.DrawExtra += Draw;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _look.DrawExtra -= Draw;
    }

    private void Draw(DrawingHandleWorld handle, Box2Rotated bounds, MapId map)
    {
        if (!TryComp<WGPsionComponent>(_player.LocalEntity, out var psion) || !psion.Powers.Contains(Power))
            return;

        var time = _cfg.GetCVar(CCVars.ReducedMotion) ? 1.5f : (float) _timing.RealTime.TotalSeconds;
        var colour = Color.InterpolateBetween(Pale, psion.Colour, 0.35f);
        var query = EntityQueryEnumerator<WGPsionicLastWordsMarkComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            var at = _transform.GetWorldPosition(xform);
            if (xform.MapID != map || !bounds.Enlarged(1f).Contains(at))
                continue;

            handle.DrawCircle(at, Radius, colour.WithAlpha(0.07f));
            handle.DrawCircle(at, Radius, colour.WithAlpha(0.45f), false);
            for (var i = 0; i < 3; i++)
            {
                // One after another, then a rest, as if whoever it was were still finding the words.
                var turn = (time * 0.9f + uid.Id * 0.37f) % 2.4f - i * 0.35f;
                var lit = turn is > 0f and < 1f ? MathF.Sin(turn * MathF.PI) : 0f;
                var dot = at + new Vector2((i - 1) * 0.17f, 0.03f * lit);
                handle.DrawCircle(dot, 0.05f + 0.015f * lit, colour.WithAlpha(0.35f + 0.6f * lit));
            }
        }
    }
}
