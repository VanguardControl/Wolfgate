using System.Numerics;
using Content.Client._WG.Psionics.Progression;
using Content.Client._WG.Psionics.Undertow;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Lab;
using Content.Shared._WG.Psionics.Undertow;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Graphics;
using Robust.Shared.Prototypes;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._WG.Psionics.Mind;

/// <summary>
/// The view of an Esper with their eyes shut, at the game's own pixel size: the lids, the room as edges and echoes, and
/// their powers, ranks and habits round their own body. It shows only what the client could already see or was sent.
/// </summary>
public sealed partial class WGPsionicMindOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IClyde _clyde = default!;

    private static readonly ProtoId<ShaderPrototype> Shader = "WGPsionicMind";
    private static readonly ProtoId<ShaderPrototype> FeltShader = "WGPsionicMindFelt";
    private static readonly ProtoId<ShaderPrototype> BodyShader = "WGPsionicMindBody";

    internal static readonly Color Outside = WGPsionics.FieldBlue;
    private static readonly Color Warm = Color.FromHex("#ff9a5c");
    private static readonly Color Life = Color.FromHex("#ffe3b0");
    private static readonly Color Ash = Color.FromHex("#8a8f9b");
    private static readonly Color Owed = Color.FromHex("#ff5a5a");

    /// <summary>One texel of the cloud covers this many game pixels each way.</summary>
    private const int Coarse = 4;

    private readonly WGPsionicMindSystem _system;
    private readonly WGPsionicLookSystem _look;
    private readonly WGPsionicLanternSystem _lanterns;
    private readonly WGPsionicShrineViewSystem _shrines;
    private readonly SpriteSystem _sprite;
    private readonly SharedTransformSystem _transform;
    private readonly ShaderInstance _shader;
    private readonly WGMindBrush _brush = new();
    private readonly List<SpriteComponent.PostShaderEntry[]> _felt = new();
    private readonly SpriteComponent.PostShaderEntry[] _body;
    private OwnedTexture? _cloud;
    private Vector2i _cloudSize;
    private float[] _thick = Array.Empty<float>();
    private Rgba32[] _texels = Array.Empty<Rgba32>();

    // What the frame being drawn is drawn with. The colours are linear.
    private Color _own;
    private Color _white;
    private Color _ash;
    private Color _owed;
    private Color _outside;
    private Vector2 _middle;
    private Vector2 _half;
    private float _time;
    private bool _calm;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;

    public WGPsionicMindOverlay(WGPsionicMindSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        _look = _entMan.System<WGPsionicLookSystem>();
        _lanterns = _entMan.System<WGPsionicLanternSystem>();
        _shrines = _entMan.System<WGPsionicShrineViewSystem>();
        _sprite = _entMan.System<SpriteSystem>();
        _transform = _entMan.System<SharedTransformSystem>();
        _shader = _proto.Index(Shader).InstanceUnique();
        _body = new[] { new SpriteComponent.PostShaderEntry("wg-mind-body", _proto.Index(BodyShader).InstanceUnique()) };
        // Under the breach, which breaks this view like any other.
        ZIndex = 150;
    }

    protected override void DisposeBehavior()
    {
        base.DisposeBehavior();
        _cloud?.Dispose();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return !_system.State.Awake | _system.State.Moving
               && _entMan.TryGetComponent(_player.LocalEntity, out EyeComponent? eye)
               && args.Viewport.Eye == eye.Eye;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null || _player.LocalEntity is not { } player || args.Viewport.Eye is not { } eye
            || _system.LocalPsion is not { } psion)
            return;

        var state = _system.State;
        var pixel = Math.Max(1f, MathF.Round(args.Viewport.RenderScale.X));
        var view = (Vector2) args.Viewport.Size;
        var size = view / pixel;
        var toMind = args.Viewport.GetWorldToLocalMatrix() * Matrix3x2.CreateScale(1f / pixel);
        if (!Matrix3x2.Invert(toMind, out var toWorld))
            return;

        // The Esper is the middle of it, wherever the camera has wandered; never so far that nothing fits round them.
        var at = _transform.GetWorldPosition(player);
        var centre = Vector2.Transform(at, toMind);
        _middle = new Vector2(MathF.Floor(Math.Clamp(centre.X, size.X * 0.4f, size.X * 0.6f)), MathF.Floor(Math.Clamp(centre.Y, size.Y * 0.4f, size.Y * 0.6f)));
        _half = new Vector2(Math.Min(_middle.X, size.X - _middle.X), Math.Min(_middle.Y, size.Y - _middle.Y));
        _system.Framed(size, _middle, _half, toMind);

        var worn = psion.BurnoutRemaining > 0f;
        var own = worn ? Color.InterpolateBetween(psion.Colour, Ash, 0.75f) : psion.Colour;
        _calm = state.Calm;
        _time = state.Time;
        _own = WGMindBrush.Ink(own);
        _white = WGMindBrush.Ink(Color.White);
        _ash = WGMindBrush.Ink(Ash);
        _owed = WGMindBrush.Ink(Owed);
        _outside = WGMindBrush.Ink(Outside);

        var level = state.Level;
        var room = Math.Clamp(2.1f - level, 0f, 1f) * 0.88f + (level < 2.6f ? 0.12f * Math.Clamp(2.6f - level, 0f, 1f) : 0f);
        var self = state.Place == WGMindPlace.Habits ? 0f : Math.Clamp(1f - Math.Abs(level - 2f), 0f, 1f);
        var deep = Math.Clamp(level - 2f, 0f, 1f);
        var loud = _calm ? 0f : _system.Loud;

        if (state.Shut)
            Gather(size, self);

        var handle = args.WorldHandle;
        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        if (_cloud != null)
            _shader.SetParameter("cloud", _cloud);
        _shader.SetParameter("cloudSize", (Vector2) (_cloudSize * Coarse));
        _shader.SetParameter("view", view);
        _shader.SetParameter("pixel", pixel);
        _shader.SetParameter("middle", _middle);
        _shader.SetParameter("time", _calm ? 0f : _time);
        _shader.SetParameter("shut", state.Shut);
        _shader.SetParameter("eyes", state.Eyes);
        _shader.SetParameter("dark", state.Dark);
        _shader.SetParameter("flash", state.Flash);
        _shader.SetParameter("room", room);
        _shader.SetParameter("self", self);
        _shader.SetParameter("deep", deep);
        _shader.SetParameter("ripple", _calm ? -1f : state.Ripple);
        _shader.SetParameter("even", _calm ? 0.34f : 0f);
        _shader.SetParameter("loud", loud);
        _shader.SetParameter("jam", psion.Interference switch
        {
            WGEsperInterferenceLevel.Off => 0f,
            WGEsperInterferenceLevel.Dampen => 0.45f,
            WGEsperInterferenceLevel.Suppress => 1f,
            _ => 1.8f,
        });
        _shader.SetParameter("currents", new Vector4(
            5f + psion.PrimaryDepth * 3f, psion.Primary == null ? 0f : 1f,
            4f + psion.SecondaryDepth * 2f, psion.Secondary == null || psion.SecondaryDepth == 0 ? 0f : 0.8f));
        var words = _system.Words;
        _shader.SetParameter("words", new Vector4(words.Left, words.Top, words.Right, words.Bottom));
        _shader.SetParameter("own", new Vector3(own.R, own.G, own.B));
        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(_shader);
        handle.DrawRect(args.WorldBounds, Color.White);
        handle.UseShader(null);
        if (!state.Shut)
            return;

        if (room > 0.2f)
        {
            var seen = WGMindState.Ease((room - 0.2f) / 0.4f);
            _shrines.DrawInMind(handle, eye, args.MapId, args.WorldBounds, seen);
            _lanterns.DrawInMind(handle, eye.Rotation, seen);
            DrawFelt(handle, eye, args.MapId, pixel, room);
        }

        _brush.Loud = loud;
        _brush.Time = _time;
        _brush.Words = _system.Words;
        _brush.Begin(handle, toWorld);
        var clear = 1f - state.Dark;
        if (room > 0.1f)
            DrawLights(args.MapId, toMind, room * clear);
        DrawCracks(psion, clear);
        if (self > 0f)
            DrawSelf(psion, self * clear);
        if (deep > 0f && state.Place != WGMindPlace.Habits)
            DrawUnder(psion, size, deep * clear);
        if (state.Place == WGMindPlace.Habits)
            DrawHabits(psion, clear);

        _brush.End();
        if (_entMan.TryGetComponent(player, out SpriteComponent? sprite))
        {
            var shader = _body[0].Shader;
            shader.SetParameter("rim", ToLinear(own));
            shader.SetParameter("pixel", pixel);
            shader.SetParameter("worn", worn ? 1f : 0f);
            _sprite.RenderSprite((player, sprite), handle, eye.Rotation, _transform.GetWorldRotation(player), at, _body);
        }

        _brush.Loud = 0f;
        _brush.Begin(handle, toWorld);
        if (state.Place != WGMindPlace.Habits)
            DrawMotes(psion, clear);
        DrawFlights();
        DrawCat();
        _brush.End();
    }

    private static Vector3 ToLinear(Color colour)
    {
        var linear = Color.FromSrgb(colour);
        return new Vector3(linear.R, linear.G, linear.B);
    }

    /// <summary>Works out how thick the mind is, thickest where there are powers that answer.</summary>
    private void Gather(Vector2 size, float strength)
    {
        var wanted = new Vector2i((int) size.X / Coarse + 2, (int) size.Y / Coarse + 2);
        if (_cloud == null || _cloudSize != wanted)
        {
            _cloud?.Dispose();
            _cloudSize = wanted;
            _cloud = _clyde.CreateBlankTexture<Rgba32>(wanted, "wg-mind-cloud", new TextureLoadParameters
            {
                SampleParameters = new TextureSampleParameters { Filter = true },
                Srgb = false,
            });
            _thick = new float[wanted.X * wanted.Y];
            _texels = new Rgba32[_thick.Length];
        }
        else if (strength <= 0f)
        {
            return;
        }

        Array.Clear(_thick);
        Thicken(_middle, 50f, 1f);
        foreach (var glyph in _system.Glyphs)
        {
            if (glyph.Seat.Id == null || glyph.Seat.Arch)
                continue;

            var weight = glyph.Usable ? 0.62f : 0.08f;
            if (_system.IsHot(glyph))
                weight *= 1.7f;
            Thicken(Place(glyph.Seat), glyph.Seat.Shell > 0f ? 46f : 34f, weight);
        }

        for (var i = 0; i < _thick.Length; i++)
        {
            _texels[i] = new Rgba32((byte) Math.Clamp(_thick[i] * 127.5f, 0f, 255f), 0, 0, 255);
        }

        _cloud.SetSubImage<Rgba32>(Vector2i.Zero, _cloudSize, _texels);
    }

    private void Thicken(Vector2 at, float reach, float weight)
    {
        var far = reach * 2.1f;
        var left = Math.Max(0, (int) ((at.X - far) / Coarse));
        var right = Math.Min(_cloudSize.X - 1, (int) ((at.X + far) / Coarse));
        var top = Math.Max(0, (int) ((at.Y - far) / Coarse));
        var bottom = Math.Min(_cloudSize.Y - 1, (int) ((at.Y + far) / Coarse));
        var soft = 1f / (reach * reach);
        for (var y = top; y <= bottom; y++)
        {
            var dy = y * Coarse - at.Y;
            for (var x = left; x <= right; x++)
            {
                var dx = x * Coarse - at.X;
                _thick[y * _cloudSize.X + x] += weight * MathF.Exp(-(dx * dx + dy * dy) * soft);
            }
        }
    }

    /// <summary>Where a power is now: its shell opening out from the body, and everything leaning a little after the pointer.</summary>
    internal Vector2 Place(WGMindSeat seat)
    {
        var grow = seat.Arch ? 1f : WGMindState.Ease((_system.State.Born - seat.Shell * 0.09f) / 0.6f);
        var offset = WGMindLayout.Offset(seat, _half) * grow;
        if (!_calm)
            offset *= 1f + MathF.Sin(_time * 0.7f + seat.Angle) * 1.2f / Math.Max(40f, offset.Length());
        return _middle + offset - _system.Lean * (seat.Shell + 1f) * 0.45f;
    }

    private void Ring(Vector2 at, float wide, float tall, int dots, float turn, Color colour, float alpha, int bright = 0)
    {
        for (var i = 0; i < dots; i++)
        {
            var angle = i / (float) dots * MathF.Tau + turn;
            _brush.Dot(at.X + MathF.Cos(angle) * wide, at.Y + MathF.Sin(angle) * tall, bright > 0 && i % bright == 0 ? _white : colour, alpha);
        }
    }
}
