using System.Linq;
using Content.Client._WG.Augments.UI;
using Content.Client._WG.Stylesheets;
using Content.Shared._NF.Bank;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Modsuits;
using Content.Shared._WG.Proteans;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Proteans.UI;

/// <summary>
/// The creator's Kept suit tab: buy the harness, buy plates for it and pick the plate it starts in, each a card with
/// its price, with what confirming costs or pays back beside them. Proteans grow their own, so they see why instead.
/// </summary>
public sealed class WGKeptSuitEditor : BoxContainer
{
    [Dependency] private IPrototypeManager _proto = default!;

    /// <summary>Raised with the suit the player now asks for.</summary>
    public event Action<WGKeptSuit>? OnChanged;

    /// <summary>Raised when the player confirms the purchase, which saves the profile.</summary>
    public event Action? OnConfirm;

    private static readonly EntProtoId HarnessIcon = "WGKeptHarnessDisplay";
    private static readonly EntProtoId PlateIcon = "WGKeptPlateDisplay";
    private const float SideWidth = 310;

    private readonly WGAugmentTheme _theme = new();
    private readonly WGAugmentIcons _icons = new();
    private HumanoidCharacterProfile? _profile;

    public WGKeptSuitEditor()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 8;
    }

    /// <summary>Shows a profile's suit, plates and bill.</summary>
    public void SetProfile(HumanoidCharacterProfile profile)
    {
        _profile = profile;
        Rebuild();
    }

    private void Rebuild()
    {
        RemoveAllChildren();
        if (_profile == null)
            return;

        if (!WGKeptSuitRules.CanOwn(_profile.Species))
        {
            AddChild(_theme.Wrapped(Loc.GetString("wg-kept-suit-protean"), _theme.Muted));
            return;
        }

        if (!_proto.TryIndex(WGKeptSuitRules.Shop, out var shop))
            return;

        var suit = _profile.KeptSuit;
        AddChild(_theme.Wrapped(Loc.GetString("wg-kept-suit-intro", ("percent", WGAugmentRules.RefundPercent)), _theme.Muted));

        var columns = new BoxContainer { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 10, VerticalExpand = true };
        AddChild(columns);

        var choices = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 4 };
        var choicesPanel = Panel(choices);
        choicesPanel.HorizontalExpand = true;
        columns.AddChild(choicesPanel);

        var bill = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 3 };
        var billPanel = Panel(bill);
        billPanel.SetWidth = SideWidth;
        billPanel.VerticalAlignment = VAlignment.Top;
        columns.AddChild(billPanel);

        BuildChoices(choices, suit, shop);
        BuildBill(bill, suit, shop);
    }

    private void BuildChoices(BoxContainer choices, WGKeptSuit suit, WGKeptSuitShopPrototype shop)
    {
        choices.AddChild(Title(Loc.GetString("wg-kept-suit-title")));
        choices.AddChild(_theme.Rule());

        var harness = new WGAugmentCardInfo(_icons.Of(HarnessIcon),
            Loc.GetString("wg-kept-suit-harness"),
            Loc.GetString("wg-kept-suit-harness-desc"),
            null,
            suit.Owned ? Loc.GetString("wg-kept-suit-owned") : BankSystemExtensions.ToSpesoString(shop.Price),
            suit.Owned ? _theme.Good : _theme.Price);
        choices.AddChild(WGAugmentCard.Create(_theme, harness, suit.Wanted, false, () =>
        {
            var changed = suit.Clone();
            changed.Wanted = !suit.Wanted;
            if (changed.Wanted && suit.Owned)
                changed.Plates = new List<ProtoId<ModPatternPrototype>>(suit.OwnedPlates);
            Change(changed);
        }));

        if (suit.Owned)
        {
            choices.AddChild(_theme.Wrapped(suit.Modules.Count == 0
                    ? Loc.GetString("wg-kept-suit-modules-none")
                    : Loc.GetString("wg-kept-suit-modules", ("count", suit.Modules.Count), ("modules", ModuleNames(suit))),
                _theme.Muted));
            choices.AddChild(_theme.Wrapped(Loc.GetString("wg-kept-suit-neglect", ("count", suit.Neglect), ("limit", shop.NeglectLapse)),
                suit.Neglect > 0 ? _theme.Bad : _theme.Muted));
        }

        if (!suit.Wanted)
            choices.AddChild(_theme.Wrapped(Loc.GetString("wg-kept-suit-plates-need-suit"), _theme.Faint));

        AddPlates(choices, suit, shop, "wg-kept-suit-plates-civilian", shop.Plates.Where(p => p.Faction == null));
        AddPlates(choices, suit, shop, "wg-kept-suit-plates-faction", shop.Plates.Where(p => p.Faction != null));

        if (!suit.Wanted)
            return;

        choices.AddChild(_theme.Section(Loc.GetString("wg-kept-suit-start-plate")));
        choices.AddChild(_theme.Wrapped(Loc.GetString("wg-kept-suit-start-plate-hint"), _theme.Muted));
        var start = new OptionButton { HorizontalAlignment = HAlignment.Left, MinWidth = 220 };
        var options = new List<ProtoId<ModPatternPrototype>?> { null };
        options.AddRange(suit.Plates.Where(p => shop.Offer(p) is { Faction: null }).Select(p => (ProtoId<ModPatternPrototype>?) p));
        for (var i = 0; i < options.Count; i++)
        {
            start.AddItem(PlateName(options[i] ?? shop.Standard), i);
        }

        start.SelectId(Math.Max(options.IndexOf(suit.Plate), 0));
        start.OnItemSelected += args =>
        {
            var changed = suit.Clone();
            changed.Plate = options[args.Id];
            Change(changed);
        };
        choices.AddChild(start);
    }

    /// <summary>A section of plate cards; a faction plate says who may bring it in.</summary>
    private void AddPlates(BoxContainer choices,
        WGKeptSuit suit,
        WGKeptSuitShopPrototype shop,
        string heading,
        IEnumerable<WGKeptPlateOffer> offers)
    {
        var listed = offers.ToList();
        if (listed.Count == 0)
            return;

        choices.AddChild(_theme.Section(Loc.GetString(heading)));
        foreach (var offer in listed)
        {
            var owned = suit.Owned && suit.OwnedPlates.Contains(offer.Pattern);
            var note = offer.Faction is { } faction
                ? Loc.GetString("wg-kept-suit-faction-note", ("faction", Loc.GetString(faction)))
                : null;
            var info = new WGAugmentCardInfo(_icons.Of(PlateIcon),
                PlateName(offer.Pattern),
                null,
                note,
                owned ? Loc.GetString("wg-kept-suit-owned") : BankSystemExtensions.ToSpesoString(offer.Price),
                owned ? _theme.Good : _theme.Price);
            var pattern = offer.Pattern;
            choices.AddChild(WGAugmentCard.Create(_theme, info, suit.Wanted && suit.Plates.Contains(pattern), !suit.Wanted, () =>
            {
                var changed = suit.Clone();
                if (!changed.Plates.Remove(pattern))
                    changed.Plates.Add(pattern);
                changed.Plate = WGKeptSuitRules.StartingPlate(changed.Plate, changed.Plates, shop);
                Change(changed);
            }));
        }
    }

    private void BuildBill(BoxContainer bill, WGKeptSuit suit, WGKeptSuitShopPrototype shop)
    {
        var (due, refund) = WGKeptSuitRules.Bill(suit, shop);
        var net = due - refund;
        var balance = _profile!.BankBalance;
        var after = balance - net;

        bill.AddChild(BillRow("wg-augments-bill-buying", BankSystemExtensions.ToSpesoString(due), _theme.Price));
        if (refund > 0)
            bill.AddChild(BillRow("wg-augments-bill-refund", Negative(refund), _theme.Good));
        bill.AddChild(_theme.Rule());
        bill.AddChild(BillRow("wg-augments-bill-total", Signed(net), net > 0 ? _theme.Price : net < 0 ? _theme.Good : _theme.Text, true));
        bill.AddChild(BillRow("wg-augments-bill-balance", BankSystemExtensions.ToSpesoString(balance), _theme.Muted));
        bill.AddChild(BillRow("wg-augments-bill-after", Signed(after), after < 0 ? _theme.Bad : _theme.Muted));
        if (net > balance)
            bill.AddChild(_theme.Wrapped(Loc.GetString("wg-augments-short"), _theme.Bad));

        var confirm = new Button
        {
            Text = Loc.GetString("wg-augments-confirm"),
            Margin = new Thickness(0, 6, 0, 0),
            MinHeight = 36,
            StyleClasses = { StyleWolfgate.StyleClassCreatorPrimary },
            Disabled = due == 0 && refund == 0,
        };
        confirm.OnPressed += _ => OnConfirm?.Invoke();
        bill.AddChild(confirm);
        bill.AddChild(_theme.Wrapped(Loc.GetString("wg-kept-suit-bring"), _theme.Muted));
    }

    private void Change(WGKeptSuit suit)
    {
        OnChanged?.Invoke(suit);
    }

    private string PlateName(ProtoId<ModPatternPrototype> plate)
    {
        return _proto.TryIndex(plate, out var pattern) ? Loc.GetString(pattern.Name) : plate.Id;
    }

    private string ModuleNames(WGKeptSuit suit)
    {
        return string.Join(", ", suit.Modules.Select(m => _proto.TryIndex(m, out var entity) ? entity.Name : m.Id));
    }

    private Control BillRow(string label, string amount, Color color, bool total = false)
    {
        var row = new BoxContainer { Orientation = LayoutOrientation.Horizontal };
        var name = _theme.Label(Loc.GetString(label), total ? _theme.Text : _theme.Muted, total ? _theme.Name : null);
        name.HorizontalExpand = true;
        name.VerticalAlignment = VAlignment.Center;
        row.AddChild(name);
        row.AddChild(_theme.Label(amount, color, total ? _theme.Total : _theme.Amount));
        return row;
    }

    private static PanelContainer Panel(Control content)
    {
        return new PanelContainer { StyleClasses = { StyleWolfgate.StyleClassCreatorCard }, Children = { content } };
    }

    private static Label Title(string text)
    {
        return new Label { Text = text, StyleClasses = { StyleWolfgate.StyleClassCreatorCardTitle } };
    }

    private static string Negative(int amount)
    {
        return "-" + BankSystemExtensions.ToSpesoString(amount);
    }

    private static string Signed(int amount)
    {
        return amount < 0 ? Negative(-amount) : BankSystemExtensions.ToSpesoString(amount);
    }
}
