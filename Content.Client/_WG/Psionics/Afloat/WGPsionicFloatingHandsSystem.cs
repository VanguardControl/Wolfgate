using System.Numerics;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Afloat;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.Psionics.Afloat;

/// <summary>
/// The floating hands: what an Esper holds hangs a little off the fist, with a mote over the grip. The motes are drawn on the
/// hands themselves, a picture for each facing, and move by exactly what the item moves, so the two can't come apart.
/// </summary>
public sealed partial class WGPsionicFloatingHandsSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private WGPsionicAfloatVisualsSystem _afloat = default!;

    /// <summary>Pixels an item hangs out from the hand, and up.</summary>
    private const float Out = 3f;
    private const float Up = 2f;

    /// <summary>The second hand's bob, against the first's.</summary>
    private const float Second = 1.85f;

    /// <summary>The motes' layers, and their states.</summary>
    private const string Prefix = "wg-floating-";
    private const string Right = "hand-right";
    private const string Left = "hand-left";

    private static readonly TimeSpan AskAgain = TimeSpan.FromSeconds(2);

    /// <summary>What has been added to each layer's own offset.</summary>
    private readonly Dictionary<EntityUid, Dictionary<string, Vector2>> _moved = new();
    private readonly List<EntityUid> _gone = new();
    private TimeSpan _asked;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HeldVisualsUpdatedEvent>(OnHeld);
    }

    /// <summary>The layers of a hand are made anew with every change, and the motes belong on top of them.</summary>
    private void OnHeld(HeldVisualsUpdatedEvent args)
    {
        if (!_moved.TryGetValue(args.User, out var moved) || !TryComp<SpriteComponent>(args.User, out var sprite))
            return;

        foreach (var key in args.RevealedLayers)
        {
            moved.Remove(key);
        }

        Mote((args.User, sprite), Right, false, default, default);
        Mote((args.User, sprite), Left, false, default, default);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_player.LocalEntity is not { } local || !HasComp<WGPsionComponent>(local) || _timing.RealTime < _asked)
            return;

        var wanted = _cfg.GetCVar(WGPsionicsCVars.FloatingHands);
        if (wanted == HasComp<WGPsionicFloatingHandsComponent>(local))
            return;

        _asked = _timing.RealTime + AskAgain;
        RaiseNetworkEvent(new WGPsionicFloatingHandsEvent(wanted));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var query = EntityQueryEnumerator<WGPsionicFloatingHandsComponent, HandsComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var look, out var hands, out var sprite, out var xform))
        {
            if (!look.On)
                continue;

            // A custom body's hands are wherever its player drew them.
            if (TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) && !string.IsNullOrEmpty(humanoid.BodyRig))
                continue;

            if (!_moved.TryGetValue(uid, out var moved))
                _moved[uid] = moved = new Dictionary<string, Vector2>();

            var facing = (_transform.GetWorldRotation(xform) + _eye.CurrentEye.Rotation).GetCardinalDir();
            foreach (var location in new[] { HandLocation.Right, HandLocation.Left })
            {
                var right = location == HandLocation.Right;
                var key = right ? Right : Left;
                if (Held(hands, location) is not { Count: > 0 } layers)
                {
                    Mote((uid, sprite), key, false, default, default);
                    continue;
                }

                var by = new Vector2(Outwards(facing, right) * Out, Up) * WGPsionicAfloatVisualsSystem.Pixel
                         + new Vector2(0f, _afloat.Bob(right ? 0f : Second));
                foreach (var held in layers)
                {
                    if (!_sprite.TryGetLayer((uid, sprite), held, out var layer, false))
                        continue;

                    var before = moved.GetValueOrDefault(held);
                    if (before == by)
                        continue;

                    _sprite.LayerSetOffset(layer, layer.Offset - before + by);
                    moved[held] = by;
                }

                Mote((uid, sprite), key, true, look.Colour, by);
            }
        }

        _gone.Clear();
        foreach (var uid in _moved.Keys)
        {
            if (!TryComp<WGPsionicFloatingHandsComponent>(uid, out var look) || !look.On)
                _gone.Add(uid);
        }

        foreach (var uid in _gone)
        {
            Clear(uid);
        }
    }

    /// <summary>
    /// Which way out from the body a hand is on the viewer's screen. From the side both hands are over the body, and out is
    /// ahead.
    /// </summary>
    public static int Outwards(Direction facing, bool right)
    {
        return facing switch
        {
            Direction.East => 1,
            Direction.West => -1,
            Direction.North => right ? 1 : -1,
            _ => right ? -1 : 1,
        };
    }

    /// <summary>The layers a hand adds to its owner.</summary>
    private static HashSet<string>? Held(HandsComponent hands, HandLocation location)
    {
        foreach (var (where, layers) in hands.RevealedLayers)
        {
            if (where == location)
                return layers;
        }

        return null;
    }

    private void Mote(Entity<SpriteComponent?> ent, string key, bool show, Color colour, Vector2 by)
    {
        foreach (var part in new[] { "-c1", "-core" })
        {
            var name = key + part;
            if (!show)
            {
                _sprite.RemoveLayer(ent, Prefix + name, false);
                continue;
            }

            if (!_sprite.LayerMapTryGet(ent, Prefix + name, out var layer, false))
            {
                layer = _sprite.AddLayer(ent, new SpriteSpecifier.Rsi(WGPsionicAfloatVisualsSystem.Rsi, name));
                _sprite.LayerMapSet(ent, Prefix + name, layer);
                ent.Comp?.LayerSetShader(layer, "unshaded");
            }

            if (part == "-c1")
                _sprite.LayerSetColor(ent, layer, colour.WithAlpha(1f));
            _sprite.LayerSetOffset(ent, layer, by);
        }
    }

    /// <summary>Takes the motes off, and puts the held items back in the hand.</summary>
    private void Clear(EntityUid uid)
    {
        if (!_moved.Remove(uid, out var moved) || !TryComp<SpriteComponent>(uid, out var sprite) || TerminatingOrDeleted(uid))
            return;

        Mote((uid, sprite), Right, false, default, default);
        Mote((uid, sprite), Left, false, default, default);
        foreach (var (key, by) in moved)
        {
            if (_sprite.TryGetLayer((uid, sprite), key, out var layer, false))
                _sprite.LayerSetOffset(layer, layer.Offset - by);
        }
    }
}
