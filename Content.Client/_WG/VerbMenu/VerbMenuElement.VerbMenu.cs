using System.Linq;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.VerbMenu;
using Content.Shared.Verbs;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;

namespace Content.Client.Verbs.UI;

public sealed partial class VerbMenuElement
{
    /// <summary>When a press counts, in real time. Later than now for a row that was just put under the pointer.</summary>
    public TimeSpan WgReadyAt;

    /// <summary>A row without a verb: an action that isn't on offer, or the opener of a submenu of its own.</summary>
    public VerbMenuElement(string name, string? icon) : base(string.Empty)
    {
        Label.SetOnlyStyleClass(Verb.DefaultTextStyleClass);
        WgSetName(name);
        if (icon != null)
            WgSetIcon(icon);
    }

    /// <summary>Greys the row: the action isn't on offer.</summary>
    public void WgSetUnavailable()
    {
        Disabled = true;
        Label.Modulate = Color.White.WithAlpha(0.45f);
        Icon.Modulate = Color.White.WithAlpha(0.45f);
    }

    public void WgSetName(string name)
    {
        Text = FormattedMessage.EscapeText(name);
    }

    /// <summary>Shows a Font Awesome icon in place of the picture.</summary>
    public void WgSetIcon(string icon)
    {
        foreach (var child in Icon.Children.ToArray())
        {
            if (child != IconLabel)
                child.Orphan();
        }

        var glyph = WGFontAwesome.Label(icon, 13);
        glyph.HorizontalAlignment = Control.HAlignment.Center;
        glyph.VerticalAlignment = Control.VAlignment.Center;
        glyph.AddStyleClass(WGVerbMenuTop.StyleClassGlyph);
        Icon.AddChild(glyph);
    }

    /// <summary>How wide the text may get before it wraps.</summary>
    public void WgSetTextWidth(float width)
    {
        Label.MaxWidth = width;
    }

    /// <summary>Marks a verb the menu asks about although the verb itself doesn't.</summary>
    public void WgShowAsks()
    {
        // As with the verbs that ask by themselves, there are no confirmations in debug builds.
#if !DEBUG
        ExpansionIndicator.SetOnlyStyleClass(StyleClassVerbMenuConfirmationTexture);
        ExpansionIndicator.Visible = true;
#endif
    }
}
