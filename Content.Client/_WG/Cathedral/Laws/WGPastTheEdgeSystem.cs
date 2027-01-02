using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Client._Shitmed.UserInterface.Systems.Targeting.Widgets;
using Content.Client._WG.Planets;
using Content.Client._WG.Stylesheets;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Screens;
using Content.Client.UserInterface.Systems.Actions.Widgets;
using Content.Client.UserInterface.Systems.Alerts.Widgets;
using Content.Client.UserInterface.Systems.Chat;
using Content.Client.UserInterface.Systems.Hotbar.Widgets;
using Content.Client.UserInterface.Systems.Inventory.Widgets;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using Content.Shared._WG.Cathedral.Land;
using Content.Shared._WG.Cathedral.Laws;
using Content.Shared._WG.CCVar;
using Content.Shared.Chat;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.Cathedral.Laws;

/// <summary>On the Shard: what is said off the screen, written small at the edge it comes from.</summary>
public sealed partial class WGPastTheEdgeSystem : EntitySystem
{
    /// <summary>Seconds for which words stay there.</summary>
    public const float Stays = 4f;

    /// <summary>The most letters that are shown of a line, and the most lines at once.</summary>
    private const int Letters = 48, Most = 6;

    /// <summary>The voice of somebody who isn't there.</summary>
    private static readonly SoundSpecifier Voice = new SoundPathSpecifier("/Audio/Voice/Talk/speak_1.ogg",
        AudioParams.Default.WithVolume(-6f).WithPitchScale(0.9f).WithMaxDistance(24f).WithReferenceDistance(4f));

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGPlanetTimepieceHudSystem _timepiece = default!;

    /// <summary>Something that was said: by somebody, or by nobody at a place. Start is in real time.</summary>
    public readonly record struct Words(string Text, EntityUid? Who, MapCoordinates At, TimeSpan Start);

    public readonly List<Words> Said = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGFarWordsEvent>(OnWords);
        _ui.GetUIController<ChatUIController>().MessageAdded += OnHeard;
        _overlays.AddOverlay(new WGPastTheEdgeOverlay(this));
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _ui.GetUIController<ChatUIController>().MessageAdded -= OnHeard;
        _overlays.RemoveOverlay<WGPastTheEdgeOverlay>();
    }

    private void OnHeard(ChatMessage message)
    {
        if (message.Channel != ChatChannel.Local || !TryGetEntity(message.SenderEntity, out var who) || who == _player.LocalEntity
            || !HasComp<WGCathedralLayerComponent>(Transform(who.Value).MapUid))
            return;

        Add(message.Message, who, _transform.GetMapCoordinates(who.Value));
    }

    private void OnWords(WGFarWordsEvent args)
    {
        var at = GetCoordinates(args.At);
        if (!at.IsValid(EntityManager))
            return;

        Add(args.Words, null, _transform.ToMapCoordinates(at));
        _audio.PlayStatic(Voice, Filter.Local(), at, false);
    }

    private void Add(string text, EntityUid? who, MapCoordinates at)
    {
        var now = _timing.RealTime;
        Said.RemoveAll(words => (now - words.Start).TotalSeconds > Stays || who != null && words.Who == who);
        if (Said.Count == Most)
            Said.RemoveAt(0);
        Said.Add(new Words(text.Length > Letters ? text[..(Letters - 1)].TrimEnd() + "\u2026" : text, who, at, now));
    }

    /// <summary>Where something was said, or whoever said it is by now.</summary>
    public bool TryWhere(Words words, [NotNullWhen(true)] out MapCoordinates? at)
    {
        at = words.Who is not { } who ? words.At : TerminatingOrDeleted(who) ? null : _transform.GetMapCoordinates(who);
        return at != null;
    }

    /// <summary>What of the HUD lies over the game, in pixels of the screen, with some room round each.</summary>
    public void Covers(List<UIBox2> covers, float room)
    {
        covers.Clear();
        if (_ui.ActiveScreen is not { } screen)
            return;

        foreach (var control in new Control?[]
                 {
                     (screen as InGameScreen)?.ChatBox, screen.GetWidget<GameTopMenuBar>(), screen.GetWidget<ActionsBar>(), screen.GetWidget<AlertsUI>(),
                     screen.GetWidget<TargetingControl>(), screen.GetWidget<InventoryGui>(), screen.GetWidget<HotbarGui>()?.HandContainer.Parent, _timepiece.Hud,
                 })
        {
            if (control is not { VisibleInTree: true, PixelWidth: > 0, PixelHeight: > 0 })
                continue;

            var box = control.GlobalPixelRect;
            covers.Add(new UIBox2(box.Left - room, box.Top - room, box.Right + room, box.Bottom + room));
        }
    }
}

/// <summary>Writes it there.</summary>
public sealed partial class WGPastTheEdgeOverlay : Overlay
{
    /// <summary>Pixels it keeps from the edge, and the seconds in which it goes at the end.</summary>
    private const float Margin = 6f, Goes = 0.8f;

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eyes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private readonly WGPastTheEdgeSystem _edge;
    private readonly Font _font;
    private readonly List<UIBox2> _covers = new();

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public WGPastTheEdgeOverlay(WGPastTheEdgeSystem edge)
    {
        IoCManager.InjectDependencies(this);
        _edge = edge;
        _font = _resources.NotoStack(variation: "Bold", size: 10);
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args) => _edge.Said.Count > 0 && args.Viewport.Eye != null;

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Viewport.Eye is not { } eye)
            return;

        var scale = _ui.RootControl.UIScale;
        var colour = WolfgateSkins.Get(_cfg.GetCVar(WolfgateCVars.UiStyle)).Text;
        var centre = eye.Position.Position;
        var half = args.WorldBounds.Box.Size / 2f;
        var now = _timing.RealTime;
        var bounds = args.ViewportBounds;
        var view = new UIBox2(bounds.Left + Margin, bounds.Top + Margin, bounds.Right - Margin, bounds.Bottom - Margin);
        _edge.Covers(_covers, Margin);
        foreach (var words in _edge.Said)
        {
            var age = (float) (now - words.Start).TotalSeconds;
            if (age >= WGPastTheEdgeSystem.Stays || !_edge.TryWhere(words, out var at) || at.Value.MapId != args.MapId)
                continue;

            // As it lies on the screen. What somebody says who is on it stands over their head already.
            var off = eye.Rotation.RotateVec(at.Value.Position - centre);
            var past = Math.Max(Math.Abs(off.X) / half.X, Math.Abs(off.Y) / half.Y);
            if (past > 1f)
                off /= past;
            else if (words.Who != null)
                continue;

            var size = args.ScreenHandle.GetDimensions(_font, words.Text, scale);
            var wanted = Vector2.Clamp(_eyes.WorldToScreen(centre + (-eye.Rotation).RotateVec(off)) - size * new Vector2(0.5f, 1f), view.TopLeft, Vector2.Max(view.TopLeft, view.BottomRight - size));
            var spot = Free(wanted, size, view, _covers).Rounded();
            _covers.Add(UIBox2.FromDimensions(spot, size));
            var alpha = Math.Clamp((WGPastTheEdgeSystem.Stays - age) / Goes, 0f, 1f);
            args.ScreenHandle.DrawString(_font, spot + Vector2.One, words.Text, scale, Color.Black.WithAlpha(alpha));
            args.ScreenHandle.DrawString(_font, spot, words.Text, scale, colour.WithAlpha(alpha));
        }
    }

    /// <summary>The place nearest to the wanted one where a box of this size lies inside the view and behind none of the covers. Without one it stays where it is wanted.</summary>
    public static Vector2 Free(Vector2 wanted, Vector2 size, UIBox2 view, List<UIBox2> covers)
    {
        var (best, least) = (wanted, float.MaxValue);
        // Where it is wanted, or along either side of a cover.
        for (var i = -1; i < covers.Count * 2; i++)
        {
            var x = i < 0 ? wanted.X : i % 2 == 0 ? covers[i / 2].Left - size.X : covers[i / 2].Right;
            if (x < view.Left || x + size.X > view.Right)
                continue;

            for (var j = -1; j < covers.Count * 2; j++)
            {
                var at = new Vector2(x, j < 0 ? wanted.Y : j % 2 == 0 ? covers[j / 2].Top - size.Y : covers[j / 2].Bottom);
                var distance = (at - wanted).LengthSquared();
                if (distance >= least || at.Y < view.Top || at.Y + size.Y > view.Bottom || IsBehind(at, size, covers))
                    continue;

                (best, least) = (at, distance);
            }
        }

        return best;
    }

    private static bool IsBehind(Vector2 at, Vector2 size, List<UIBox2> covers)
    {
        foreach (var cover in covers)
        {
            if (at.X < cover.Right && at.X + size.X > cover.Left && at.Y < cover.Bottom && at.Y + size.Y > cover.Top)
                return true;
        }

        return false;
    }
}
