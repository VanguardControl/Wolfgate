using System.Numerics;
using Content.Client._WG.AsfWatch;
using Content.Client._WG.ChatTextSize;
using Content.Shared._WG.Psionics.Academy;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using static Robust.Client.UserInterface.StylesheetHelpers;

namespace Content.Client._WG.Psionics.Academy;

/// <summary>
/// The ruled space in a certificate for a Handler's own words. Everybody reads them there, and whoever has a pen to the card
/// writes in the same place. The pen stops where the space does.
/// </summary>
public sealed class WGEsperCertificateEntry : LayoutContainer
{
    /// <summary>Its place in the open book, in virtual pixels.</summary>
    public static readonly UIBox2 Place = new(47, 308, 442, 416);

    /// <summary>How long the ruled lines are, the baseline of the first, how far below it the rule is, and the distance to the next one.</summary>
    private const int Length = 238, Baseline = 37, Rule = 5, Pitch = 20;

    /// <summary>Writing is this large, and smaller only for a reader whose screen makes the words wider than the writer's did.</summary>
    private const int Largest = 14, Least = 11;

    private const int Lines = WGEsperCertificateEntryMessage.MaxLines;

    private static readonly Color Pen = Color.FromHex("#263D70");
    private static readonly Color Line = Color.FromHex("#E2D5B9");
    private static readonly Vector2 Room = new(Length - 2, Lines * Pitch + 6);

    private readonly TextEdit _text = new() { SetSize = Room, MaxLines = Lines };
    private readonly WGWatchKey _done = new() { Fill = Color.FromHex("#685476") };
    private readonly Label _doneText = new()
    {
        FontOverride = WGWatchSurface.Face("PlexBold", 8),
        FontColorOverride = Color.FromHex("#F9F3E3"),
        Margin = new Thickness(7, 1),
    };

    private Font _hand = default!;
    private string _written = string.Empty;
    private bool _writing;

    /// <summary>Raised with what the Handler wrote, once they are done.</summary>
    public event Action<string>? OnWritten;

    public WGEsperCertificateEntry()
    {
        SetSize = Place.Size;
        AddChild(_text);
        _text.OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.MultilineTextSubmit || !_writing)
                return;

            args.Handle();
            Finish();
        };

        _done.AddChild(_doneText);
        _done.OnPressed += _ => Finish();
        AddChild(_done);
        SetPosition(_done, new Vector2(Length + 8, 0));
        TakePen();
    }

    /// <summary>Shows what is written there, or lets it be written over. Whoever is writing is never interrupted.</summary>
    public void Show(string entry, bool writing)
    {
        if (writing && _writing)
            return;

        _writing = _text.Editable = _done.Visible = writing;
        _text.MouseFilter = writing ? MouseFilterMode.Stop : MouseFilterMode.Ignore;
        _text.Placeholder = writing ? new Rope.Leaf(Loc.GetString("wg-esper-card-entry-hint")) : null;
        _doneText.Text = Loc.GetString("wg-esper-card-entry-write");
        _done.ToolTip = IoCManager.Resolve<IInputManager>().GetKeyFunctionButtonString(EngineKeyFunctions.MultilineTextSubmit);
        Put(entry, entry.Length);
        TakePen();
        if (writing)
            _text.GrabKeyboardFocus();
        else
            _text.ReleaseKeyboardFocus();
    }

    /// <summary>Picks the hand it is written in: the largest that keeps it inside the space.</summary>
    private void TakePen()
    {
        for (var size = Largest; size >= Least; size--)
        {
            var face = WGWatchSurface.Face("CaveatBold", size);
            _hand = new WGSpacedFont(face, Pitch - face.GetLineHeight(1));
            SetPosition(_text, new Vector2(2, Baseline - face.GetAscent(1)));
            if (Count(_written) <= Lines)
                break;
        }

        _text.Stylesheet = new Stylesheet(new StyleRule[]
        {
            Element<TextEdit>().Prop("font", _hand).Prop("font-color", Pen)
                .Prop(TextEdit.StylePropertyCursorColor, Pen).Prop(TextEdit.StylePropertySelectionColor, Pen.WithAlpha(0.2f)),
            Element<TextEdit>().Pseudo(TextEdit.StylePseudoClassPlaceholder).Prop("font-color", Pen.WithAlpha(0.45f)),
        });
    }

    private void Put(string text, int cursor)
    {
        _written = text;
        _text.TextRope = new Rope.Leaf(text);
        _text.CursorPosition = new TextEdit.CursorPos(cursor, TextEdit.LineBreakBias.Top);
    }

    private void Finish()
    {
        Trim();
        OnWritten?.Invoke(_written);
    }

    /// <summary>What goes in past the end of the space is cut off again, or taken out if it was put in the middle.</summary>
    private void Trim()
    {
        var text = Rope.Collapse(_text.TextRope);
        if (text == _written)
            return;

        var length = Math.Max(WGEsperCertificateEntryMessage.MaxText, _written.Length);
        var lines = Math.Max(Lines, Count(_written));
        if (text.Length <= length && Count(text) <= lines)
        {
            _written = text;
            return;
        }

        var kept = _written;
        if (text.StartsWith(_written, StringComparison.Ordinal))
        {
            kept = text[..Math.Min(text.Length, length)];
            while (kept.Length > 0 && (Count(kept) > lines || char.IsHighSurrogate(kept[^1])))
            {
                kept = kept[..^1];
            }
        }

        Put(kept, Math.Max(0, _text.CursorPosition.Index - text.Length + kept.Length));
    }

    /// <summary>How many lines a text takes, broken where the space breaks them.</summary>
    private int Count(string text)
    {
        var lines = 1;
        var wrap = new WordWrap((int) (Room.X * UIScale));
        foreach (var rune in text.EnumerateRunes())
        {
            wrap.NextRune(rune, out var word, out var line, out var skip);
            lines += (word == null ? 0 : 1) + (line == null ? 0 : 1);
            if (skip || !_hand.TryGetCharMetrics(rune, UIScale, out var metrics))
                continue;

            wrap.NextMetrics(metrics, out word, out _);
            lines += word == null ? 0 : 1;
        }

        wrap.FinalizeText(out var last);
        return lines + (last == null ? 0 : 1);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_writing)
            Trim();
    }

    protected override void UIScaleChanged()
    {
        base.UIScaleChanged();
        TakePen();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        for (var line = 0; line < Lines; line++)
        {
            var top = MathF.Round((Baseline + Rule) * UIScale) + line * _hand.GetLineHeight(UIScale);
            handle.DrawRect(new UIBox2(0, top, Length * UIScale, top + MathF.Max(1, MathF.Floor(UIScale))), _writing ? Pen.WithAlpha(0.3f) : Line);
        }
    }
}
