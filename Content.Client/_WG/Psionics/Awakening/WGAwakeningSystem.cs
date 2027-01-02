using System.Linq;
using System.Numerics;
using Content.Client._WG.Psionics.Mind;
using Content.Client._WG.Psionics.Wheel;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._WG.Psionics;
using Content.Shared._WG.Psionics.Progression;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Stunnable;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Psionics.Awakening;

/// <summary>
/// Puts an Esper's awakening in front of them: closes their eyes on the room, runs the scene and gives everything back.
/// Pain ends it at once. Players who turned <see cref="WGPsionicsCVars.Mind"/> off get the plain window instead.
/// </summary>
public sealed partial class WGAwakeningSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private WGPsionicMindSystem _mind = default!;
    [Dependency] private WGPsionicWheelSystem _wheel = default!;

    private static readonly SoundSpecifier Heart = new SoundPathSpecifier("/Audio/_WG/Psionics/Awakening/heart.ogg");
    private static readonly SoundSpecifier Chime = new SoundPathSpecifier("/Audio/_WG/Psionics/Awakening/star.ogg");

    /// <summary>How much higher each star rings than the first.</summary>
    private static readonly float[] Pitches = { 1f, 1.122f, 1.335f, 1.498f, 1.682f, 2f, 2.245f };

    /// <summary>Damage at once that pulls an Esper out of it. Bleeding and the like come in smaller sips.</summary>
    private const float Startling = 3f;

    /// <summary>What is said on these doesn't concern somebody with their eyes shut.</summary>
    private const ChatChannel Distant = ChatChannel.Radio | ChatChannel.OOC | ChatChannel.DiscordOOC;

    /// <summary>How long the chat stays once somebody has spoken.</summary>
    private const float HeardSeconds = 8f;

    private readonly WGMindCurtain _curtain = new();
    private WGAwakeningOverlay _overlay = default!;
    private WGAwakeningView? _view;
    private InGameScreen? _screen;
    private EntityUid _owner;
    private Matrix3x2 _toWorld = Matrix3x2.Identity;
    private float _harm;
    private bool _psion;
    private bool _window;
    private Color _chatWas;
    private float _chatShown = 1f;
    private float _heard;

    /// <summary>The scene that is playing, if one is.</summary>
    public WGAwakeningScene? Scene { get; private set; }

    /// <summary>Whether the chat can be seen, and clicked.</summary>
    public bool Listening => _chatShown > 0.4f;

    /// <summary>The colour drawn for what is the Esper's own.</summary>
    public Color Tint => _wheel.LocalPsion()?.Colour ?? WGPsionics.FieldBlue;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new WGAwakeningOverlay(this);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _window = false;
        LetGo();
    }

    /// <summary>
    /// Starts a scene. Null when this is no moment for it: the player wants the plain window, has no body to close the
    /// eyes of, or is looking through somebody else's.
    /// </summary>
    public WGAwakeningScene? Start()
    {
        return _cfg.GetCVar(WGPsionicsCVars.Mind) ? Open() : null;
    }

    /// <summary>Plays the scene for the local player alone, answering for the server. False when this is no moment for it.</summary>
    public bool Rehearse(WGPsionicChoiceState state, int question)
    {
        if (Open() is not { } scene)
            return false;

        var rehearsal = new WGAwakeningRehearsal(state, WGPsionicAwakening.Questions(_proto));
        scene.OnSay += message =>
        {
            if (rehearsal.Answer(message))
                scene.Set(rehearsal.State);
        };
        scene.Set(rehearsal.State);
        if (question >= 0)
            scene.Skip(question);
        return true;
    }

    private WGAwakeningScene? Open()
    {
        if (_ui.ActiveScreen is not InGameScreen screen || screen.GetWidget<MainViewport>() == null
            || _player.LocalEntity is not { } local || !TryComp(local, out EyeComponent? eye) || _eye.CurrentEye != eye.Eye)
            return null;

        LetGo();
        _mind.Wake();
        _window = _wheel.PutWindowAway();
        _psion = false;
        _owner = local;
        _screen = screen;
        _harm = CompOrNull<DamageableComponent>(local)?.TotalDamage.Float() ?? 0f;
        var scene = new WGAwakeningScene(WGPsionicAwakening.Questions(_proto)) { Calm = _cfg.GetCVar(CCVars.ReducedMotion) };
        scene.OnSound += Sound;
        Scene = scene;
        _view = new WGAwakeningView(this, scene, screen);
        screen.AddChild(_view);
        _curtain.Gather(screen, _view);
        _curtain.GatherGauges(_ui.PopupRoot);
        _chatWas = screen.ChatBox.Modulate;
        _chatShown = 1f;
        _heard = 0f;
        _ui.GetUIController<ChatUIController>().MessageAdded += Hear;
        _overlays.AddOverlay(_overlay);
        return scene;
    }

    /// <summary>Escape: one step back, and out of it from anywhere else. False when nothing is playing.</summary>
    public bool OpenOnEscape()
    {
        if (Scene is not { } scene)
            return false;

        scene.Escape();
        return true;
    }

    /// <summary>Everything back as it was, at once.</summary>
    private void LetGo()
    {
        var scene = Scene;
        Scene = null;
        _curtain.Restore();
        if (_view != null && _screen != null)
        {
            _screen.ChatBox.Modulate = _chatWas;
            _ui.GetUIController<ChatUIController>().MessageAdded -= Hear;
        }

        _view?.Orphan();
        _view = null;
        _screen = null;
        _overlays.RemoveOverlay(_overlay);
        scene?.Drop();
        if (!_window)
            return;

        _window = false;
        _wheel.BringWindowBack();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (Scene is not { } scene)
            return;

        // Whoever has only just become a psion may be asked before the client has heard of it.
        var psion = _wheel.LocalPsion() != null;
        if (_owner != _player.LocalEntity || _ui.ActiveScreen != _screen || _psion && !psion
            || !TryComp(_owner, out EyeComponent? eye) || _eye.CurrentEye != eye.Eye)
        {
            LetGo();
            return;
        }

        _psion = psion;
        var harm = CompOrNull<DamageableComponent>(_owner)?.TotalDamage.Float() ?? 0f;
        if (harm - _harm >= Startling || HasComp<StunnedComponent>(_owner))
            scene.Wake(true);
        _harm = harm;

        scene.Step(Math.Min(frameTime, 0.1f));
        _curtain.Set(scene.Inside ? 0f : scene.Eyes);
        Listen(frameTime, scene);
        if (scene.Finished)
            LetGo();
    }

    /// <summary>
    /// The chat goes quiet behind closed eyes where it lies over the picture, and comes back while somebody near is
    /// speaking or the player is typing.
    /// </summary>
    private void Listen(float seconds, WGAwakeningScene scene)
    {
        if (_screen is not { } screen || _view is not { } view)
            return;

        _heard -= seconds;
        var chat = screen.ChatBox;
        var shown = !scene.Inside || _heard > 0f || chat.ChatInput.Input.HasKeyboardFocus() || !chat.GlobalRect.Intersects(view.GlobalRect);
        _chatShown = Math.Clamp(_chatShown + seconds * (shown ? 4f : -1.6f), 0f, 1f);
        chat.Modulate = _chatWas.WithAlpha(_chatWas.A * _chatShown);
    }

    private void Hear(ChatMessage message)
    {
        if ((message.Channel & Distant) == 0 && Scene is { Settling: false })
            _heard = HeardSeconds;
    }

    private void Sound(int star)
    {
        if (star < 0)
        {
            _audio.PlayGlobal(Heart, Filter.Local(), false, AudioParams.Default.WithVolume(-4f));
            return;
        }

        _audio.PlayGlobal(Chime, Filter.Local(), false, AudioParams.Default.WithVolume(-11f).WithPitchScale(Pitches[star % Pitches.Length]));
    }

    // Between the picture's own pixels and the screen.

    /// <summary>
    /// The game draws more than a window shows. Settles which part of it is the picture, in whole game pixels, and returns
    /// where that begins.
    /// </summary>
    internal Vector2 Framed(Vector2 whole, Matrix3x2 toWorld)
    {
        var corner = _eye.WorldToScreen(Vector2.Transform(Vector2.Zero, toWorld));
        var scale = (_eye.WorldToScreen(Vector2.Transform(whole, toWorld)) - corner) / whole;
        var from = Vector2.Zero;
        var to = whole;
        if (_screen?.GetWidget<MainViewport>()?.Viewport.GlobalPixelRect is { } seen && scale is { X: > 0.1f, Y: > 0.1f })
        {
            from = Vector2.Clamp(((Vector2) seen.TopLeft - corner) / scale - new Vector2(0.01f), Vector2.Zero, whole);
            to = Vector2.Clamp(((Vector2) seen.BottomRight - corner) / scale + new Vector2(0.01f), Vector2.Zero, whole);
            from = new Vector2(MathF.Ceiling(from.X), MathF.Ceiling(from.Y));
            to = new Vector2(MathF.Floor(to.X), MathF.Floor(to.Y));
        }

        if (to.X - from.X < 100f || to.Y - from.Y < 100f)
            (from, to) = (Vector2.Zero, whole);

        _toWorld = Matrix3x2.CreateTranslation(from) * toWorld;
        Scene?.Framed(to - from);
        return from;
    }

    /// <summary>Where the picture's corner is on a control, and how much larger than its own pixels it is shown.</summary>
    internal (Vector2 Origin, float Scale) Place(Control control)
    {
        if (Scene is not { } scene)
            return (Vector2.Zero, 1f);

        var corner = _eye.WorldToScreen(Vector2.Transform(Vector2.Zero, _toWorld)) / control.UIScale;
        var opposite = _eye.WorldToScreen(Vector2.Transform(scene.Size, _toWorld)) / control.UIScale;
        var scale = (opposite.X - corner.X) / scene.Size.X;
        return scale is > 0.1f and < 20f ? (corner - control.GlobalPosition, scale) : (Vector2.Zero, control.Size.X / scene.Size.X);
    }

    // The words that come from elsewhere in the game.

    /// <summary>A line with everything in it filled in.</summary>
    internal string Line(WGAwakeningLine line)
    {
        return Loc.GetString(line.Key, line.Args.Select(arg => (arg.Item1, arg.Item2 switch
        {
            WGAwakeningPath path => Path(path.Path),
            WGAwakeningPower power => Loc.GetString(_proto.Index<WGPsionicPowerPrototype>(power.Power).Name),
            WGAwakeningLine inner => Line(inner),
            var other => other,
        })).ToArray());
    }

    internal string Path(int path) => Loc.GetString(_proto.Index(WGAwakeningSky.Order[path]).Name);

    /// <summary>The power a star stands for: the safe one in its place while powers that stop whole ships are off.</summary>
    internal ProtoId<WGPsionicPowerPrototype> Power(int path, int star)
    {
        var id = WGAwakeningSky.Stars[path][star].Power;
        return Scene is { Given.ShipScale: false } && _proto.Index(id) is { ShipScale: true, SafeVariant: { } safe } ? safe : id;
    }

    internal string Name(int path, int star) => Loc.GetString(_proto.Index(Power(path, star)).Name);

    internal Texture? Sign(int path, int star) => _mind.Sign(_proto.Index(Power(path, star)));
}
