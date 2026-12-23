using System.Linq;
using System.Numerics;
using Content.Shared._WG.Genitals.Events;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.CCVar;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.RaceProtogen;

/// <summary>Colours the layer of the visor marking with what the visor shows, and opens the wheel of moods.</summary>
public sealed partial class WGProtogenVisorSystem : EntitySystem
{
    [Dependency] private IClyde _display = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly Color Glow = Color.FromHex("#86d6cc");
    private static readonly Color Static = Color.FromHex("#a9b0b8");

    private bool _still;
    private WGVisorMoodWheel? _wheel;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGProtogenVisorComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<WGProtogenVisorComponent, HumanoidMarkingsAppliedEvent>(OnMarkingsApplied);
        SubscribeLocalEvent<WGProtogenVisorComponent, WGVisorMoodActionEvent>(OnOpenWheel);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => _wheel?.Close());
        Subs.CVar(_cfg, CCVars.ReducedMotion, value => _still = value, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _wheel?.Close();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        var query = EntityQueryEnumerator<WGProtogenVisorComponent>();
        while (query.MoveNext(out var uid, out var visor))
        {
            if (visor.Effect != WGVisorEffect.None)
                Draw((uid, visor));
        }
    }

    private void OnState(Entity<WGProtogenVisorComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Draw(ent);
    }

    /// <summary>Every rebuild of the markings puts the character's own colours back.</summary>
    private void OnMarkingsApplied(Entity<WGProtogenVisorComponent> ent, ref HumanoidMarkingsAppliedEvent args)
    {
        Draw(ent);
    }

    private void Draw(Entity<WGProtogenVisorComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite)
            || !TryComp<HumanoidAppearanceComponent>(ent, out var humanoid)
            || humanoid.BodyRig != null
            || !humanoid.MarkingSet.Markings.TryGetValue(MarkingCategories.Snout, out var worn))
            return;

        foreach (var marking in worn)
        {
            if (!ent.Comp.Art.TryGetValue(marking.MarkingId, out var art)
                || !_prototypes.TryIndex<MarkingPrototype>(marking.MarkingId, out var proto)
                || !_sprite.LayerMapTryGet((ent.Owner, sprite), $"{proto.ID}-{art.State}", out var layer, false))
                continue;

            var index = proto.Sprites.FindIndex(state => state is SpriteSpecifier.Rsi rsi && rsi.RsiState == art.State);
            var own = index >= 0 && index < marking.MarkingColors.Count ? marking.MarkingColors[index] : Color.White;
            _sprite.LayerSetColor((ent.Owner, sprite), layer, Tint(ent.Comp, own, art.Light));
        }
    }

    /// <summary>The colour of the screen now. The steps of a flicker are half a second or longer, so nothing flashes.</summary>
    private Color Tint(WGProtogenVisorComponent visor, Color own, float light)
    {
        var tint = own;
        if (visor.Shown is { } id && _prototypes.TryIndex(id, out var mood))
            tint = mood.Color is { } colour ? Lit(colour, light) : Lit(own, mood.Dim);

        var time = _timing.RealTime.TotalSeconds;
        switch (visor.Effect)
        {
            case WGVisorEffect.Shimmer:
                var hue = _still ? 0.5f : (float) (time / 14 % 1);
                tint = Lit(Color.FromHsv(new Vector4(hue, 0.4f, 0.95f, 1f)), light);
                break;
            case WGVisorEffect.Sparks:
                var spark = (long) (time / 0.7) * 7 % 5;
                if (!_still && spark < 2)
                    tint = Color.InterpolateBetween(tint, Lit(Color.White, light), 0.35f);
                break;
            case WGVisorEffect.Pulse:
                var glow = _still ? 0.5f : (float) (0.5 - 0.5 * Math.Cos(time * Math.Tau / 5));
                tint = Color.InterpolateBetween(tint, Lit(Glow, light), glow * 0.8f);
                break;
            case WGVisorEffect.Glitch:
                if (_still || (long) (time / 0.6) % 2 == 0)
                    tint = Lit(Static, light);
                break;
        }

        return tint.WithAlpha(own.A);
    }

    private static Color Lit(Color colour, float light)
    {
        return new Color(colour.R * light, colour.G * light, colour.B * light, colour.A);
    }

    private void OnOpenWheel(Entity<WGProtogenVisorComponent> ent, ref WGVisorMoodActionEvent args)
    {
        if (ent.Owner != _player.LocalEntity || !_timing.IsFirstTimePredicted)
            return;

        _wheel?.Close();

        var moods = _prototypes.EnumeratePrototypes<WGVisorMoodPrototype>().Where(mood => mood.Name != null).OrderBy(mood => mood.Order).ToList();
        var wheel = new WGVisorMoodWheel(moods, ent.Comp.Shown);
        wheel.OnPicked += option => RaiseNetworkEvent(new WGPickVisorMoodMessage { Mood = option < moods.Count ? moods[option].ID : null });
        wheel.OnClose += () =>
        {
            if (_wheel == wheel)
                _wheel = null;
        };
        _wheel = wheel;
        wheel.OpenCenteredAt(_input.MouseScreenPosition.Position / _display.ScreenSize);
    }
}
