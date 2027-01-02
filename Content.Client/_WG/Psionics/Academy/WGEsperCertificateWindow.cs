using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Client._WG.FontAwesome;
using Content.Client.Lobby;
using Content.Shared._WG.Psionics.Academy;
using Content.Shared.Inventory;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Psionics.Academy;

/// <summary>An open certificate. The leather is its frame: it is dragged by it, and closed from its corner.</summary>
public sealed class WGEsperCertificateWindow : BaseWindow
{
    private readonly LayoutContainer _layers = new();
    private readonly WGEsperCertificatePage _page = new();
    private readonly WGEsperCertificateEntry _entry = new() { Visible = false };
    private readonly Label _close = WGFontAwesome.Label("xmark", 9);
    private WGEsperPhotograph? _photograph;

    /// <summary>Raised with what a Handler wrote in it.</summary>
    public event Action<string>? OnWritten;

    public WGEsperCertificateWindow()
    {
        SetSize = MinSize = WGEsperCertificatePage.Whole;
        Resizable = false;
        MouseFilter = MouseFilterMode.Stop;
        AddChild(_layers);
        _layers.AddChild(_page);
        _layers.AddChild(_entry);
        LayoutContainer.SetPosition(_entry, WGEsperCertificateEntry.Place.TopLeft);
        _entry.OnWritten += text => OnWritten?.Invoke(text);

        _close.FontColorOverride = Color.FromHex("#CEBBFA").WithAlpha(0.8f);
        _close.MouseFilter = MouseFilterMode.Stop;
        _close.ToolTip = Loc.GetString("wg-esper-card-close");
        _close.OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.UIClick)
                return;

            args.Handle();
            Close();
        };
        _layers.AddChild(_close);
        LayoutContainer.SetPosition(_close, new Vector2(WGEsperCertificatePage.Whole.X - 15, 1));
    }

    /// <summary>Lays a card open, for somebody to read or for a Handler to write in. It is the same card for as long as it lies open.</summary>
    public void Show(WGEsperCertificateState page, bool writing)
    {
        _page.Certificate = page;
        _page.Writing = writing;
        _entry.Visible = page.Certificate != WGEsperCertificate.None;
        _entry.Show(page.Entry, writing);
        if (page.Portrait == null || _photograph != null)
            return;

        _photograph = new WGEsperPhotograph(page.Portrait, page.Certificate);
        _layers.AddChild(_photograph);
        LayoutContainer.SetPosition(_photograph, WGEsperCertificatePage.Photograph.TopLeft);
    }

    protected override DragMode GetDragModeFor(Vector2 relativeMousePos)
    {
        return DragMode.Move;
    }
}

/// <summary>Somebody's head and shoulders, in the suit that goes with their certificate. The doll only exists while it can be seen.</summary>
public sealed class WGEsperPhotograph : Control
{
    private const float Pixel = 7;
    private const float Sheet = 64 * Pixel;

    /// <summary>How far below the middle of the frame the middle of a body is, in its own pixels.</summary>
    private const float Down = 7.6f;

    private readonly WGEsperPortrait _portrait;
    private readonly WGEsperCertificate _certificate;
    private readonly BodyRigSpriteView _view;
    private EntityUid? _sitter;

    public WGEsperPhotograph(WGEsperPortrait portrait, WGEsperCertificate certificate)
    {
        _portrait = portrait;
        _certificate = certificate;

        SetSize = WGEsperCertificatePage.Photograph.Size;
        RectClipContent = true;
        MouseFilter = MouseFilterMode.Ignore;
        _view = new BodyRigSpriteView
        {
            OverrideDirection = Direction.South,
            Stretch = SpriteView.StretchMode.None,
            Scale = new Vector2(Pixel),
            SetSize = new Vector2(Sheet),
            MouseFilter = MouseFilterMode.Ignore,
        };
        AddChild(_view);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _view.Measure(new Vector2(Sheet));
        return Vector2.Zero;
    }

    /// <summary>The doll is far bigger than the frame, which shows the middle of it.</summary>
    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        _view.Arrange(UIBox2.FromDimensions((finalSize - new Vector2(Sheet)) / 2 + new Vector2(0, Down * Pixel), new Vector2(Sheet)));
        return finalSize;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        var entities = IoCManager.Resolve<IEntityManager>();
        _sitter = UserInterfaceManager.GetUIController<LobbyUIController>().LoadProfileEntity(_portrait.Sitter(), null, false);
        Dress(entities, "jumpsuit", _certificate switch
        {
            WGEsperCertificate.Spark => "WGClothingUniformJumpsuitEsperSounding",
            WGEsperCertificate.Luminary => "WGClothingUniformJumpsuitEsperCurrent",
            WGEsperCertificate.Astral => "WGClothingUniformJumpsuitEsperAstral",
            _ => "WGClothingUniformJumpsuitEsperMantle",
        });
        if (_certificate == WGEsperCertificate.Astral)
            Dress(entities, "neck", "WGEsperAstralPin");
        _view.SetEntity(_sitter);
    }

    private void Dress(IEntityManager entities, string slot, EntProtoId clothing)
    {
        var worn = entities.Spawn(clothing);
        if (_sitter == null || !entities.System<InventorySystem>().TryEquip(_sitter.Value, worn, slot, silent: true, force: true))
            entities.DeleteEntity(worn);
    }

    protected override void ExitedTree()
    {
        _view.SetEntity((EntityUid?) null);
        if (_sitter != null)
            IoCManager.Resolve<IEntityManager>().DeleteEntity(_sitter);
        _sitter = null;
        base.ExitedTree();
    }
}
