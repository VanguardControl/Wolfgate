using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Client.Lobby;
using Content.Shared._WG.Cathedral.Faces;
using Content.Shared._WG.RoundSetup;
using Content.Shared.Preferences;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._WG.Cathedral.Faces;

/// <summary>Shows a portrait of somebody the Shard knows by sight.</summary>
public sealed class WGPortraitBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private WGPortraitWindow? _window;

    /// <inheritdoc/>
    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<WGPortraitWindow>();
        if (State is WGPortraitState state)
            _window.Show(state);
    }

    /// <inheritdoc/>
    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is WGPortraitState portrait)
            _window?.Show(portrait);
    }
}

/// <summary>A head and shoulders in a dark frame, in the Shard's own colour, and under it what they are called.</summary>
public sealed class WGPortraitWindow : DefaultWindow
{
    private static readonly Vector2 Canvas = new(224, 208);
    private static readonly Color Gilt = Color.FromHex("#5b5236"), Ground = Color.FromHex("#1a1422"), Tint = Color.FromHex("#c6b2de");

    private readonly PanelContainer _frame;
    private readonly Label _name = new() { HorizontalAlignment = HAlignment.Center, FontColorOverride = Color.FromHex("#d8b48c"), Margin = new Thickness(0, 6, 0, 2) };

    public WGPortraitWindow()
    {
        Title = Loc.GetString("wg-cathedral-portrait-title");
        Resizable = false;
        _frame = new PanelContainer
        {
            HorizontalAlignment = HAlignment.Center,
            PanelOverride = new StyleBoxFlat { BackgroundColor = Ground, BorderColor = Gilt, BorderThickness = new Thickness(8) },
        };
        ContentsContainer.AddChild(new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(10), Children = { _frame, _name } });
    }

    /// <summary>Puts somebody in the frame.</summary>
    public void Show(WGPortraitState state)
    {
        _frame.RemoveAllChildren();
        _name.Text = state.Masked ? Loc.GetString("wg-cathedral-portrait-masked")
            : state.Name.Length == 0 ? Loc.GetString("wg-cathedral-portrait-nameless")
            : Loc.GetString("wg-cathedral-portrait-plate", ("name", state.Name));
        // Nothing below the shoulders is in the picture.
        var canvas = new Control { SetSize = Canvas, RectClipContent = true };
        if (state.Look is { } look)
            canvas.AddChild(new Sitter(look) { Modulate = Tint });
        _frame.AddChild(canvas);
    }

    /// <summary>Somebody as they made themselves. Their body exists only as long as the picture is looked at.</summary>
    private sealed class Sitter : BodyRigSpriteView
    {
        /// <summary>Pixels to one of theirs, and how far down the head is brought.</summary>
        private const float Times = 9f, Down = 40f;

        private readonly WGCrewPortrait _look;
        private EntityUid? _body;

        public Sitter(WGCrewPortrait look)
        {
            _look = look;
            SetSize = new Vector2(32f * Times);
            Scale = new Vector2(Times);
            Stretch = StretchMode.None;
            OverrideDirection = Direction.South;
            MouseFilter = MouseFilterMode.Ignore;
            HorizontalAlignment = HAlignment.Center;
            VerticalAlignment = VAlignment.Top;
            var beside = (Canvas.X - 32f * Times) / 2f;
            Margin = new Thickness(beside, Down - 32f, beside, 0);
        }

        protected override void EnteredTree()
        {
            base.EnteredTree();
            var profile = HumanoidCharacterProfile.DefaultWithSpecies(_look.Species).WithSex(_look.Sex).WithCharacterAppearance(_look.Appearance).WithBodyRig(_look.BodyRig);
            _body = UserInterfaceManager.GetUIController<LobbyUIController>().LoadProfileEntity(profile, null, false);
            SetEntity(_body);
        }

        protected override void ExitedTree()
        {
            SetEntity((EntityUid?) null);
            IoCManager.Resolve<IEntityManager>().DeleteEntity(_body);
            _body = null;
            base.ExitedTree();
        }
    }
}
