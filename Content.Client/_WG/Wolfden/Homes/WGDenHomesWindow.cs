using System.Linq;
using System.Numerics;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.Wolfden.Homes;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using static Robust.Client.UserInterface.Controls.BoxContainer;

namespace Content.Client._WG.Wolfden.Homes;

/// <summary>Lists the homes somebody can come into or ask at, and lets them see to those that are theirs.</summary>
public sealed class WGDenHomesWindow : DefaultWindow
{
    private const int LongestName = 32;

    private readonly BoxContainer _list = new() { Orientation = LayoutOrientation.Vertical, SeparationOverride = 10, HorizontalExpand = true };

    /// <summary>What was typed, by field, so that it is still there after the list has been drawn again.</summary>
    private readonly Dictionary<string, string> _typed = new();

    public event Action<WGDenHomesMessage>? OnWish;

    public WGDenHomesWindow()
    {
        Title = Loc.GetString("wg-den-homes-title");
        MinSize = new Vector2(520, 320);
        SetSize = new Vector2(580, 560);
        Contents.AddChild(new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true, Children = { _list } });
    }

    public void Show(WGDenHomesEuiState state)
    {
        _list.RemoveAllChildren();
        if (state.Homes.All(home => !home.LivesIn))
            _list.AddChild(Line("wg-den-homes-none"));

        foreach (var home in state.Homes)
        {
            _list.AddChild(Entry(home));
        }

        if (!state.MayFound)
            return;

        _list.AddChild(new Label { Text = Loc.GetString("wg-den-homes-share"), StyleClasses = { "LabelHeading" } });
        _list.AddChild(Typed("found", "wg-den-homes-name", "wg-den-homes-found", LongestName, text => new WGDenHomesMessage(WGDenHomeAction.Found, default, text: text)));
        _list.AddChild(Typed("code", "wg-den-homes-code-here", "wg-den-homes-join", 12, text => new WGDenHomesMessage(WGDenHomeAction.JoinByCode, default, text: text)));
    }

    private Control Entry(WGDenHomeEntry home)
    {
        var rows = new BoxContainer { Orientation = LayoutOrientation.Vertical, SeparationOverride = 4, HorizontalExpand = true, Margin = new Thickness(8, 6) };
        var title = home.Shared ? home.Name : Loc.GetString(home.IsOwner ? "wg-den-homes-own" : "wg-den-homes-of", ("owner", home.Owner));
        rows.AddChild(new Label { Text = title, StyleClasses = { "LabelHeading" }, ClipText = true });
        rows.AddChild(new Label
        {
            Text = Loc.GetString("wg-den-homes-line", ("owner", home.Owner), ("people", home.People), ("door", Loc.GetString($"wg-den-door-{home.Door.ToString().ToLowerInvariant()}"))),
            StyleClasses = { "LabelSubText" },
        });

        var buttons = Row();
        if (home.Head)
            buttons.AddChild(Line("wg-den-homes-head-is"));
        else if (home.MayEnter)
            buttons.AddChild(Press("wg-den-homes-head", new WGDenHomesMessage(WGDenHomeAction.Head, home.Id)));
        if (home is { Shared: true, LivesIn: false })
        {
            var ask = Press(home.HasAsked ? "wg-den-homes-asked" : "wg-den-homes-ask", new WGDenHomesMessage(WGDenHomeAction.Ask, home.Id));
            ask.Disabled = home.HasAsked;
            buttons.AddChild(ask);
        }

        if (home is { LivesIn: true, IsOwner: false })
            buttons.AddChild(Warn("wg-den-homes-leave", "wg-den-homes-leave-warning", new WGDenHomesMessage(WGDenHomeAction.Leave, home.Id)));
        if (buttons.ChildCount > 0)
            rows.AddChild(buttons);

        if (home.IsOwner)
            Owner(rows, home);
        if (home.IsKeeper)
            Keeper(rows, home);
        if (home is { LivesIn: true, Shared: true })
            Members(rows, home);
        return new PanelContainer { StyleClasses = { "AngleRect" }, HorizontalExpand = true, Children = { rows } };
    }

    private void Owner(BoxContainer rows, WGDenHomeEntry home)
    {
        var door = new OptionButton();
        foreach (var kind in Enum.GetValues<WGDenDoor>())
        {
            // Nobody else can live in a home of one's own, so there is nothing to ask for.
            if (home.Shared || kind is not (WGDenDoor.Code or WGDenDoor.Requests))
                door.AddItem(Loc.GetString($"wg-den-door-{kind.ToString().ToLowerInvariant()}"), (int) kind);
        }

        door.SelectId((int) home.Door);
        door.OnItemSelected += args => OnWish?.Invoke(new WGDenHomesMessage(WGDenHomeAction.Door, home.Id, number: (byte) args.Id));
        var row = Row();
        row.AddChild(new Label { Text = Loc.GetString("wg-den-homes-door") });
        row.AddChild(door);
        rows.AddChild(row);
        if (home.Shared)
            rows.AddChild(Typed($"name {home.Id}", "wg-den-homes-name", "wg-den-homes-rename", LongestName, text => new WGDenHomesMessage(WGDenHomeAction.Rename, home.Id, text: text)));
    }

    private void Keeper(BoxContainer rows, WGDenHomeEntry home)
    {
        if (home.Code.Length > 0)
        {
            var row = Row();
            row.AddChild(new Label { Text = Loc.GetString("wg-den-homes-code", ("code", home.Code)) });
            if (home.IsOwner)
                row.AddChild(Press("wg-den-homes-code-new", new WGDenHomesMessage(WGDenHomeAction.NewCode, home.Id)));
            rows.AddChild(row);
        }

        if (home.Door != WGDenDoor.Closed)
            rows.AddChild(Typed($"guest {home.Id}", "wg-den-homes-guest", "wg-den-homes-invite", 64, text => new WGDenHomesMessage(WGDenHomeAction.Invite, home.Id, text: text)));
        foreach (var person in home.Asked)
        {
            rows.AddChild(Person(Loc.GetString("wg-den-homes-wants-in", ("name", person.Name)),
                Press("wg-den-homes-accept", new WGDenHomesMessage(WGDenHomeAction.Accept, home.Id, person.User)),
                Press("wg-den-homes-refuse", new WGDenHomesMessage(WGDenHomeAction.Refuse, home.Id, person.User))));
        }

        foreach (var person in home.Invited)
        {
            rows.AddChild(Person(Loc.GetString("wg-den-homes-invited", ("name", person.Name)), Press("wg-den-homes-take-back", new WGDenHomesMessage(WGDenHomeAction.Remove, home.Id, person.User))));
        }
    }

    private void Members(BoxContainer rows, WGDenHomeEntry home)
    {
        foreach (var person in home.Members)
        {
            var controls = new List<Control>();
            var keeper = person.Rank == WGDenRank.Keeper;
            if (home.IsOwner)
            {
                controls.Add(Press(keeper ? "wg-den-homes-to-member" : "wg-den-homes-to-keeper",
                    new WGDenHomesMessage(WGDenHomeAction.Rank, home.Id, person.User, number: (byte) (keeper ? WGDenRank.Member : WGDenRank.Keeper))));
                controls.Add(Warn("wg-den-homes-hand-over", "wg-den-homes-hand-over-warning", new WGDenHomesMessage(WGDenHomeAction.HandOver, home.Id, person.User)));
            }

            if (home.IsOwner || home.IsKeeper && !keeper)
                controls.Add(Warn("wg-den-homes-remove", "wg-den-homes-remove-warning", new WGDenHomesMessage(WGDenHomeAction.Remove, home.Id, person.User)));
            rows.AddChild(Person(Loc.GetString(keeper ? "wg-den-homes-keeper" : "wg-den-homes-member", ("name", person.Name)), controls.ToArray()));
        }
    }

    private static BoxContainer Row() => new() { Orientation = LayoutOrientation.Horizontal, SeparationOverride = 6 };

    private static Label Line(string text) => new() { Text = Loc.GetString(text), StyleClasses = { "LabelSubText" } };

    private static BoxContainer Person(string text, params Control[] controls)
    {
        var row = Row();
        row.AddChild(new Label { Text = text, HorizontalExpand = true, ClipText = true });
        foreach (var control in controls)
        {
            row.AddChild(control);
        }

        return row;
    }

    private Button Press(string text, WGDenHomesMessage wish)
    {
        var button = new Button { Text = Loc.GetString(text) };
        button.OnPressed += _ => OnWish?.Invoke(wish);
        return button;
    }

    private WGWarnButton Warn(string text, string warning, WGDenHomesMessage wish)
    {
        var button = new WGWarnButton { Text = Loc.GetString(text), Warning = Loc.GetString(warning) };
        button.OnConfirmed += _ => OnWish?.Invoke(wish);
        return button;
    }

    /// <summary>A field and a button that sends what was typed.</summary>
    private BoxContainer Typed(string key, string hint, string button, int longest, Func<string, WGDenHomesMessage> wish)
    {
        var field = new LineEdit { PlaceHolder = Loc.GetString(hint), HorizontalExpand = true, Text = _typed.GetValueOrDefault(key, ""), IsValid = text => text.Length <= longest };
        var send = new Button { Text = Loc.GetString(button) };
        field.OnTextChanged += args => _typed[key] = args.Text;
        field.OnTextEntered += _ => Send();
        send.OnPressed += _ => Send();
        var row = Row();
        row.AddChild(field);
        row.AddChild(send);
        return row;

        void Send()
        {
            if (field.Text.Trim().Length == 0)
                return;

            _typed.Remove(key);
            OnWish?.Invoke(wish(field.Text));
        }
    }
}
