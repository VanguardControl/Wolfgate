using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Client._WG.Guidebook.UI;

public sealed partial class WGGuidebookWindow
{
    /// <summary>Pages with fewer headings show no outline.</summary>
    public const int OutlineMinHeadings = 3;

    // Style classes the page parser gives #, ## and ### headings (DocumentParsingManager.static.cs).
    private const string HeadingStyle1 = "LabelHeadingBigger";
    private const string HeadingStyle2 = "LabelHeading";
    private const string HeadingStyle3 = "LabelKeyText";

    // Frames to wait after a page is shown, so it has been laid out before scrolling to an anchor.
    private const int OutlineLayoutFrames = 2;

    private static readonly Color OutlineColor = Color.FromHex("#9FB6D9");
    private static readonly Color OutlineHoverColor = Color.LightSkyBlue;
    private static readonly Color OutlineCurrentColor = Color.White;

    private Button _outlineToggle = default!;
    private BoxContainer _outlineList = default!;
    private readonly List<Label> _outlineRows = new();
    private Control?[] _outlineTargets = Array.Empty<Control?>();
    private bool _outlineWanted = true;
    private int _outlineCurrent = -1;
    private int _outlineDrawn;
    private int _outlineFrames;
    private string? _outlineAnchor;

    partial void InitOutline()
    {
        _outlineToggle = new Button
        {
            Text = Loc.GetString("wg-guidebook-outline-toggle"),
            ToolTip = Loc.GetString("wg-guidebook-outline-toggle-tooltip"),
            ToggleMode = true,
            Pressed = true,
            Disabled = true,
        };
        _outlineToggle.OnToggled += args =>
        {
            _outlineWanted = args.Pressed;
            UpdateOutlineVisibility();
        };
        ToolbarExtras.AddChild(_outlineToggle);

        _outlineList = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            Margin = new Thickness(8, 0, 6, 6),
        };
        var scroll = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
        scroll.AddChild(_outlineList);
        OutlineHost.AddChild(new Label
        {
            Text = Loc.GetString("wg-guidebook-outline-title"),
            StyleClasses = { HeadingStyle3 },
            Margin = new Thickness(8, 4, 6, 4),
        });
        OutlineHost.AddChild(scroll);

        PageShown += OnOutlinePageShown;
        HomeShown += () =>
        {
            ClearOutline();
            UpdateOutlineVisibility();
        };
        PageScroll.OnScrolled += UpdateOutlineMark;
    }

    /// <summary>Scrolls the open page to the heading with this slug. False if it has none drawn.</summary>
    public bool ScrollToAnchor(string slug)
    {
        if (CurrentPage is not { } page)
            return false;

        var headings = page.Headings;
        for (var i = 0; i < headings.Count && i < _outlineTargets.Length; i++)
        {
            if (headings[i].Slug == slug)
                return ScrollToHeading(i);
        }

        return false;
    }

    private void OnOutlinePageShown(GuideEntry entry, WGGuidePage page, string? anchor)
    {
        BuildOutline(page);
        UpdateOutlineVisibility();
        _outlineAnchor = anchor;
        _outlineFrames = OutlineLayoutFrames;
    }

    /// <summary>Called each frame by the search ticker: scrolls to a pending anchor once the page is laid out.</summary>
    private void OutlineTick()
    {
        if (_outlineFrames <= 0)
            return;

        _outlineFrames--;
        if (_outlineFrames > 0)
            return;

        if (_outlineAnchor is { } anchor)
        {
            _outlineAnchor = null;
            ScrollToAnchor(anchor);
        }

        UpdateOutlineMark();
    }

    private void BuildOutline(WGGuidePage page)
    {
        ClearOutline();
        var headings = page.Headings;
        _outlineTargets = PairHeadings(headings);

        for (var i = 0; i < headings.Count; i++)
        {
            var heading = headings[i];
            var index = i;
            var drawn = _outlineTargets[i] != null;
            if (drawn)
                _outlineDrawn++;

            // A heading the parser kept inside a paragraph has nothing to scroll to; its row keeps its place, unseen.
            var row = new Label
            {
                Visible = drawn,
                Text = WGGuidePageText.Plain(heading.Text),
                FontColorOverride = OutlineColor,
                ClipText = true,
                MouseFilter = MouseFilterMode.Stop,
                DefaultCursorShape = CursorShape.Hand,
                Margin = new Thickness(12 * (Math.Clamp(heading.Level, 1, 3) - 1), 1, 0, 1),
            };
            row.OnMouseEntered += _ => row.FontColorOverride = OutlineHoverColor;
            row.OnMouseExited += _ => row.FontColorOverride = index == _outlineCurrent ? OutlineCurrentColor : OutlineColor;
            row.OnKeyBindDown += args =>
            {
                if (args.Function != EngineKeyFunctions.UIClick)
                    return;

                args.Handle();
                ScrollToHeading(index);
            };
            _outlineList.AddChild(row);
            _outlineRows.Add(row);
        }
    }

    private void ClearOutline()
    {
        foreach (var row in _outlineRows)
        {
            row.Dispose();
        }

        _outlineRows.Clear();
        _outlineTargets = Array.Empty<Control?>();
        _outlineCurrent = -1;
        _outlineDrawn = 0;
        _outlineAnchor = null;
        _outlineFrames = 0;
    }

    /// <summary>Shows the outline on a page with enough drawn headings, unless it was toggled off or results are showing.</summary>
    private void UpdateOutlineVisibility()
    {
        var enough = CurrentPage != null && _outlineDrawn >= OutlineMinHeadings;
        _outlineToggle.Disabled = !enough;
        OutlineHost.Visible = enough && _outlineWanted && PageScroll.Visible && !SearchHost.Visible;
    }

    /// <summary>
    /// The heading label the parser drew for each of the page's headings, in order, or null where none matches. A
    /// <c>#</c> line inside a paragraph is part of the paragraph, so not every heading gets one.
    /// </summary>
    private Control?[] PairHeadings(IReadOnlyList<WGGuideHeading> headings)
    {
        var labels = new List<Label>();
        CollectHeadingLabels(PageBody, labels);

        var targets = new Control?[headings.Count];
        var next = 0;
        for (var i = 0; i < headings.Count; i++)
        {
            // An undrawn heading mustn't take the label of a later one with the same text.
            if (!headings[i].Drawn)
                continue;

            var style = headings[i].Level switch
            {
                1 => HeadingStyle1,
                2 => HeadingStyle2,
                _ => HeadingStyle3,
            };
            var text = WGGuidePageText.Plain(headings[i].Text);

            for (var j = next; j < labels.Count; j++)
            {
                if (!labels[j].HasStyleClass(style) || WGGuidePageText.Plain(labels[j].Text ?? string.Empty) != text)
                    continue;

                targets[i] = labels[j];
                next = j + 1;
                break;
            }
        }

        return targets;
    }

    private static void CollectHeadingLabels(Control control, List<Label> labels)
    {
        foreach (var child in control.Children)
        {
            if (child is Label label)
            {
                if (label.HasStyleClass(HeadingStyle1) || label.HasStyleClass(HeadingStyle2) || label.HasStyleClass(HeadingStyle3))
                    labels.Add(label);
                continue;
            }

            CollectHeadingLabels(child, labels);
        }
    }

    /// <summary>How far down the page's scrolled content a control sits, or null before layout.</summary>
    private float? PageOffset(Control target)
    {
        if (PageBody.Parent is not { } content || !target.VisibleInTree)
            return null;

        return target.GlobalPosition.Y - content.GlobalPosition.Y;
    }

    private bool ScrollToHeading(int index)
    {
        if (index < 0 || index >= _outlineTargets.Length || _outlineTargets[index] is not { } target)
            return false;

        if (PageOffset(target) is not { } offset)
            return false;

        PageScroll.VScroll = offset;
        UpdateOutlineMark();
        return true;
    }

    /// <summary>Marks the last heading at or above the top of the view.</summary>
    private void UpdateOutlineMark()
    {
        var current = -1;
        var top = PageScroll.VScroll + 8f;
        for (var i = 0; i < _outlineTargets.Length; i++)
        {
            if (_outlineTargets[i] is not { } target || PageOffset(target) is not { } offset)
                continue;

            if (offset > top)
                break;

            current = i;
        }

        if (current == _outlineCurrent)
            return;

        if (_outlineCurrent >= 0 && _outlineCurrent < _outlineRows.Count)
            _outlineRows[_outlineCurrent].FontColorOverride = OutlineColor;

        _outlineCurrent = current;
        if (current >= 0 && current < _outlineRows.Count)
            _outlineRows[current].FontColorOverride = OutlineCurrentColor;
    }
}
