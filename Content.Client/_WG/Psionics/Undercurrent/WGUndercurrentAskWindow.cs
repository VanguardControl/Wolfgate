using System.Numerics;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.Psionics.Undercurrent;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Psionics.Undercurrent;

/// <summary>The card: a psion is reaching for you for the first time this round. Let them, not now, or never.</summary>
public sealed class WGUndercurrentAskWindow : DefaultWindow
{
    /// <summary>Raised once with the answer. Closing the window without one means not now.</summary>
    public event Action<WGUndercurrentAnswer>? OnAnswer;

    private readonly RichTextLabel _text;
    private readonly WGWarnButton _never;

    public WGUndercurrentAskWindow()
    {
        Title = Loc.GetString("wg-undercurrent-ask-title");
        MinSize = new Vector2(440, 200);

        var box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 10,
            Margin = new Thickness(6),
        };
        // A width to wrap at: a window opens as wide as its longest line, and this is one long paragraph.
        _text = new RichTextLabel { VerticalExpand = true, MaxWidth = 460 };
        box.AddChild(_text);

        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 8 };
        row.AddChild(Answer("wg-undercurrent-ask-let", WGUndercurrentAnswer.LetThem));
        row.AddChild(Answer("wg-undercurrent-ask-not-now", WGUndercurrentAnswer.NotNow));
        _never = new WGWarnButton { Text = Loc.GetString("wg-undercurrent-ask-never"), HorizontalExpand = true };
        _never.OnConfirmed += _ => OnAnswer?.Invoke(WGUndercurrentAnswer.Never);
        row.AddChild(_never);
        box.AddChild(row);
        Contents.AddChild(box);
    }

    public void Set(string psion)
    {
        _text.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("wg-undercurrent-ask-text", ("name", psion))));
        _never.Warning = Loc.GetString("wg-undercurrent-ask-never-warning", ("name", psion));
    }

    private Button Answer(string text, WGUndercurrentAnswer answer)
    {
        var button = new Button { Text = Loc.GetString(text), HorizontalExpand = true };
        button.OnPressed += _ => OnAnswer?.Invoke(answer);
        return button;
    }
}
