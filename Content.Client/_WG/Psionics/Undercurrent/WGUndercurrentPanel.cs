using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.Psionics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Psionics.Undercurrent;

/// <summary>
/// The small panel someone sees while the Undercurrent has anything on them: who is reaching, an urge they may go
/// along with, a thread they may cut, and two ways out: shake them off for a while, or shut them out for the round.
/// </summary>
public sealed class WGUndercurrentPanel : PanelContainer
{
    public event Action? OnShake;
    public event Action? OnShutOut;
    public event Action? OnGoAlong;
    public event Action? OnCut;

    private readonly RichTextLabel _who;
    private readonly RichTextLabel _urge;
    private readonly Button _goAlong;
    private readonly RichTextLabel _thread;
    private readonly Button _cut;
    private readonly WGWarnButton _shutOut;
    private string? _names;
    private string? _whoText;
    private string? _urgeText;
    private string? _threadText;

    public WGUndercurrentPanel()
    {
        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = Color.FromHex("#0b1018").WithAlpha(0.9f),
            BorderColor = WGPsionics.FieldBlueDim,
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = 10,
            ContentMarginRightOverride = 10,
            ContentMarginTopOverride = 8,
            ContentMarginBottomOverride = 8,
        };
        MaxWidth = 280;

        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6 };
        AddChild(box);

        _who = new RichTextLabel { Visible = false };
        _urge = new RichTextLabel { Visible = false };
        _thread = new RichTextLabel { Visible = false };
        _goAlong = new Button { Text = Loc.GetString("wg-undercurrent-panel-go-along"), Visible = false };
        _cut = new Button { Text = Loc.GetString("wg-undercurrent-panel-cut"), Visible = false };
        var shake = new Button
        {
            Text = Loc.GetString("wg-undercurrent-panel-shake"),
            ToolTip = Loc.GetString("wg-undercurrent-panel-shake-tip"),
            HorizontalExpand = true,
        };
        _shutOut = new WGWarnButton { Text = Loc.GetString("wg-undercurrent-panel-shut-out"), HorizontalExpand = true };
        // Pointing at it says what pressing it warns of.
        _shutOut.TooltipSupplier = _ => _shutOut.IsArmed ? null : new Tooltip { Text = _shutOut.Warning };
        _goAlong.OnPressed += _ => OnGoAlong?.Invoke();
        _cut.OnPressed += _ => OnCut?.Invoke();
        shake.OnPressed += _ => OnShake?.Invoke();
        _shutOut.OnPressed += _ => _shutOut.HideTooltip();
        _shutOut.OnConfirmed += _ => OnShutOut?.Invoke();
        var ways = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        ways.AddChild(shake);
        ways.AddChild(_shutOut);

        box.AddChild(_who);
        box.AddChild(_urge);
        box.AddChild(_goAlong);
        box.AddChild(_thread);
        box.AddChild(_cut);
        box.AddChild(ways);
    }

    /// <summary>
    /// Shows what is active. Each line is plain text, already localized; null hides it. <paramref name="names"/> is
    /// everyone behind it, whom the two ways out act on.
    /// </summary>
    public void Set(string names, string? who, string? urge, string? emote, string? thread)
    {
        if (names != _names)
        {
            _names = names;
            // A press that agreed to shut out one person must not take another with them.
            _shutOut.Disarm();
            _shutOut.Warning = Loc.GetString("wg-undercurrent-panel-shut-out-warning", ("names", names));
        }

        if (who != _whoText)
        {
            _whoText = who;
            Show(_who, who);
        }

        if (urge != _urgeText)
        {
            _urgeText = urge;
            Show(_urge, urge);
            _goAlong.Visible = urge != null;
            _goAlong.ToolTip = emote == null ? null : Loc.GetString("wg-undercurrent-panel-go-along-tip", ("emote", emote));
        }

        if (thread != _threadText)
        {
            _threadText = thread;
            Show(_thread, thread);
            _cut.Visible = thread != null;
        }
    }

    private static void Show(RichTextLabel label, string? text)
    {
        label.Visible = text != null;
        if (text != null)
            label.SetMessage(FormattedMessage.FromUnformatted(text));
    }
}
