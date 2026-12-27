using System.Numerics;
using Content.Client._WG.ExamineCard;
using Content.Client.Resources;
using Content.Shared._WG.PersonalFiles;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.PersonalFiles.UI;

/// <summary>
/// A record in the look of the examine card: a band with a title and a number, then fields, texts and lines. It keeps the card's own
/// colours in both skins. The creator's preview shows files on it, and so does whatever else shows one.
/// </summary>
public sealed partial class WGFileRecordCard : PanelContainer
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceCache _resources = default!;

    private const float KeyWidth = 122f;

    private readonly BoxContainer _body = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        SeparationOverride = 4,
        Margin = new Thickness(9, 7, 9, 9),
        HorizontalExpand = true,
    };

    /// <summary>The fields and texts on it, in order, for tests.</summary>
    public List<string> Lines { get; } = new();

    public WGFileRecordCard(string title, string number)
    {
        IoCManager.InjectDependencies(this);
        HorizontalExpand = true;
        PanelOverride = ExamineCardControl.Box(ExamineCardControl.Paper, null, 0);

        var name = ExamineCardControl.Text(title, _resources.GetFont(ExamineCardControl.FontBold, 10), ExamineCardControl.BandText, true);
        name.ClipText = true;
        AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Children =
            {
                new PanelContainer
                {
                    PanelOverride = ExamineCardControl.Box(ExamineCardControl.Band, null, 0),
                    Children =
                    {
                        new BoxContainer
                        {
                            Orientation = BoxContainer.LayoutOrientation.Horizontal,
                            SeparationOverride = 10,
                            Margin = new Thickness(8, 3),
                            Children =
                            {
                                name,
                                ExamineCardControl.Text(number, _resources.GetFont(ExamineCardControl.FontBold, 8), ExamineCardControl.BandText.WithAlpha(0.75f)),
                            },
                        },
                    },
                },
                _body,
            },
        });
    }

    /// <summary>What everybody knows of somebody, with a photo beside it if there is one.</summary>
    public static WGFileRecordCard OfPublic(WGPublicEntry entry, ProtoId<WGFileSidePrototype>? side, IPrototypeManager proto, Control? photo = null)
    {
        var card = new WGFileRecordCard(Loc.GetString("wg-file-record-public"), NumberLine(WGFileViews.Number(entry.Name, side, proto)));
        var sides = new List<string>();
        foreach (var id in entry.FiledWith)
        {
            if (proto.TryIndex(id, out var holder))
                sides.Add(Loc.GetString(holder.Name));
        }

        card.AddBeside(photo, new List<(string, string)>
        {
            (Loc.GetString("wg-file-field-name"), entry.Name),
            (Loc.GetString("wg-file-field-job"), entry.Title),
            (Loc.GetString("wg-file-field-species"), entry.Species),
            (Loc.GetString("wg-file-field-filed-with"), sides.Count > 0 ? string.Join(", ", sides) : Loc.GetString("wg-file-filed-with-nobody")),
        });
        return card;
    }

    /// <summary>A part of a file. The entries by others aren't on it; they stand below.</summary>
    public static WGFileRecordCard OfPart(WGFileView view, IPrototypeManager proto)
    {
        var card = new WGFileRecordCard(Loc.GetString($"wg-file-record-{view.Kind.ToString().ToLowerInvariant()}"), NumberLine(view.FileNumber));
        if (view.Facts.Count == 0 && view.Answers.Count == 0 && view.Text.Length == 0)
        {
            card.AddText(Loc.GetString("wg-file-nothing"));
            return card;
        }

        card.AddFacts(view.Facts);
        if (view.Facts.Count > 0 && view.Answers.Count > 0)
            card.AddRule();

        card.AddAnswers(view.Answers, proto);
        if (view.Text.Length == 0)
            return card;

        if (view.Facts.Count > 0 || view.Answers.Count > 0)
            card.AddRule();

        card.AddText(view.Text);
        return card;
    }

    /// <summary>The emergency card.</summary>
    public static WGFileRecordCard OfCard(WGFileCard shown, ProtoId<WGFileSidePrototype>? side, IPrototypeManager proto, Control? photo = null)
    {
        var card = new WGFileRecordCard(Loc.GetString("wg-file-record-card"), NumberLine(WGFileViews.Number(shown.Public.Name, side, proto)));
        card.AddBeside(photo, new List<(string, string)>
        {
            (Loc.GetString("wg-file-field-name"), shown.Public.Name),
            (Loc.GetString("wg-file-field-species"), shown.Public.Species),
        });
        if (shown.Facts.Count > 0 || shown.Answers.Count > 0)
            card.AddRule();

        card.AddFacts(shown.Facts);
        card.AddAnswers(shown.Answers, proto);
        return card;
    }

    private static string NumberLine(string number)
    {
        return Loc.GetString("wg-file-number", ("number", number));
    }

    public void AddFacts(List<WGFileFactLine> facts)
    {
        foreach (var fact in facts)
        {
            AddField(Loc.GetString(fact.Fact == WGFileFact.Secrets ? "wg-file-fact-noted" : FactName(fact.Fact)), fact.Text);
        }
    }

    public void AddAnswers(List<WGFileAnswer> answers, IPrototypeManager proto)
    {
        foreach (var answer in answers)
        {
            if (proto.TryIndex(answer.Prompt, out var prompt))
                AddField(Loc.GetString(prompt.Label), answer.Text);
        }
    }

    public void AddField(string name, string value)
    {
        _body.AddChild(Field(name, value));
    }

    /// <summary>Free text with the chat's formatting.</summary>
    public void AddText(string text)
    {
        Lines.Add(text);
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(FormattedMessage.FromMarkupPermissive(WGFileText.Markup(text)), null, ExamineCardControl.Ink);
        _body.AddChild(label);
    }

    public void AddRule()
    {
        _body.AddChild(ExamineCardControl.Rule(ExamineCardControl.InkFaded.WithAlpha(0.5f), new Thickness(0, 3)));
    }

    /// <summary>Fields with a photo to their left, if there is one.</summary>
    private void AddBeside(Control? photo, List<(string Name, string Value)> fields)
    {
        var column = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
            HorizontalExpand = true,
        };
        foreach (var (name, value) in fields)
        {
            column.AddChild(Field(name, value));
        }

        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 10 };
        if (photo != null)
        {
            row.AddChild(new PanelContainer
            {
                PanelOverride = ExamineCardControl.Box(ExamineCardControl.PhotoBackdrop, ExamineCardControl.Ink, 1),
                SetSize = new Vector2(66, 82),
                RectClipContent = true,
                VerticalAlignment = VAlignment.Top,
                Children = { photo },
            });
        }

        row.AddChild(column);
        _body.AddChild(row);
    }

    private Control Field(string name, string value)
    {
        Lines.Add($"{name}: {value}");
        var key = ExamineCardControl.Text(name.ToUpperInvariant(), _resources.GetFont(ExamineCardControl.FontBold, 8), ExamineCardControl.InkFaded);
        key.SetWidth = KeyWidth;
        key.ClipText = true;
        key.ToolTip = name;
        key.MouseFilter = MouseFilterMode.Pass;
        key.VerticalAlignment = VAlignment.Top;
        key.Margin = new Thickness(0, 3, 0, 0);
        var text = new RichTextLabel { HorizontalExpand = true };
        text.SetMessage(FormattedMessage.FromUnformatted(value), null, ExamineCardControl.Ink);
        return new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            Children = { key, text },
        };
    }

    /// <summary>The Fluent key of a fact's name, as its player sees it.</summary>
    public static string FactName(WGFileFact fact)
    {
        return $"wg-file-fact-name-{fact.ToString().ToLowerInvariant()}";
    }
}
