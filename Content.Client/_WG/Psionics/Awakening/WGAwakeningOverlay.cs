using System.Numerics;
using Content.Client._WG.Psionics.Mind;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Psionics.Awakening;

/// <summary>
/// The picture of the awakening at the game's own pixel size: the lids, the clouds, the constellations with the stream
/// between them, and the Esper in the middle of it.
/// </summary>
public sealed partial class WGAwakeningOverlay : Overlay
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private static readonly ProtoId<ShaderPrototype> Shader = "WGPsionicAwakening";
    private static readonly ProtoId<ShaderPrototype> BodyShader = "WGPsionicMindBody";

    /// <summary>What is not the Esper's own yet.</summary>
    private static readonly Color Pale = Color.FromHex("#a9bbe4");
    private static readonly Color Lid = Color.FromHex("#030308");
    private static readonly Color Rim = Color.FromHex("#2a1016");
    private static readonly Color Pain = Color.FromHex("#be141e");

    private const int Snowflakes = 190;
    private const int Motes = 44;
    private const int Frays = 130;

    private readonly WGAwakeningSystem _system;
    private readonly SpriteSystem _sprite;
    private readonly SharedTransformSystem _transform;
    private readonly ShaderInstance _shader;
    private readonly SpriteComponent.PostShaderEntry[] _body;
    private readonly WGMindBrush _brush = new();
    private readonly System.Random _random = new();
    private readonly (Vector2 At, float Weight, float Turn)[] _snow = new (Vector2, float, float)[Snowflakes];
    private readonly Vector2[] _middles = new Vector2[WGAwakeningSky.Order.Length];
    private readonly Vector2[] _halves = new Vector2[WGAwakeningSky.Order.Length];
    private readonly Vector2[] _weights = new Vector2[WGAwakeningSky.Order.Length];
    private readonly float[] _soul = new float[WGAwakeningSky.Order.Length];
    private float _flow;

    // What the frame being drawn is drawn with. The colours are linear.
    private WGAwakeningScene _scene = default!;
    private Color _own;
    private Color _white;
    private Color _pale;
    private Color _dark;
    private Vector2 _size;
    private float _time;
    private bool _calm;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public WGAwakeningOverlay(WGAwakeningSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        _sprite = _entMan.System<SpriteSystem>();
        _transform = _entMan.System<SharedTransformSystem>();
        _shader = _proto.Index(Shader).InstanceUnique();
        _body = new[] { new SpriteComponent.PostShaderEntry("wg-awakening-body", _proto.Index(BodyShader).InstanceUnique()) };
        // Over the closed-eye view, under the breach.
        ZIndex = 151;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _system.Scene != null
               && _entMan.TryGetComponent(_player.LocalEntity, out EyeComponent? eye)
               && args.Viewport.Eye == eye.Eye;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_system.Scene is not { } scene || _player.LocalEntity is not { } player || args.Viewport.Eye is not { } eye)
            return;

        _scene = scene;
        var pixel = Math.Max(1f, MathF.Round(args.Viewport.RenderScale.X));
        var whole = (Vector2) args.Viewport.Size / pixel;
        var toMind = args.Viewport.GetWorldToLocalMatrix() * Matrix3x2.CreateScale(1f / pixel);
        if (!Matrix3x2.Invert(toMind, out var toWorld))
            return;

        var origin = _system.Framed(whole, toWorld);
        _size = scene.Size;
        toWorld = Matrix3x2.CreateTranslation(origin) * toWorld;
        _calm = scene.Calm;
        _time = _calm ? 1.2f : scene.Time;
        var own = _system.Tint;
        _own = WGMindBrush.Ink(own);
        _white = WGMindBrush.Ink(Color.White);
        _pale = WGMindBrush.Ink(Pale);
        _dark = WGMindBrush.Ink(Lid);

        var handle = args.WorldHandle;
        if (scene.Inside)
        {
            Clouds(own);
            _shader.SetParameter("whole", whole);
            _shader.SetParameter("origin", origin);
            handle.SetTransform(Matrix3x2.Identity);
            handle.UseShader(_shader);
            handle.DrawRect(args.WorldBounds, Color.White);
            handle.UseShader(null);

            _brush.Begin(handle, toWorld);
            DrawSnow();
            DrawMotes();
            DrawSky();
            DrawAnswers();
            _brush.End();

            if (scene.BodyFaded < 0.97f && _entMan.TryGetComponent(player, out SpriteComponent? sprite))
            {
                var shader = _body[0].Shader;
                shader.SetParameter("rim", new Vector3(_own.R, _own.G, _own.B));
                shader.SetParameter("pixel", pixel);
                shader.SetParameter("worn", 0f);
                shader.SetParameter("faded", scene.BodyFaded);
                // They face whoever is looking, whichever way they stand.
                _sprite.RenderSprite((player, sprite), handle, eye.Rotation, -eye.Rotation, Vector2.Transform(scene.Body, toWorld), _body);
            }
        }

        _brush.Begin(handle, toWorld);
        if (scene.Inside)
        {
            DrawFirst();
            DrawLights();
            DrawSparks();
        }

        DrawLids();
        _brush.End();
    }

    private void Clouds(Color own)
    {
        var scene = _scene;
        var many = 0;
        var sky = 0f;
        var mine = scene.Stage == WGAwakeningStage.Sky ? 0f : 1f;
        for (var i = 0; i < _middles.Length; i++)
        {
            var cell = scene.Cells[i];
            var lean = i == scene.Leaning;
            var (middle, half) = scene.Frame(i);
            _middles[i] = middle;
            _halves[i] = Vector2.Max(half, Vector2.One);
            var thick = 1.05f + (lean ? 0.1f : 0f) + 0.15f * cell.Near;
            if (scene.Mine == i && scene.Stage is WGAwakeningStage.Release or WGAwakeningStage.Fading)
                thick *= scene.Left;
            var tint = Math.Max(cell.Near, lean || scene.Yours(i) ? 0.55f : 0f);
            _weights[i] = new Vector2(thick * cell.Shown * cell.Born * (1f - scene.Joined), tint);
            sky = Math.Max(sky, cell.Shown);
            mine = Math.Max(mine, cell.Hot * cell.Shown);
            if (cell.Shown > 0.4f)
                many++;
        }

        _flow += ((many > 1 ? 1f : 0f) - _flow) * (_calm ? 1f : 0.08f);
        var sum = 0f;
        foreach (var weight in scene.Soul)
        {
            sum += weight;
        }

        for (var i = 0; i < _soul.Length; i++)
        {
            _soul[i] = scene.Soul[i] / Math.Max(1f, sum);
        }

        _shader.SetParameter("size", _size);
        _shader.SetParameter("time", _time);
        _shader.SetParameter("own", new Vector3(own.R, own.G, own.B));
        _shader.SetParameter("pale", new Vector3(Pale.R, Pale.G, Pale.B));
        _shader.SetParameter("middles", _middles);
        _shader.SetParameter("halves", _halves);
        _shader.SetParameter("weights", _weights);
        _shader.SetParameter("soul", _soul);
        _shader.SetParameter("opened", scene.Cells[WGAwakeningSky.Mend].Hot);
        _shader.SetParameter("soulShown", scene.SoulShown);
        _shader.SetParameter("body", scene.Body);
        _shader.SetParameter("flow", _flow);
        _shader.SetParameter("sky", sky);
        _shader.SetParameter("mine", mine);
    }

    /// <summary>How far the stream leans at one height, as it does in the shader. Mend is drawn on it wherever it stands.</summary>
    private float Lean(float y) => MathF.Sin(y * 0.017f + _time * 0.12f) * 4.8f + MathF.Sin(y * 0.041f - _time * 0.2f) * 3.2f;

    /// <summary>How far Mend has parted the stream at one height, in game pixels. Nothing if it stands anywhere else.</summary>
    private float Parted(float y)
    {
        var cell = _scene.Cells[WGAwakeningSky.Mend];
        var (middle, half) = _scene.Frame(WGAwakeningSky.Mend);
        return Math.Abs(middle.X - _size.X / 2f) < 1f ? WGAwakeningSky.Parted((y - middle.Y) / half.Y, cell.Hot) * half.X * cell.Shown * cell.Born : 0f;
    }

    private void DrawSnow()
    {
        for (var i = 0; i < _snow.Length; i++)
        {
            ref var flake = ref _snow[i];
            if (flake.Weight == 0f)
                flake = (new Vector2(_random.NextSingle(), _random.NextSingle()) * _size, 0.3f + _random.NextSingle(), _random.NextSingle() * MathF.Tau);
            if (!_calm)
                flake.At += new Vector2(MathF.Sin(_time * 0.4f + flake.Turn) * 0.04f, -0.05f * flake.Weight);
            if (flake.At.Y < 0f)
                flake.At = new Vector2(_random.NextSingle() * _size.X, _size.Y);
            _brush.Dot(flake.At.X, flake.At.Y, flake.Weight > 1.15f ? _white : _pale,
                (0.16f + 0.2f * flake.Weight) * (_calm ? 1f : 0.7f + 0.3f * MathF.Sin(_time * 1.7f + flake.Turn * 5f)));
        }
    }

    /// <summary>What drifts up the stream.</summary>
    private void DrawMotes()
    {
        if (_flow <= 0.03f)
            return;

        for (var i = 0; i < Motes; i++)
        {
            var up = Fraction(i * 0.618f + (_calm ? 0f : _time * 0.035f) * (1f + i % 5 * 0.12f));
            var y = _size.Y * (1.04f - up * 1.08f);
            var parted = Parted(y);
            var x = _size.X / 2f + Lean(y) + (i * 7919 % 101 / 50f - 1f) * (parted > 1f ? 2f : 5f) + (i % 2 == 0 ? parted : -parted);
            var bright = i % 9 == 0;
            _brush.Dot(x, y, bright ? _white : _own, _flow * (bright ? 0.8f : 0.42f), i % 11 == 0 ? 2 : 1);
        }
    }

    private void DrawSky()
    {
        for (var i = 0; i < _scene.Cells.Length; i++)
        {
            var cell = _scene.Cells[i];
            if (cell.Shown < 0.03f || cell.Born <= 0f)
                continue;

            var (middle, half) = _scene.Frame(i);
            var leaving = i == _scene.Mine && _scene.Stage is WGAwakeningStage.Release or WGAwakeningStage.Fading;
            var lean = i == _scene.Leaning && _scene.Open < 0 && _scene.Stage == WGAwakeningStage.Sky;
            var own = cell.Hot > 0.4f || cell.Near > 0.4f || lean || _scene.Yours(i) || _scene.Stage != WGAwakeningStage.Sky;
            var colour = own ? _own : _pale;
            var alpha = cell.Shown * (1f - _scene.Joined) * (leaving ? _scene.Left : 1f);
            DrawFigure(i, middle, half, colour,
                (0.5f + 0.15f * Math.Max(lean ? 1f : 0f, cell.Near) + 0.1f * cell.Hot) * alpha * Clamp(cell.Born * 2f - 1f), cell.Hot);
            DrawStars(i, cell, colour, leaving);
        }
    }

    private void DrawStars(int path, WGAwakeningCell cell, Color colour, bool leaving)
    {
        var stars = WGAwakeningSky.Stars[path];
        for (var j = 0; j < stars.Length; j++)
        {
            var at = _scene.StarPlace(path, j);
            var shown = Clamp(cell.Born * 3f - stars[j].Depth * 0.5f);
            if (leaving)
                shown *= Clamp(_scene.Left * 4.6f - (4 - stars[j].Depth));
            if (shown <= 0f)
                continue;

            var alpha = cell.Shown * shown;
            if (_scene.Joined > 0f && path == _scene.Mine)
            {
                var way = WGMindState.Ease(_scene.Joined * 1.9f - (4 - stars[j].Depth) * 0.22f);
                var angle = j / (float) stars.Length * MathF.Tau + _time * 0.6f;
                var seat = _scene.Body + new Vector2(MathF.Cos(angle) * 30f, MathF.Sin(angle) * 34f) * (1f - way * 0.2f);
                at = Vector2.Lerp(at, seat, way);
                if (j > 0)
                    alpha *= 1f - Clamp(_scene.Joined * 2.4f - 1.4f);
            }

            if (_scene.Stage == WGAwakeningStage.Done)
                continue;

            if (cell.Hot <= 0.6f)
            {
                DrawStar(at, stars[j].Depth, colour, alpha, false, j + path * 3, Hollow(path, j));
                continue;
            }

            var hot = _scene.Open == path && _scene.Star == j;
            if (_scene.Joined < 0.05f)
                DrawStar(at, stars[j].Depth, hot ? _white : _own, alpha, true, j + path, false);
            DrawSign(path, j, at, hot || _scene.Joined > 0.5f ? _white : _own, alpha);
        }
    }

    /// <summary>Dead Air is a star with nothing in it.</summary>
    private static bool Hollow(int path, int star) => path == WGAwakeningSky.Hush && star == 3;

    private void DrawSign(int path, int star, Vector2 at, Color colour, float alpha)
    {
        if (_system.Sign(path, star) is not { } sign)
            return;

        _brush.Sign(sign, at + Vector2.One, _dark, alpha);
        _brush.Sign(sign, at, colour, alpha);
    }

    private void DrawFigure(int path, Vector2 middle, Vector2 half, Color colour, float alpha, float hot)
    {
        if (alpha <= 0.01f)
            return;

        var stars = WGAwakeningSky.Stars[path];
        Vector2 Place(Vector2 at) => middle + at * half;
        void Join(Vector2 from, Vector2 to, float strength, float gapFrom = 2f, float gapTo = 2f) =>
            DrawLine(Place(from), Place(to), colour, strength, path * 0.2f, gapFrom, gapTo);

        switch (path)
        {
            case WGAwakeningSky.Hush:
                DrawCurve(WGAwakeningSky.Spiral, middle, half, colour, alpha);
                break;
            case WGAwakeningSky.Null:
                Join(stars[0].At, stars[1].At, alpha);
                // A break in the middle, which now and then arcs over.
                Join(stars[1].At, stars[2].At, alpha, 0.36f, 0.64f);
                Join(stars[2].At, stars[3].At, alpha);
                // It forks before it lands.
                Join(stars[1].At, stars[4].At, alpha * 0.8f);
                if (!_calm && MathF.Sin(_time * 7f) * MathF.Sin(_time * 1.7f) > 0.82f)
                {
                    var reach = stars[2].At - stars[1].At;
                    Join(stars[1].At + reach * 0.36f, stars[1].At + reach * 0.64f, alpha * 1.6f);
                }

                break;
            case WGAwakeningSky.Stasis:
                // The last star is the one in the middle.
                var corners = stars.Length - 1;
                for (var i = 0; i < corners; i++)
                {
                    Join(stars[i].At, stars[(i + 1) % corners].At, alpha);
                    Join(stars[i].At, Vector2.Zero, alpha * 0.45f);
                }

                _brush.Dot(middle.X - 1f, middle.Y - 1f, colour, alpha * 1.5f, 2);
                break;
            case WGAwakeningSky.Kinesis:
                foreach (var star in stars)
                {
                    Join(WGAwakeningSky.Palm, star.At, alpha);
                }

                DrawOrbits(Place(WGAwakeningSky.Palm), half.X, colour, alpha, hot);
                break;
            case WGAwakeningSky.Fold:
                DrawCurve(WGAwakeningSky.Eight, middle, half, colour, alpha);
                break;
            case WGAwakeningSky.Echo:
                DrawLids(middle, half, colour, alpha);
                break;
            case WGAwakeningSky.Mend:
                for (var i = 1; i < stars.Length; i++)
                {
                    DrawStitch(Place(stars[i - 1].At), Place(stars[i].At), middle, half, colour, alpha, hot);
                }

                DrawFray(middle, half, colour, alpha * hot);
                break;
        }
    }

    /// <summary>One of Mend's stitches, brightest where it draws the stream together.</summary>
    private void DrawStitch(Vector2 from, Vector2 to, Vector2 middle, Vector2 half, Color colour, float alpha, float hot)
    {
        var steps = (int) ((to - from).Length() / 3f);
        var ring = 14f * hot;
        for (var i = 1; i < steps; i++)
        {
            var at = Vector2.Lerp(from, to, i / (float) steps);
            if ((at - from).Length() < ring || (at - to).Length() < ring)
                continue;

            var held = Math.Abs(at.X - middle.X - Lean(at.Y)) < WGAwakeningSky.Parted((at.Y - middle.Y) / half.Y, hot) * half.X + 3f;
            _brush.Dot(at.X, at.Y, held ? _white : colour, held ? alpha * 1.7f : alpha);
        }
    }

    /// <summary>The light that still gets out where Mend hasn't closed the stream yet, opened.</summary>
    private void DrawFray(Vector2 middle, Vector2 half, Color colour, float alpha)
    {
        if (alpha <= 0.02f)
            return;

        for (var i = 0; i < Frays; i++)
        {
            var down = Fraction(i * 0.618f + (_calm ? 0f : _time * 0.05f) * (1f + i % 4 * 0.2f));
            var y = -0.18f + down * 1.22f;
            var far = i * 7919 % 101 / 101f;
            var away = WGAwakeningSky.Parted(y, 1f) + far * far * 0.24f * (0.4f + down);
            var at = middle + new Vector2(i % 2 == 0 ? away : -away, y) * half;
            var shown = alpha * MathF.Sin(down * MathF.PI) * (1f - far * 0.6f);
            _brush.Dot(at.X + Lean(at.Y), at.Y, i % 5 == 0 ? _white : colour, shown * 1.3f);
        }
    }

    /// <summary>Three orbits round Kinesis's heart, each with one bright traveller.</summary>
    private void DrawOrbits(Vector2 heart, float half, Color colour, float alpha, float hot)
    {
        for (var ring = 0; ring < 3; ring++)
        {
            var turn = ring * 1.05f + 0.3f;
            var (sin, cos) = MathF.SinCos(turn);
            Vector2 On(float angle)
            {
                var x = MathF.Cos(angle) * 0.62f;
                var y = MathF.Sin(angle) * 0.2f;
                return heart + new Vector2(x * cos - y * sin, x * sin + y * cos) * half;
            }

            for (var i = 0; i < 46; i++)
            {
                var at = On(i / 46f * MathF.Tau);
                _brush.Dot(at.X, at.Y, colour, alpha * 0.55f);
            }

            var traveller = On((_calm ? 1f : _time * (1.1f + ring * 0.3f)) + ring * 2f);
            _brush.Dot(traveller.X, traveller.Y, _white, alpha * 2.4f, hot > 0.5f ? 2 : 1);
        }
    }

    /// <summary>Echo's eye: two lids, each with its own echoes, and the ring of an iris.</summary>
    private void DrawLids(Vector2 middle, Vector2 half, Color colour, float alpha)
    {
        foreach (var way in new[] { 1f, -1f })
        {
            DrawCurve(WGAwakeningSky.Lid, middle, half * new Vector2(1f, way), colour, alpha);
            for (var ring = 1; ring < 4; ring++)
            {
                DrawCurve(WGAwakeningSky.Lid, middle + new Vector2(0f, way * 0.2f * ring * half.Y), half * new Vector2(1f - ring * 0.1f, way),
                    colour, alpha * (0.62f - ring * 0.15f), 1f + ring * 0.5f);
            }
        }

        var iris = Math.Max(9f, half.X * 0.3f);
        for (var i = 0; i < 26; i++)
        {
            var (sin, cos) = MathF.SinCos(i / 26f * MathF.Tau + (_calm ? 0f : _time * 0.3f));
            _brush.Dot(middle.X + cos * iris, middle.Y + sin * iris, colour, alpha);
        }
    }

    /// <summary>A dotted line with a light running along it, left out between two points if it has a gap.</summary>
    private void DrawLine(Vector2 from, Vector2 to, Color colour, float alpha, float phase, float gapFrom = 2f, float gapTo = 2f)
    {
        var steps = (int) ((to - from).Length() / 3f);
        for (var i = 1; i < steps; i++)
        {
            var t = i / (float) steps;
            if (t > gapFrom && t < gapTo)
                continue;

            var at = Vector2.Lerp(from, to, t);
            var bright = !_calm && Fraction(t - _time * 0.35f - phase) < 0.1f;
            _brush.Dot(at.X, at.Y, bright ? _white : colour, bright ? alpha * 2f : alpha);
        }
    }

    private void DrawCurve(Vector2[] points, Vector2 middle, Vector2 half, Color colour, float alpha, float every = 1f)
    {
        var all = 0f;
        for (var i = 1; i < points.Length; i++)
        {
            all += ((points[i] - points[i - 1]) * half).Length();
        }

        var gone = 0f;
        var next = 0f;
        for (var i = 1; i < points.Length; i++)
        {
            var from = middle + points[i - 1] * half;
            var to = middle + points[i] * half;
            var far = (to - from).Length();
            while (next <= gone + far)
            {
                var at = far > 0f ? Vector2.Lerp(from, to, (next - gone) / far) : from;
                var bright = !_calm && Fraction(next / Math.Max(1f, all) - _time * 0.12f) < 0.05f;
                _brush.Dot(at.X, at.Y, bright ? _white : colour, bright ? alpha * 2f : alpha);
                next += 3f * every;
            }

            gone += far;
        }
    }

    /// <summary>A star is an atom: as many electrons as it is deep. Opened, it is a ring round its power's sign.</summary>
    private void DrawStar(Vector2 at, int depth, Color colour, float alpha, bool open, int seed, bool hollow)
    {
        var (x, y) = (at.X, at.Y);
        if (open)
        {
            for (var i = 0; i < 24; i++)
            {
                var (sin, cos) = MathF.SinCos(i / 24f * MathF.Tau + (_calm ? 0f : _time * 0.25f) * (seed % 2 == 1 ? 1f : -1f));
                _brush.Dot(x + cos * 14f, y + sin * 14f, colour, alpha * 0.6f);
            }
        }
        else if (hollow)
        {
            for (var i = 0; i < 10; i++)
            {
                var (sin, cos) = MathF.SinCos(i / 10f * MathF.Tau);
                _brush.Dot(x + cos * 3.4f, y + sin * 3.4f, _white, alpha);
            }
        }
        else
        {
            var twinkle = alpha * (_calm ? 0.9f : 0.8f + 0.2f * MathF.Sin(_time * 2.1f + seed * 1.9f));
            _brush.Dot(x - 1f, y - 1f, _white, twinkle, 3);
            for (var side = -1; side <= 1; side++)
            {
                _brush.Dot(x - 2f, y + side, colour, twinkle * 0.75f);
                _brush.Dot(x + 2f, y + side, colour, twinkle * 0.75f);
                _brush.Dot(x + side, y - 2f, colour, twinkle * 0.75f);
                _brush.Dot(x + side, y + 2f, colour, twinkle * 0.75f);
            }

            var reach = 4 + depth;
            for (var k = 3; k <= reach; k++)
            {
                var ray = twinkle * (1f - (k - 1f) / (reach + 1f)) * 0.8f;
                _brush.Dot(x - k, y, colour, ray);
                _brush.Dot(x + k, y, colour, ray);
                _brush.Dot(x, y - k, colour, ray);
                _brush.Dot(x, y + k, colour, ray);
            }
        }

        var orbit = open ? 14f : 7f + depth * 0.8f;
        for (var i = 0; i < depth; i++)
        {
            var (sin, cos) = MathF.SinCos((_calm ? 0f : _time * (0.9f + seed % 3 * 0.2f)) + i / (float) depth * MathF.Tau + seed);
            _brush.Dot(x + cos * orbit, y + sin * orbit * (open ? 1f : 0.62f), open ? _white : colour, alpha, open ? 2 : 1);
        }
    }

    /// <summary>A thread from the body to each answer, with a star where the words begin.</summary>
    private void DrawAnswers()
    {
        if (_scene.Asking is not { } question)
            return;

        var body = _scene.Body;
        for (var i = 0; i < question.Answers.Count; i++)
        {
            var at = _scene.AnswerAt(i);
            var hot = _scene.HotAnswer == i;
            DrawLine(body + new Vector2(MathF.Sign(at.X - body.X) * 20f, MathF.Sign(at.Y - body.Y) * 8f), at, _own, hot ? 0.75f : 0.24f, i * 0.25f);
            DrawStar(at, hot ? 3 : 1, hot ? _own : _pale, hot ? 1f : 0.8f, false, i, false);
        }
    }

    /// <summary>The first power, awake and going round the Esper.</summary>
    private void DrawFirst()
    {
        if (_scene.Stage != WGAwakeningStage.Done || _scene.Mine < 0)
            return;

        var body = _scene.Body;
        for (var i = 0; i < 70; i++)
        {
            var (s, c) = MathF.SinCos(i / 70f * MathF.Tau);
            _brush.Dot(body.X + c * 56f, body.Y + s * 44f, _own, 0.4f);
        }

        var (sin, cos) = MathF.SinCos(_calm ? -0.6f : _time * 0.35f - 1.2f);
        var at = body + new Vector2(cos * 56f, sin * 44f);
        DrawStar(at, 1, _own, 1f, true, 1, false);
        DrawSign(_scene.Mine, 0, at, _white, 1f);
    }

    private void DrawLights()
    {
        for (var i = 0; i < _scene.Lights.Count; i++)
        {
            var light = _scene.Lights[i];
            var way = WGMindState.Ease(light.Flown);
            var at = Vector2.Lerp(light.From, light.To, way);
            at += new Vector2(_calm ? 0f : MathF.Sin(_time * 0.5f + i * 2f) * 2f, -MathF.Sin(way * 3.1f) * 18f);
            var alpha = 0.95f;
            if (light.Going && _scene.Leaning is var lean and >= 0)
            {
                at = Vector2.Lerp(at, _scene.StarPlace(lean, i % WGAwakeningSky.Stars[lean].Length), WGMindState.Ease(light.Gone));
                alpha = 1f - Clamp(light.Gone * 3f - 2.6f);
            }

            DrawStar(at, 1, light.Going ? _white : _own, alpha, false, i, false);
        }
    }

    private void DrawSparks()
    {
        foreach (var spark in _scene.Sparks)
        {
            for (var k = 0; k < 5; k++)
            {
                _brush.Dot(spark.At.X, spark.At.Y + k * 2f, k == 0 ? _white : _own, spark.Alpha * (1f - k * 0.2f), k == 0 ? 2 : 1);
            }
        }
    }

    /// <summary>The lids: two curves that meet, over whatever is behind them.</summary>
    private void DrawLids()
    {
        if (_scene.Flash > 0f)
            _brush.Box(0f, 0f, _size.X, _size.Y, WGMindBrush.Ink(Pain), _scene.Flash * 0.5f);

        var open = _scene.Eyes;
        if (open >= 0.995f)
            return;

        if (open <= 0.002f)
        {
            _brush.Box(-1f, -1f, _size.X + 2f, _size.Y + 2f, _dark);
            return;
        }

        var rim = WGMindBrush.Ink(Rim);
        var middle = _size / 2f;
        for (var x = 0; x < _size.X; x++)
        {
            var u = (x - middle.X) / middle.X;
            var gap = open * 2.7f * middle.Y * (1f - 0.55f * MathF.Pow(Math.Abs(u), 2.4f)) * (open < 0.5f ? 0.6f + open * 0.8f : 1f);
            var sag = (1f - open) * 10f * (1f - u * u);
            var top = MathF.Floor(middle.Y - gap + sag);
            var bottom = MathF.Floor(middle.Y + gap + sag);
            _brush.Box(x, -1f, 1f, top + 1f, _dark);
            _brush.Box(x, bottom, 1f, _size.Y - bottom + 1f, _dark);
            _brush.Box(x, top - 2f, 1f, 2f, rim);
            _brush.Box(x, bottom, 1f, 2f, rim);
            _brush.Box(x, top, 1f, 6f, _dark, 0.7f);
            _brush.Box(x, top + 6f, 1f, 6f, _dark, 0.45f);
            _brush.Box(x, bottom - 5f, 1f, 5f, _dark, 0.45f);
        }
    }

    private static float Clamp(float value) => Math.Clamp(value, 0f, 1f);

    private static float Fraction(float value) => value - MathF.Floor(value);
}
