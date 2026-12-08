using System.Numerics;
using Content.Client._WG.Stylesheets;
using Content.Client.Stylesheets;
using Content.Shared._WG.BloodChemistry;
using Content.Shared.Chemistry.Reagent;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.BloodChemistry;

/// <summary>
/// Body card dropdown for the character's blood chemistry, with the picked one's colour, cure and blurb, and the reason
/// when the character has no choice.
/// </summary>
public sealed class BloodChemistryPicker : BoxContainer
{
    [Dependency] private IPrototypeManager _proto = default!;

    /// <summary>A chemistry was picked; null is the species' own.</summary>
    public event Action<ProtoId<WGBloodChemistryPrototype>?>? OnChemistryChanged;

    private readonly OptionButton _options;
    private readonly StyleBoxFlat _swatchBox = new();
    private readonly Label _locked;
    private readonly Label _restoredBy;
    private readonly RichTextLabel _description;

    private WGBloodChemistryPrototype? _native;
    private readonly List<WGBloodChemistryPrototype> _offered = new();

    public BloodChemistryPicker()
    {
        IoCManager.InjectDependencies(this);

        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 6;
        HorizontalExpand = true;

        _options = new OptionButton
        {
            MinWidth = 180,
            ToolTip = Loc.GetString("wg-blood-chemistry-editor-tooltip"),
        };
        _options.OnItemSelected += OnSelected;

        AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            HorizontalExpand = true,
            Children =
            {
                new Label
                {
                    Text = Loc.GetString("wg-blood-chemistry-editor-label"),
                    StyleClasses = { StyleWolfgate.StyleClassCreatorFieldLabel },
                    VAlign = Label.VAlignMode.Center,
                },
                new Control { HorizontalExpand = true },
                _options,
            },
        });

        _locked = new Label
        {
            StyleClasses = { StyleBase.StyleClassLabelSubText },
            Visible = false,
        };
        AddChild(_locked);

        _restoredBy = new Label
        {
            StyleClasses = { StyleBase.StyleClassLabelSubText },
            VAlign = Label.VAlignMode.Center,
        };
        AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            Children =
            {
                new PanelContainer
                {
                    PanelOverride = _swatchBox,
                    SetSize = new Vector2(12, 12),
                    VerticalAlignment = VAlignment.Center,
                },
                _restoredBy,
            },
        });

        _description = new RichTextLabel
        {
            StyleClasses = { StyleBase.StyleClassLabelSubText },
            HorizontalExpand = true,
        };
        AddChild(_description);
    }

    /// <summary>
    /// Lists the species' own chemistry and the ones it may pick, and shows the pick without raising
    /// <see cref="OnChemistryChanged"/>. A <paramref name="locked"/> reason is shown and the dropdown can't be opened.
    /// </summary>
    public void SetChemistries(WGBloodChemistryPrototype native,
        List<WGBloodChemistryPrototype> offered,
        ProtoId<WGBloodChemistryPrototype>? pick,
        string? locked = null)
    {
        _options.Disabled = locked != null;
        _locked.Text = locked;
        _locked.Visible = locked != null;

        _native = native;
        _offered.Clear();
        _offered.AddRange(offered);

        _options.Clear();
        _options.AddItem(Loc.GetString("wg-blood-chemistry-editor-native", ("name", Loc.GetString(native.Name))), 0);
        for (var i = 0; i < _offered.Count; i++)
        {
            _options.AddItem(Loc.GetString(_offered[i].Name), i + 1);
        }

        var index = pick is { } id ? _offered.FindIndex(c => c.ID == id.Id) : -1;
        _options.SelectId(index + 1);
        ShowDetails(index < 0 ? native : _offered[index]);
    }

    private void OnSelected(OptionButton.ItemSelectedEventArgs args)
    {
        if (_native == null)
            return;

        _options.SelectId(args.Id);
        if (args.Id <= 0 || args.Id > _offered.Count)
        {
            ShowDetails(_native);
            OnChemistryChanged?.Invoke(null);
            return;
        }

        var chemistry = _offered[args.Id - 1];
        ShowDetails(chemistry);
        OnChemistryChanged?.Invoke(new ProtoId<WGBloodChemistryPrototype>(chemistry.ID));
    }

    /// <summary>Shows a chemistry's blood colour, what restores it, its description and its advice.</summary>
    private void ShowDetails(WGBloodChemistryPrototype chemistry)
    {
        _swatchBox.BackgroundColor = _proto.TryIndex(chemistry.Reagent, out ReagentPrototype? reagent)
            ? reagent.SubstanceColor
            : Color.Transparent;

        var restoration = WGBloodChemistryText.Restoration(_proto, chemistry);
        _restoredBy.Text = restoration.Length == 0
            ? string.Empty
            : Loc.GetString("wg-blood-chemistry-editor-restored-by", ("chemicals", restoration));

        var text = new FormattedMessage();
        text.AddText(Loc.GetString(chemistry.Description));
        if (chemistry.Advice is { } advice)
        {
            text.AddText(" ");
            text.AddText(Loc.GetString(advice));
        }

        _description.SetMessage(text);
    }
}
