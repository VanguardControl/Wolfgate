using Content.Shared._WG.Ghost;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Ghost;

/// <summary>What an opened row says of its target, and what can be done with it.</summary>
public sealed class GhostOrbitCard : PanelContainer
{
    private const float NameWidth = 72;

    /// <summary>The facts in the order they are read. Those with nothing to say are hidden.</summary>
    private static readonly string[] Facts =
    {
        "status", "health", "job", "event", "aboard", "people", "place", "faction", "owner", "owns", "started", "watching", "playtime",
    };

    private readonly GhostOrbitSystem _orbit;
    private readonly Dictionary<string, (Control Line, Label Value)> _lines = new();
    private readonly Button _hull;
    private readonly Button _own;
    private readonly Button _pin;
    private readonly Button _panel;
    private readonly WrapContainer _points;
    private string _pointNames = string.Empty;
    private GhostOrbitTarget _target;

    public GhostOrbitCard(GhostOrbitLook look, GhostOrbitSystem orbit)
    {
        _orbit = orbit;
        PanelOverride = look.Glass;
        Margin = new Thickness(24, 2, 6, 6);

        var column = GhostOrbitLook.Down(6);
        AddChild(column);

        var facts = GhostOrbitLook.Down(1);
        column.AddChild(facts);
        foreach (var fact in Facts)
        {
            var line = GhostOrbitLook.Across(8);
            var name = GhostOrbitLook.Text(look.Skin.TextMuted);
            name.Text = Loc.GetString($"wg-ghost-orbit-fact-{fact}");
            name.MinWidth = NameWidth;
            var value = GhostOrbitLook.Text(fact == "playtime" ? look.Skin.Staff : look.Skin.Text, clip: true);
            line.AddChild(name);
            line.AddChild(value);
            facts.AddChild(line);
            _lines[fact] = (line, value);
        }

        var keys = GhostOrbitLook.Wrap();
        column.AddChild(keys);
        _hull = GhostOrbitLook.Key(string.Empty, () => _orbit.Orbit(_target.Hull));
        _own = GhostOrbitLook.Key(Loc.GetString("wg-ghost-orbit-go-own"), GoToOwn);
        _pin = GhostOrbitLook.Key(string.Empty, () => _orbit.TogglePin(_target.Entity));
        _panel = GhostOrbitLook.Key(Loc.GetString("wg-ghost-orbit-player-panel"), () => _orbit.OpenPlayerPanel(_target));
        keys.AddChild(_hull);
        keys.AddChild(_own);
        keys.AddChild(_pin);
        keys.AddChild(_panel);

        _points = GhostOrbitLook.Wrap();
        column.AddChild(_points);
    }

    public void Update(GhostOrbitTarget target)
    {
        _target = target;
        var model = _orbit.Model;
        var person = GhostOrbitModel.IsPerson(target);
        var own = model.OwnedShip(target);
        var isShip = target.Category == GhostOrbitCategory.Ship;

        Say("status", person ? GhostOrbitModel.Status(target) : null);
        Say("health", person && target.Damage is { } damage
            ? Loc.GetString("wg-ghost-orbit-percent", ("percent", (int) MathF.Round((1 - damage) * 100)))
            : null);
        Say("job", person ? target.Detail : null);
        Say("event", person ? null : target.Detail);
        Say("aboard", isShip ? null : model.AboardOf(target));
        Say("people", GhostOrbitModel.IsPlace(target) && model.PeopleAt(target) is var people and > 0 ? people.ToString() : null);
        Say("place", target.Place);
        Say("faction", target.Faction);
        Say("owner", target.OwnerName);
        Say("owns", own is { } ship ? ship.Name : null);
        Say("started", target.StartedAt is { } started ? GhostOrbitLook.Ago(_orbit.Since(started)) : null);
        Say("watching", target.Followers.ToString());
        Say("playtime", target.Playtime is { } played ? Loc.GetString("wg-ghost-orbit-hours", ("hours", (int) played.TotalHours)) : null);

        _hull.Visible = target.Hull.Valid && target.Hull != target.Entity;
        GhostOrbitLook.Set(_hull.Label, Loc.GetString(model.IsShip(target.Hull) ? "wg-ghost-orbit-go-ship" : "wg-ghost-orbit-go-site"));
        _own.Visible = own is { } other && other.Entity != target.Hull;
        GhostOrbitLook.Set(_pin.Label, Loc.GetString(model.Pins.Contains(target.Entity) ? "wg-ghost-orbit-unpin" : "wg-ghost-orbit-pin"));
        _panel.Visible = target.Username != null && _orbit.CanOpenPlayerPanel();
        ShowPoints(target.Category == GhostOrbitCategory.Place ? model.PointsOf(target) : new List<GhostOrbitTarget>());
    }

    /// <summary>A button for each named spot in a place, made anew only when those change.</summary>
    private void ShowPoints(List<GhostOrbitTarget> points)
    {
        _points.Visible = points.Count > 0;
        var names = string.Join("\n", points.ConvertAll(point => $"{point.Entity} {point.Name}"));
        if (names == _pointNames)
            return;

        _pointNames = names;
        _points.RemoveAllChildren();
        foreach (var point in points)
        {
            var spot = point.Entity;
            _points.AddChild(GhostOrbitLook.Key(point.Name, () => _orbit.Orbit(spot)));
        }
    }

    private void GoToOwn()
    {
        if (_orbit.Model.OwnedShip(_target) is { } ship)
            _orbit.Orbit(ship.Entity);
    }

    /// <summary>Fills in a fact, or hides its line when there is nothing to say.</summary>
    private void Say(string fact, string? value)
    {
        var (line, label) = _lines[fact];
        line.Visible = !string.IsNullOrEmpty(value);
        GhostOrbitLook.Set(label, value ?? string.Empty);
    }
}
