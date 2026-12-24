using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.GhostEvents;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Ghost;

/// <summary>
/// One line of the ghost menu: an edge in the colour of whose or what it is, icon, name, what is worth knowing at a glance,
/// a faction's letters, how many are watching and a health bar. Under the name come an admin's username or what an event is
/// about. The picked row opens into a <see cref="GhostOrbitCard"/>. Updates change it in place.
/// </summary>
public sealed class GhostOrbitRow : BoxContainer
{
    private readonly GhostOrbitLook _look;
    private readonly GhostOrbitSystem _orbit;
    private readonly GhostOrbitRowButton _button;
    private readonly TextureRect _icon;
    private readonly Label _glyph;
    private readonly Label _name;
    private readonly Label _owner;
    private readonly Label _antagonist;
    private readonly Label _hurt;
    private readonly Label _urgency;
    private readonly Label _detail;
    private readonly Label _tag;
    private readonly Label _username;
    private readonly Label _about;
    private readonly BoxContainer _watched;
    private readonly Label _watchers;
    private readonly ProgressBar _health;
    private GhostOrbitCard? _card;
    private string _glyphName = string.Empty;
    private string _urgencyName = string.Empty;

    /// <summary>Raised when the row is clicked.</summary>
    public event Action<GhostOrbitRow>? Pressed;

    public GhostOrbitTarget Target { get; private set; }

    /// <summary>The card under an opened row, or null while it is shut.</summary>
    public GhostOrbitCard? Card => _card is { Visible: true } ? _card : null;

    public ContainerButton Button => _button;

    public GhostOrbitRow(GhostOrbitLook look, GhostOrbitSystem orbit)
    {
        _look = look;
        _orbit = orbit;
        var skin = look.Skin;
        Orientation = LayoutOrientation.Vertical;

        _button = new GhostOrbitRowButton(look) { MinHeight = 24 };
        _button.OnPressed += _ => Pressed?.Invoke(this);
        AddChild(_button);

        var line = GhostOrbitLook.Across();
        _button.AddChild(line);

        var picture = new Control { SetSize = new Vector2(18, 18), VerticalAlignment = VAlignment.Center };
        _icon = new TextureRect { Stretch = TextureRect.StretchMode.KeepAspectCentered, SetSize = new Vector2(18, 18) };
        _glyph = new Label { HorizontalAlignment = HAlignment.Center };
        picture.AddChild(_icon);
        picture.AddChild(_glyph);
        line.AddChild(picture);

        var names = GhostOrbitLook.Down();
        names.HorizontalExpand = true;
        names.SizeFlagsStretchRatio = 3;
        names.VerticalAlignment = VAlignment.Center;
        line.AddChild(names);

        var top = GhostOrbitLook.Across(4);
        names.AddChild(top);
        _name = GhostOrbitLook.Text(skin.Text, clip: true);
        _owner = WGFontAwesome.Label("star", 8);
        _owner.FontColorOverride = skin.Accent;
        _antagonist = GhostOrbitLook.Text(skin.Staff, look.Mono);
        _antagonist.Text = Loc.GetString("wg-ghost-orbit-mark-antagonist");
        _hurt = GhostOrbitLook.Text(skin.Danger, look.Mono);
        _hurt.Text = Loc.GetString("wg-ghost-orbit-mark-hurt");
        _urgency = new Label();
        top.AddChild(_name);
        top.AddChild(_owner);
        top.AddChild(_antagonist);
        top.AddChild(_hurt);
        top.AddChild(_urgency);

        _username = GhostOrbitLook.Text(skin.Staff, look.Mono, clip: true);
        names.AddChild(_username);
        _about = GhostOrbitLook.Text(skin.TextMuted, clip: true);
        names.AddChild(_about);

        _detail = GhostOrbitLook.Text(skin.TextMuted, clip: true);
        _detail.Align = Label.AlignMode.Right;
        _detail.SizeFlagsStretchRatio = 2;
        line.AddChild(_detail);

        _tag = GhostOrbitLook.Text(skin.Text, look.Mono);
        line.AddChild(_tag);

        _watched = GhostOrbitLook.Across(3);
        var eye = WGFontAwesome.Label("eye", 8);
        eye.FontColorOverride = skin.NewEra;
        _watchers = GhostOrbitLook.Text(skin.NewEra, look.Mono);
        _watched.AddChild(eye);
        _watched.AddChild(_watchers);
        line.AddChild(_watched);

        _health = look.HealthBar(34);
        line.AddChild(_health);
    }

    /// <summary>Shows a target as it is now.</summary>
    /// <param name="target">What the row is about; the same entity for the life of the row.</param>
    /// <param name="owner">Whether they own the ship the row is under.</param>
    /// <param name="picked">Whether this is the row picked with a click or the arrow keys.</param>
    /// <param name="open">Whether the row is unfolded.</param>
    public void Update(GhostOrbitTarget target, bool owner, bool picked, bool open)
    {
        Target = target;
        var skin = _look.Skin;
        var edge = _look.Edge(target);
        var icon = _look.Icon(target);
        _icon.Texture = icon;
        _icon.Visible = icon != null;
        _glyph.Visible = icon == null;
        var glyph = _look.Glyph(target);
        if (icon == null && glyph != _glyphName)
        {
            _glyphName = glyph;
            WGFontAwesome.SetIcon(_glyph, glyph, 11);
        }

        // Soft edges are for rows with no colour of their own; an icon has to show.
        _glyph.FontColorOverride = edge == skin.EdgeSoft ? skin.Accent : edge;

        var person = GhostOrbitModel.IsPerson(target);
        var alive = !person || GhostOrbitModel.IsAlive(target);
        GhostOrbitLook.Set(_name, target.Name);
        _name.FontColorOverride = alive ? skin.Text : skin.TextMuted;
        _owner.Visible = owner;
        _antagonist.Visible = target.Antagonist;
        _hurt.Visible = person && alive && _orbit.JustHurt(target.Entity);
        ShowUrgency(target);

        _username.Visible = target.Username != null;
        GhostOrbitLook.Set(_username, target.Username ?? string.Empty);

        // Across from its name there is no room for what an event is about.
        _about.Visible = target.Category == GhostOrbitCategory.Interest && !string.IsNullOrEmpty(target.Detail);
        GhostOrbitLook.Set(_about, _about.Visible ? target.Detail! : string.Empty);

        GhostOrbitLook.Set(_detail, Detail(target, owner));
        _detail.FontColorOverride = person ? _look.StatusColor(target) : skin.TextMuted;
        // The letters beside the edge's colour.
        _tag.Visible = target.FactionTag != null;
        GhostOrbitLook.Set(_tag, target.FactionTag ?? string.Empty);
        _watched.Visible = target.Followers > 0;
        GhostOrbitLook.Set(_watchers, target.Followers.ToString());
        _look.SetHealth(_health, person ? target.Damage : null);
        _button.ToolTip = Tip(target);
        _button.Edge = edge;
        _button.Picked = picked;

        if (open && _card == null)
        {
            _card = new GhostOrbitCard(_look, _orbit);
            AddChild(_card);
        }

        if (_card == null)
            return;

        _card.Visible = open;
        if (open)
            _card.Update(target);
    }

    /// <summary>The mark of an event that can't wait. Its icon says what kind it is, this how pressing.</summary>
    private void ShowUrgency(GhostOrbitTarget target)
    {
        var name = target.Category != GhostOrbitCategory.Interest ? string.Empty
            : target.Urgency == WGLiveEventUrgency.Urgent ? "triangle-exclamation"
            : target.Urgency == WGLiveEventUrgency.Notable ? "circle-exclamation"
            : string.Empty;
        _urgency.Visible = name.Length > 0;
        if (name.Length == 0)
            return;

        _urgency.FontColorOverride = target.Urgency == WGLiveEventUrgency.Urgent ? _look.Skin.Danger : _look.Skin.Caution;
        if (name == _urgencyName)
            return;

        _urgencyName = name;
        WGFontAwesome.SetIcon(_urgency, name, 9);
    }

    /// <summary>What stands across from the name: a status that isn't plain alive, else the job; how many are at a place and how far it is.</summary>
    private string Detail(GhostOrbitTarget target, bool owner)
    {
        var parts = new List<string>(3);
        if (GhostOrbitModel.IsPerson(target) && target.Category is not (GhostOrbitCategory.Alive or GhostOrbitCategory.Xenonid))
            parts.Add(GhostOrbitModel.Status(target));
        else if (owner)
            parts.Add(Loc.GetString("wg-ghost-orbit-owner"));
        else if (target.Category == GhostOrbitCategory.Ship && target.OwnerName != null)
            parts.Add(target.OwnerName);
        else if (!string.IsNullOrEmpty(target.Detail) && target.Category != GhostOrbitCategory.Interest)
            parts.Add(target.Detail);
        else if (target.AdminOnly)
            parts.Add(Loc.GetString("wg-ghost-orbit-tag-admin"));

        if (GhostOrbitModel.IsPlace(target))
        {
            if (_orbit.Model.PeopleAt(target) is var people and > 0)
                parts.Add(Loc.GetString("wg-ghost-orbit-people", ("count", people)));
            if (_orbit.Model.DistanceTo(target) is { } metres)
                parts.Add(GhostOrbitLook.Distance(metres));
        }

        if (target.StartedAt is { } started)
            parts.Add(GhostOrbitLook.Ago(_orbit.Since(started)));

        return string.Join(" · ", parts);
    }

    private static string Tip(GhostOrbitTarget target)
    {
        var lines = new List<string> { target.Name };
        if (!string.IsNullOrEmpty(target.Detail))
            lines.Add(target.Detail);
        if (GhostOrbitModel.IsPerson(target))
            lines.Add(GhostOrbitModel.Status(target));
        if (!string.IsNullOrEmpty(target.Faction))
            lines.Add(target.Faction);
        if (target.Damage is { } damage)
            lines.Add(Loc.GetString("wg-ghost-orbit-tooltip-health", ("percent", (int) MathF.Round((1 - damage) * 100))));
        if (target.Followers > 0)
            lines.Add(Loc.GetString("wg-ghost-orbit-tooltip-followers", ("count", target.Followers)));

        return string.Join("\n", lines);
    }
}

/// <summary>
/// The clickable line of a row in the list or the table, with a coloured edge. A picked one becomes a piece of new-era glass,
/// where all of its text can still be read.
/// </summary>
[Virtual]
public class GhostOrbitRowButton : ContainerButton
{
    private readonly GhostOrbitLook? _look;
    private bool _picked;
    private Color _edge;

    public bool Picked
    {
        get => _picked;
        set
        {
            if (_picked == value)
                return;

            _picked = value;
            DrawModeChanged();
        }
    }

    /// <summary>The colour down the row's left side while it isn't picked.</summary>
    public Color Edge
    {
        get => _edge;
        set
        {
            if (_edge == value)
                return;

            _edge = value;
            DrawModeChanged();
        }
    }

    public GhostOrbitRowButton(GhostOrbitLook look)
    {
        _look = look;
        _edge = look.Skin.EdgeSoft;
        DrawModeChanged();
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();

        // The base constructor calls this before there is a look.
        if (_look == null)
            return;

        StyleBoxOverride = _picked ? _look.RowPicked : _look.RowBox(_edge, DrawMode is not (DrawModeEnum.Normal or DrawModeEnum.Disabled));
    }
}
