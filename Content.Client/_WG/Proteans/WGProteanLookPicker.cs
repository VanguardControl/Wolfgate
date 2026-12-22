using System.Numerics;
using Content.Client._WG.UserInterface.Controls;
using Content.Client.Humanoid;
using Content.Client.Inventory;
using Content.Client.Lobby;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Proteans;
using Content.Shared.Preferences;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Proteans;

/// <summary>
/// Body card controls for how a Protean's metal looks, its accent colour and its puddle, over four dolls that show the picks:
/// standing, as a puddle, as a seed and worn by someone.
/// </summary>
public sealed partial class WGProteanLookPicker : BoxContainer
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public event Action<WGProteanBody>? OnBodyChanged;
    public event Action<Color>? OnAccentChanged;
    public event Action<WGProteanPuddle>? OnPuddleChanged;

    private static readonly ProtoId<ModPatternPrototype> WornPlates = "WGPatternStandard";
    private static readonly EntProtoId Seed = "WGProteanSeed";
    private static readonly EntProtoId SlimePuddle = "WGProteanPuddleSlimeMob";
    private static readonly EntProtoId SpillPuddle = "WGProteanPuddleSpillMob";

    private const float DollSize = 72;

    private readonly OptionButton _body;
    private readonly WolfgateColorPicker _accent;
    private readonly OptionButton _puddle;
    private readonly SpriteView _standingView;
    private readonly SpriteView _puddleView;
    private readonly SpriteView _seedView;
    private readonly SpriteView _wornView;

    private HumanoidCharacterProfile? _profile;
    private EntityUid? _standing;
    private EntityUid? _lying;
    private EntityUid? _seed;
    private EntityUid? _worn;
    private WGProteanPuddle _lyingLook;

    public WGProteanLookPicker()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 6;
        HorizontalExpand = true;

        AddChild(Heading("wg-protean-creator-body"));
        _body = new OptionButton { ToolTip = Loc.GetString("wg-protean-creator-body-tooltip") };
        _body.AddItem(Loc.GetString("wg-protean-creator-body-pot"), (int) WGProteanBody.Pot);
        _body.AddItem(Loc.GetString("wg-protean-creator-body-quicksilver"), (int) WGProteanBody.Quicksilver);
        _body.AddItem(Loc.GetString("wg-protean-creator-body-swarm"), (int) WGProteanBody.Swarm);
        _body.OnItemSelected += args =>
        {
            _body.SelectId(args.Id);
            OnBodyChanged?.Invoke((WGProteanBody) args.Id);
        };
        AddChild(_body);

        AddChild(Heading("wg-protean-creator-accent"));
        _accent = new WolfgateColorPicker { ToolTip = Loc.GetString("wg-protean-creator-accent-tooltip") };
        _accent.OnColorChanged += colour => OnAccentChanged?.Invoke(colour);
        AddChild(_accent);

        AddChild(Heading("wg-protean-creator-puddle"));
        _puddle = new OptionButton();
        _puddle.AddItem(Loc.GetString("wg-protean-creator-puddle-slime"), (int) WGProteanPuddle.Slime);
        _puddle.AddItem(Loc.GetString("wg-protean-creator-puddle-spill"), (int) WGProteanPuddle.Spill);
        _puddle.OnItemSelected += args =>
        {
            _puddle.SelectId(args.Id);
            OnPuddleChanged?.Invoke((WGProteanPuddle) args.Id);
        };
        AddChild(_puddle);

        var dolls = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 6 };
        _standingView = AddDoll(dolls, "wg-protean-creator-doll-standing");
        _puddleView = AddDoll(dolls, "wg-protean-creator-doll-puddle");
        _seedView = AddDoll(dolls, "wg-protean-creator-doll-seed");
        _wornView = AddDoll(dolls, "wg-protean-creator-doll-worn");
        AddChild(dolls);
    }

    /// <summary>Shows a profile's picks without raising the change events.</summary>
    public void SetLook(WGProteanBody body, Color? accent, WGProteanPuddle puddle)
    {
        _body.SelectId((int) body);
        _accent.Color = accent ?? WGProteanComponent.DefaultAccent;
        _puddle.SelectId((int) puddle);
    }

    /// <summary>Draws the dolls from a Protean's profile, or takes them away for null.</summary>
    public void SetPreview(HumanoidCharacterProfile? profile)
    {
        _profile = profile;
        if (IsInsideTree)
            ShowDolls();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        ShowDolls();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        DeleteDolls();
    }

    private void ShowDolls()
    {
        if (_profile is not { } profile)
        {
            DeleteDolls();
            return;
        }

        var lobby = UserInterfaceManager.GetUIController<LobbyUIController>();
        if (_standing is { } standing && _entities.EntityExists(standing))
        {
            _entities.System<HumanoidAppearanceSystem>().LoadProfile(standing, profile);
        }
        else
        {
            standing = lobby.LoadProfileEntity(profile, null, false);
            _standing = standing;
            _standingView.SetEntity(standing);
            Delete(ref _worn);
        }

        if (_lyingLook != profile.ProteanPuddle)
            Delete(ref _lying);

        if (_lying is not { } lying || !_entities.EntityExists(lying))
        {
            _lyingLook = profile.ProteanPuddle;
            lying = _entities.Spawn(_lyingLook == WGProteanPuddle.Spill ? SpillPuddle : SlimePuddle);
            _lying = lying;
            _puddleView.SetEntity(lying);
        }

        if (_seed is not { } seed || !_entities.EntityExists(seed))
        {
            seed = _entities.Spawn(Seed);
            _seed = seed;
            _seedView.SetEntity(seed);
        }

        Paint(lying, profile);
        Paint(seed, profile);
        if (_worn is { } worn && _entities.EntityExists(worn))
            return;

        worn = lobby.LoadProfileEntity(HumanoidCharacterProfile.DefaultWithSpecies(), null, false);
        _worn = worn;
        Dress(worn, standing);
        _wornView.SetEntity(worn);
    }

    /// <summary>Puts the standard plates on whoever wears the Protean.</summary>
    private void Dress(EntityUid wearer, EntityUid protean)
    {
        if (!_proto.TryIndex(WornPlates, out var pattern))
            return;

        var inventory = _entities.System<ClientInventorySystem>();
        var growth = _entities.System<WGProteanPlateGrowthSystem>();
        foreach (var (slot, part) in pattern.Parts)
        {
            var plate = _entities.Spawn(part);
            if (inventory.TryEquip(wearer, plate, slot, true, true))
                growth.Preview(plate, wearer, protean);
            else
                _entities.DeleteEntity(plate);
        }
    }

    private void Paint(EntityUid part, HumanoidCharacterProfile profile)
    {
        if (!_entities.TryGetComponent(part, out WGProteanPartComponent? comp))
            return;

        comp.Body = profile.Appearance.SkinColor.WithAlpha(1f);
        comp.Accent = profile.ProteanAccent ?? WGProteanComponent.DefaultAccent;
        comp.Look = profile.ProteanBody;
        _entities.System<WGProteanVisualsSystem>().Tint((part, comp));
    }

    private void DeleteDolls()
    {
        Delete(ref _worn);
        Delete(ref _standing);
        Delete(ref _lying);
        Delete(ref _seed);
    }

    private void Delete(ref EntityUid? doll)
    {
        if (doll is { } uid)
            _entities.DeleteEntity(uid);

        doll = null;
    }

    private static SpriteView AddDoll(BoxContainer row, string name)
    {
        var view = new SpriteView
        {
            Scale = new Vector2(2, 2),
            SetSize = new Vector2(DollSize, DollSize),
            Stretch = SpriteView.StretchMode.Fit,
        };
        row.AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            Children =
            {
                view,
                new Label { Text = Loc.GetString(name), HorizontalAlignment = HAlignment.Center },
            },
        });
        return view;
    }

    private static Label Heading(string key)
    {
        var label = new Label { Text = Loc.GetString(key) };
        label.AddStyleClass("CreatorFieldLabel");
        return label;
    }
}
