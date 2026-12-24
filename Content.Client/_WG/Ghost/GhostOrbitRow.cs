using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Shared._WG.Ghost;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Ghost;

/// <summary>
/// One line of the ghost menu: icon, name, what is worth knowing at a glance, and a health bar; for an admin the username
/// under the name. The picked row opens into a <see cref="GhostOrbitCard"/>. Updates change it in place.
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
    private readonly Label _detail;
    private readonly Label _username;
    private readonly ProgressBar _health;
    private GhostOrbitCard? _card;
    private string _glyphName = string.Empty;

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
        _glyph = new Label { HorizontalAlignment = HAlignment.Center, FontColorOverride = skin.Accent };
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
        top.AddChild(_name);
        top.AddChild(_owner);
        top.AddChild(_antagonist);
        top.AddChild(_hurt);

        _username = GhostOrbitLook.Text(skin.Staff, look.Mono, clip: true);
        names.AddChild(_username);

        _detail = GhostOrbitLook.Text(skin.TextMuted, clip: true);
        _detail.Align = Label.AlignMode.Right;
        _detail.SizeFlagsStretchRatio = 2;
        line.AddChild(_detail);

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
        var icon = _look.Icon(target);
        _icon.Texture = icon;
        _icon.Visible = icon != null;
        _glyph.Visible = icon == null;
        var glyph = GhostOrbitLook.Glyph(target);
        if (icon == null && glyph != _glyphName)
        {
            _glyphName = glyph;
            WGFontAwesome.SetIcon(_glyph, glyph, 11);
        }

        if (target.Category == GhostOrbitCategory.Interest)
            _glyph.FontColorOverride = _look.UrgencyColor(target.Urgency);

        var person = GhostOrbitModel.IsPerson(target);
        var alive = !person || GhostOrbitModel.IsAlive(target);
        GhostOrbitLook.Set(_name, target.Name);
        _name.FontColorOverride = alive ? skin.Text : skin.TextMuted;
        _owner.Visible = owner;
        _antagonist.Visible = target.Antagonist;
        _hurt.Visible = person && alive && _orbit.JustHurt(target.Entity);

        _username.Visible = target.Username != null;
        GhostOrbitLook.Set(_username, target.Username ?? string.Empty);

        GhostOrbitLook.Set(_detail, Detail(target, owner));
        _detail.FontColorOverride = target.Category == GhostOrbitCategory.Critical ? skin.Danger : skin.TextMuted;
        _look.SetHealth(_health, person ? target.Damage : null);
        _button.ToolTip = Tip(target);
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

    /// <summary>What stands across from the name: a status that isn't plain alive, else the job, then who is watching.</summary>
    private string Detail(GhostOrbitTarget target, bool owner)
    {
        var parts = new List<string>(3);
        if (GhostOrbitModel.IsPerson(target) && target.Category is not (GhostOrbitCategory.Alive or GhostOrbitCategory.Xenonid))
            parts.Add(GhostOrbitModel.Status(target));
        else if (owner)
            parts.Add(Loc.GetString("wg-ghost-orbit-owner"));
        else if (target.Category == GhostOrbitCategory.Ship && target.OwnerName != null)
            parts.Add(target.OwnerName);
        else if (!string.IsNullOrEmpty(target.Detail))
            parts.Add(target.Detail);
        else if (target.AdminOnly)
            parts.Add(Loc.GetString("wg-ghost-orbit-tag-admin"));

        if (target.StartedAt is { } started)
            parts.Add(GhostOrbitLook.Ago(_orbit.Since(started)));
        if (target.Followers > 0)
            parts.Add(target.Followers.ToString());

        return string.Join(" · ", parts);
    }

    private static string Tip(GhostOrbitTarget target)
    {
        var lines = new List<string> { target.Name };
        if (!string.IsNullOrEmpty(target.Detail))
            lines.Add(target.Detail);
        if (GhostOrbitModel.IsPerson(target))
            lines.Add(GhostOrbitModel.Status(target));
        if (target.Damage is { } damage)
            lines.Add(Loc.GetString("wg-ghost-orbit-tooltip-health", ("percent", (int) MathF.Round((1 - damage) * 100))));
        if (target.Followers > 0)
            lines.Add(Loc.GetString("wg-ghost-orbit-tooltip-followers", ("count", target.Followers)));

        return string.Join("\n", lines);
    }
}

/// <summary>
/// The clickable line of a row in the list or the table. A picked one gets the new-era rail on the skin's raised panel, where
/// all of its text can still be read.
/// </summary>
[Virtual]
public class GhostOrbitRowButton : ContainerButton
{
    private readonly GhostOrbitLook? _look;
    private bool _picked;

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

    public GhostOrbitRowButton(GhostOrbitLook look)
    {
        _look = look;
        DrawModeChanged();
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();

        // The base constructor calls this before there is a look.
        if (_look == null)
            return;

        StyleBoxOverride = _picked ? _look.RowPicked : DrawMode is DrawModeEnum.Normal or DrawModeEnum.Disabled ? _look.Row : _look.RowHover;
    }
}
