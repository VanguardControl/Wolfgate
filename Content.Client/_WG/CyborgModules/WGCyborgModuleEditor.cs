using System.Linq;
using Content.Client._WG.Augments.UI;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Shared._NF.Bank;
using Content.Shared._WG.Augments;
using Content.Shared._WG.CyborgModules;
using Content.Shared.Preferences;
using Content.Shared.Silicons.Borgs;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.CyborgModules;

/// <summary>
/// The Cyborg Modules page: a card for every module on sale, the ones the character starts with in the order they go in,
/// and the bill. What fits is shown for one cyborg type at a time.
/// </summary>
public sealed partial class WGCyborgModuleEditor : BoxContainer
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IComponentFactory _factory = default!;

    private const float SideWidth = 310;
    private const float SmallIcon = 28;
    private const float ButtonWidth = 100;

    /// <summary>Raised with the modules switched on, those to buy and those to sell when the player changes one.</summary>
    public event Action<List<ProtoId<WGCyborgModulePrototype>>, List<ProtoId<WGCyborgModulePrototype>>, List<ProtoId<WGCyborgModulePrototype>>>? OnChanged;

    /// <summary>Raised when the player confirms the purchase, which saves the profile.</summary>
    public event Action? OnConfirm;

    private readonly WGAugmentTheme _theme = new();
    private readonly WGAugmentIcons _icons = new();
    private readonly List<BorgTypePrototype> _types;
    private readonly OptionButton _type;
    private readonly Label _slots;
    private readonly BoxContainer _cards;
    private readonly BoxContainer _list;
    private readonly Label _total;
    private readonly Label _balance;
    private readonly Label _after;
    private readonly Control _short;
    private readonly Button _confirm;

    private HumanoidCharacterProfile? _profile;
    private int _bioCost;

    public WGCyborgModuleEditor()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 8;
        _types = WGCyborgModuleRules.Types(_proto, _factory);

        AddChild(_theme.Wrapped(Loc.GetString("wg-cyborg-modules-intro", ("percent", WGAugmentRules.RefundPercent)), _theme.Muted));

        _type = new OptionButton { ToolTip = Loc.GetString("wg-cyborg-modules-type-tooltip"), MinWidth = 200 };
        for (var i = 0; i < _types.Count; i++)
        {
            _type.AddItem(TypeName(_types[i]), i);
        }

        _type.OnItemSelected += args =>
        {
            _type.SelectId(args.Id);
            Rebuild();
        };
        _slots = _theme.Label(string.Empty, _theme.Muted, _theme.Heading);
        _slots.VerticalAlignment = VAlignment.Center;
        var typeLabel = _theme.Label(Loc.GetString("wg-cyborg-modules-type"), _theme.Muted, _theme.Heading);
        typeLabel.VerticalAlignment = VAlignment.Center;

        _cards = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 4 };
        var shop = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Children =
            {
                new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 8, Children = { typeLabel, _type, _slots } },
                _theme.Rule(),
                _cards,
            },
        };

        _list = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 2 };
        var list = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 4,
            Children =
            {
                new Label { Text = Loc.GetString("wg-cyborg-modules-list"), StyleClasses = { StyleWolfgate.StyleClassCreatorCardTitle } },
                _theme.Rule(),
                _list,
            },
        };

        var bill = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 3 };
        bill.AddChild(BillRow("wg-augments-bill-total", out _total));
        bill.AddChild(BillRow("wg-augments-bill-balance", out _balance));
        bill.AddChild(BillRow("wg-augments-bill-after", out _after));
        bill.AddChild(_short = _theme.Wrapped(Loc.GetString("wg-cyborg-modules-short"), _theme.Bad));
        _confirm = new Button
        {
            Text = Loc.GetString("wg-augments-confirm"),
            Margin = new Thickness(0, 6, 0, 0),
            MinHeight = 36,
            StyleClasses = { StyleWolfgate.StyleClassCreatorPrimary },
        };
        _confirm.OnPressed += _ => OnConfirm?.Invoke();
        bill.AddChild(_confirm);

        var shopPanel = Panel(shop);
        shopPanel.HorizontalExpand = true;
        AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 10,
            Children =
            {
                shopPanel,
                new BoxContainer
                {
                    Orientation = LayoutOrientation.Vertical,
                    SeparationOverride = 10,
                    SetWidth = SideWidth,
                    Children = { Panel(list), Panel(bill) },
                },
            },
        });
    }

    /// <summary>Shows a profile's modules.</summary>
    /// <param name="bioCost">What the bioaugments ordered on the tab's other page cost.</param>
    public void SetProfile(HumanoidCharacterProfile profile, int bioCost = 0)
    {
        _bioCost = bioCost;
        _profile = profile;
        Rebuild();
    }

    private void Rebuild()
    {
        _cards.RemoveAllChildren();
        _list.RemoveAllChildren();
        if (_profile is not { } profile || _types.Count == 0)
            return;

        var type = _types[Math.Clamp(_type.SelectedId, 0, _types.Count - 1)];
        var fits = WGCyborgModuleRules.Evaluate(type, profile.CyborgModulesFitted, _proto, _factory)
            .ToDictionary(entry => entry.Module.ID, entry => entry.Fit);
        var used = fits.Count(entry => entry.Value == WGCyborgModuleFit.Fits && !Replaces(type, entry.Key));
        _slots.Text = Loc.GetString("wg-cyborg-modules-slots", ("used", used), ("slots", type.ExtraModuleCount));

        foreach (var module in WGCyborgModuleRules.All(_proto))
        {
            // One that is off is shown as if it were switched on last.
            if (!fits.TryGetValue(module.ID, out var fit))
                fit = WGCyborgModuleRules.Evaluate(type, profile.CyborgModulesFitted.Append(module.ID), _proto, _factory).Last().Fit;
            _cards.AddChild(Card(profile, module, fit));
        }

        for (var i = 0; i < profile.CyborgModulesFitted.Count; i++)
        {
            if (_proto.TryIndex(profile.CyborgModulesFitted[i], out var module))
                _list.AddChild(ListRow(profile, module, fits[module.ID], i));
        }

        if (_list.ChildCount == 0)
            _list.AddChild(_theme.Label(Loc.GetString("wg-cyborg-modules-list-empty"), _theme.Faint));

        // The augments and bioaugments on the tab's other page come out of the same account.
        var net = WGCyborgModuleRules.Net(profile, _proto);
        var after = profile.BankBalance - net - _bioCost - WGAugmentRules.Due(profile, _proto) + WGAugmentRules.Sold(profile, _proto).Sum(sold => sold.Refund);
        _total.Text = Signed(net);
        _total.FontColorOverride = net > 0 ? _theme.Price : net < 0 ? _theme.Good : _theme.Text;
        _balance.Text = BankSystemExtensions.ToSpesoString(profile.BankBalance);
        _after.Text = Signed(after);
        _after.FontColorOverride = after < 0 ? _theme.Bad : _theme.Muted;
        _short.Visible = after < 0;
        _confirm.Disabled = profile.CyborgModuleOrder.Count == 0 && profile.CyborgModuleSales.Count == 0;
    }

    /// <summary>Whether a module goes in place of a standard one of the type, and so takes no spare slot.</summary>
    private bool Replaces(BorgTypePrototype type, string id)
    {
        return _proto.Index<WGCyborgModulePrototype>(id).Replaces is { } old && type.DefaultModules.Any(module => module.Id == old.Id);
    }

    private Control Card(HumanoidCharacterProfile profile, WGCyborgModulePrototype module, WGCyborgModuleFit fit)
    {
        ProtoId<WGCyborgModulePrototype> id = module.ID;
        var owned = profile.CyborgModules.Contains(id);
        var selling = profile.CyborgModuleSales.Contains(id);
        var buying = profile.CyborgModuleOrder.Contains(id);
        var fitted = profile.CyborgModulesFitted.Contains(id);
        var good = fit is WGCyborgModuleFit.Fits or WGCyborgModuleFit.Standard;

        var text = new BoxContainer { Orientation = LayoutOrientation.Vertical, VerticalAlignment = VAlignment.Center };
        text.AddChild(_theme.WrappedName(Loc.GetString(module.Name), fitted ? _theme.Accent : _theme.Text, true));
        text.AddChild(_theme.Wrapped(Loc.GetString(module.Description), _theme.Muted));
        text.AddChild(_theme.Wrapped(FitsText(module), _theme.Faint));
        text.AddChild(_theme.Label(FitName(fit), good ? _theme.Good : _theme.Bad, small: true));

        var refund = WGCyborgModuleRules.Refund(profile, module);
        var state = selling
            ? refund > 0
                ? _theme.Label(Loc.GetString("wg-cyborg-modules-selling", ("refund", BankSystemExtensions.ToSpesoString(refund))), _theme.Good, _theme.Amount)
                : _theme.Label(Loc.GetString("wg-augments-no-refund"), _theme.Bad, _theme.Amount)
            : owned
                ? _theme.Label(Loc.GetString("wg-cyborg-modules-owned"), _theme.Good, _theme.Amount)
                : _theme.Label(BankSystemExtensions.ToSpesoString(module.Price), _theme.Price, _theme.Amount);
        state.HorizontalAlignment = HAlignment.Right;
        var buttons = new BoxContainer { Orientation = LayoutOrientation.Horizontal, HorizontalAlignment = HAlignment.Right, SeparationOverride = 4 };
        if (!owned)
        {
            buttons.AddChild(Act(buying ? "wg-cyborg-modules-buy-cancel" : "wg-cyborg-modules-buy", () =>
                Change(Toggled(profile.CyborgModulesFitted, id, !buying), Toggled(profile.CyborgModuleOrder, id, !buying), profile.CyborgModuleSales)));
        }
        else if (selling)
        {
            buttons.AddChild(Act("wg-cyborg-modules-keep", () =>
                Change(profile.CyborgModulesFitted, profile.CyborgModuleOrder, Toggled(profile.CyborgModuleSales, id, false))));
        }
        else
        {
            var power = Act(fitted ? "wg-cyborg-modules-on" : "wg-cyborg-modules-off", () =>
                Change(Toggled(profile.CyborgModulesFitted, id, !fitted), profile.CyborgModuleOrder, profile.CyborgModuleSales));
            power.ToggleMode = true;
            power.Pressed = fitted;
            power.ToolTip = Loc.GetString("wg-cyborg-modules-switch-tooltip");
            buttons.AddChild(power);
            buttons.AddChild(Act("wg-cyborg-modules-sell", () =>
                Change(Toggled(profile.CyborgModulesFitted, id, false), profile.CyborgModuleOrder, Toggled(profile.CyborgModuleSales, id, true))));
        }

        var side = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            VerticalAlignment = VAlignment.Center,
            SeparationOverride = 4,
            Children = { state, buttons },
        };
        return new PanelContainer
        {
            PanelOverride = fitted ? _theme.CardPicked : _theme.Card,
            HorizontalExpand = true,
            Children = { new WGAugmentEntry(_theme.Icon(_icons.Of(module.Module), WGAugmentCard.IconSize), text, side) },
        };
    }

    /// <summary>A module the character starts with, its place in the order and a button that moves it up.</summary>
    private Control ListRow(HumanoidCharacterProfile profile, WGCyborgModulePrototype module, WGCyborgModuleFit fit, int index)
    {
        var good = fit is WGCyborgModuleFit.Fits or WGCyborgModuleFit.Standard;
        var text = new BoxContainer { Orientation = LayoutOrientation.Vertical, VerticalAlignment = VAlignment.Center };
        text.AddChild(_theme.WrappedName($"{index + 1}. {Loc.GetString(module.Name)}", good ? _theme.Text : _theme.Muted, false));
        text.AddChild(_theme.Label(FitName(fit), good ? _theme.Good : _theme.Bad, small: true));

        var up = new Button
        {
            Disabled = index == 0,
            ToolTip = Loc.GetString("wg-cyborg-modules-up-tooltip"),
            VerticalAlignment = VAlignment.Center,
            Children = { WGFontAwesome.Label("arrow-up", 12) },
        };
        up.OnPressed += _ =>
        {
            var moved = profile.CyborgModulesFitted.ToList();
            (moved[index - 1], moved[index]) = (moved[index], moved[index - 1]);
            Change(moved, profile.CyborgModuleOrder, profile.CyborgModuleSales);
        };
        return new WGAugmentEntry(_theme.Icon(_icons.Of(module.Module), SmallIcon, !good), text, up);
    }

    private void Change(List<ProtoId<WGCyborgModulePrototype>> fitted,
        List<ProtoId<WGCyborgModulePrototype>> order,
        List<ProtoId<WGCyborgModulePrototype>> sales)
    {
        OnChanged?.Invoke(fitted, order, sales);
    }

    /// <summary>The list with a module at its end, or without it.</summary>
    private static List<ProtoId<WGCyborgModulePrototype>> Toggled(List<ProtoId<WGCyborgModulePrototype>> modules, ProtoId<WGCyborgModulePrototype> id, bool on)
    {
        var toggled = modules.Where(module => module != id).ToList();
        if (on)
            toggled.Add(id);
        return toggled;
    }

    /// <summary>The types a module can be bought for; one that starts with it is left out.</summary>
    private string FitsText(WGCyborgModulePrototype module)
    {
        var taking = _types.Where(type => WGCyborgModuleRules.TypeTakes(type, module.Module, _proto, _factory)).ToList();
        var buying = taking.Where(type => type.DefaultModules.All(standard => standard.Id != module.Module.Id)).Select(TypeName).ToList();
        return buying.Count == _types.Count
            ? Loc.GetString("wg-cyborg-modules-every-type")
            : Loc.GetString("wg-cyborg-modules-types", ("types", string.Join(", ", buying)));
    }

    private static string TypeName(BorgTypePrototype type) => Loc.GetString($"borg-type-{type.ID}-name");

    private static string FitName(WGCyborgModuleFit fit) => Loc.GetString("wg-cyborg-modules-fit-" + fit.ToString().ToLowerInvariant());

    private static Button Act(string text, Action pressed)
    {
        var button = new Button { Text = Loc.GetString(text), MinWidth = ButtonWidth };
        button.OnPressed += _ => pressed();
        return button;
    }

    private static PanelContainer Panel(Control content)
    {
        return new PanelContainer { StyleClasses = { StyleWolfgate.StyleClassCreatorCard }, Children = { content } };
    }

    private Control BillRow(string label, out Label amount)
    {
        var name = _theme.Label(Loc.GetString(label), _theme.Muted);
        name.HorizontalExpand = true;
        name.VerticalAlignment = VAlignment.Center;
        amount = _theme.Label(string.Empty, _theme.Muted, _theme.Amount);
        return new BoxContainer { Orientation = LayoutOrientation.Horizontal, Children = { name, amount } };
    }

    private static string Signed(int amount)
    {
        return amount < 0 ? "-" + BankSystemExtensions.ToSpesoString(-amount) : BankSystemExtensions.ToSpesoString(amount);
    }
}
