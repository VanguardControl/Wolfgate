using System.Numerics;
using Content.Client.Clickable;
using Content.Shared._WG.Psionics.Afloat;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._WG.Psionics.Afloat;

/// <summary>
/// Hangs an Esper's floating items at their spots, upright to the viewer whichever way the Esper turns, a pixel up and a pixel
/// down, with a mote of the Esper's colour where the thought has hold of them.
/// </summary>
public sealed partial class WGPsionicAfloatVisualsSystem : EntitySystem
{
    [Dependency] private IClickMapManager _clicks = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    public static readonly ResPath Rsi = new("/Textures/_WG/Psionics/Afloat/mote.rsi");

    public const float Pixel = 1f / EyeManager.PixelsPerMeter;

    /// <summary>One bob, in seconds, and how far each item is behind the one before it.</summary>
    private const float Period = 1.7f;
    private const float Lag = 0.27f;

    private readonly Dictionary<EntityUid, Before> _up = new();
    private readonly List<EntityUid> _down = new();

    /// <summary>How an item was drawn before it went up, and where the middle of its picture is.</summary>
    private readonly record struct Before(Vector2 Offset, bool NoRotation, int Depth, Vector2 Middle);

    private enum MoteLayer : byte
    {
        Tint,
        Core,
    }

    /// <summary>A pixel up, level, a pixel down: where a bob is now.</summary>
    public float Bob(float behind)
    {
        if (_cfg.GetCVar(CCVars.ReducedMotion))
            return 0f;

        return MathF.Round(MathF.Sin(MathF.Tau * ((float) (_timing.RealTime.TotalSeconds / Period % 1.0) - behind * Lag))) * Pixel;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var query = EntityQueryEnumerator<WGPsionicFloatingComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var floating, out var sprite, out var xform))
        {
            // It is in somebody's hand before the server has said so.
            if (xform.ParentUid != floating.Psion || _containers.IsEntityInContainer(uid) || floating.Slot < 0 || floating.Slot >= WGPsionicAfloatRules.Spots.Length)
            {
                Lower(uid);
                continue;
            }

            if (!_up.TryGetValue(uid, out var before))
                _up[uid] = before = Raise((uid, sprite));

            // The engine only looks again at what a container hides when the parent changes, and hand and air share one.
            var hidden = TryComp<SpriteComponent>(floating.Psion, out var psion) && psion.ContainerOccluded;
            if (sprite.ContainerOccluded != hidden)
                _sprite.SetContainerOccluded((uid, sprite), hidden);

            var spot = WGPsionicAfloatRules.Spots[floating.Slot];
            var offset = new Vector2(spot.X, -spot.Y) * Pixel - before.Middle + new Vector2(0f, Bob(floating.Slot));
            if (sprite.Offset != offset)
                _sprite.SetOffset((uid, sprite), offset);

            if (_sprite.LayerMapTryGet((uid, sprite), MoteLayer.Tint, out var tint, false))
                _sprite.LayerSetColor((uid, sprite), tint, floating.Colour.WithAlpha(1f));
        }

        _down.Clear();
        foreach (var uid in _up.Keys)
        {
            if (!HasComp<WGPsionicFloatingComponent>(uid))
                _down.Add(uid);
        }

        foreach (var uid in _down)
        {
            Lower(uid);
        }
    }

    private Before Raise(Entity<SpriteComponent> ent)
    {
        var (uid, sprite) = ent;
        var before = new Before(sprite.Offset, sprite.NoRotation, sprite.DrawDepth, Middle(sprite));
        sprite.NoRotation = true;
        _sprite.SetDrawDepth((uid, sprite), (int) DrawDepth.OverMobs);
        Add(MoteLayer.Tint, "mote-c1");
        Add(MoteLayer.Core, "mote-core");
        return before;

        void Add(MoteLayer key, string state)
        {
            _sprite.RemoveLayer((uid, sprite), key, false);
            var layer = _sprite.AddLayer((uid, sprite), new SpriteSpecifier.Rsi(Rsi, state));
            _sprite.LayerMapSet((uid, sprite), key, layer);
            _sprite.LayerSetOffset((uid, sprite), layer, before.Middle);
            sprite.LayerSetShader(layer, "unshaded");
        }
    }

    private void Lower(EntityUid uid)
    {
        if (!_up.Remove(uid, out var before) || !TryComp<SpriteComponent>(uid, out var sprite) || TerminatingOrDeleted(uid))
            return;

        _sprite.RemoveLayer((uid, sprite), MoteLayer.Tint, false);
        _sprite.RemoveLayer((uid, sprite), MoteLayer.Core, false);
        _sprite.SetOffset((uid, sprite), before.Offset);
        _sprite.SetDrawDepth((uid, sprite), before.Depth);
        sprite.NoRotation = before.NoRotation;
        if (_containers.TryGetContainingContainer((uid, null, null), out var container) && !container.ShowContents)
            _sprite.SetContainerOccluded((uid, sprite), true);
    }

    /// <summary>The middle of what can be seen of an item, from the middle of its frame, on whole pixels.</summary>
    private Vector2 Middle(SpriteComponent sprite)
    {
        var (left, top, right, bottom) = (int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
        foreach (var spriteLayer in sprite.AllLayers)
        {
            if (!spriteLayer.Visible || spriteLayer.ActualRsi is not { } rsi || !spriteLayer.RsiState.IsValid)
                continue;

            var (width, height) = rsi.Size;
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                if (!_clicks.IsOccluding(rsi, spriteLayer.RsiState, RsiDirection.South, 0, new Vector2i(x, y)))
                    continue;

                // Larger frames share their middle with smaller ones.
                var (ax, ay) = (x - width / 2, y - height / 2);
                (left, right) = (Math.Min(left, ax), Math.Max(right, ax));
                (top, bottom) = (Math.Min(top, ay), Math.Max(bottom, ay));
            }
        }

        return left > right
            ? Vector2.Zero
            : new Vector2((left + right + 1) / 2, -((top + bottom + 1) / 2)) * Pixel * sprite.Scale;
    }
}
